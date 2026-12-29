using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json.Serialization;
using LageBuch.AppLogic;
using LageBuch.AppLogic.ViewModels;
using LageBuch.Domain;
using LageBuch.Domain.Files;
using LageBuch.Domain.Time;
using LageBuch.Persistence.MasterData;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace LageBuch.Sync.Hosting;

/// <summary>
/// Runs an embedded Kestrel + SignalR server exposing one open incident to joined clients. Client
/// commands are applied to the host's authoritative session via <see cref="CommandApplier"/>
/// (host clock, per-device operator), saved, and the full snapshot is broadcast to everyone — and
/// the host's own UI edits broadcast the same way through the session's <see cref="LocalIncidentSession.Changed"/>
/// event. Solo mode is simply never calling <see cref="StartAsync"/>.
/// </summary>
public sealed class IncidentHost : IAsyncDisposable
{
    /// <summary>
    /// What a peer is told when its command names an id the incident does not hold (#602): most
    /// often an entry another device removed a moment earlier. Fixed, so nothing the peer sent and
    /// no exception text is echoed back.
    /// </summary>
    public const string UnknownIdReason = "Eintrag nicht gefunden – vermutlich wurde er gerade auf einem anderen Gerät entfernt.";

    private readonly LocalIncidentSession _session;
    private readonly IClock _clock;
    private readonly string _appVersion;
    private readonly JoinGate _gate;
    private readonly IUiDispatcher _ui;
    private readonly string _masterDataJson;
    private readonly int _protocolVersion;
    private readonly int _minimumProtocolVersion;
    private readonly string? _identityKeyPath;
    private X509Certificate2? _cert;
    private WebApplication? _app;
    private IHubContext<IncidentHub>? _hub;

    // The change counter clients reconcile against (#295). Touched only on the UI thread: written by
    // OnSessionChanged (LocalIncidentSession.Changed is always raised there) and read by the three
    // endpoints below, each of which dispatches through _ui first. That is what makes it safe without
    // Interlocked, and — more importantly — what makes (revision, aggregate) a single consistent pair:
    // between two mutations the UI thread sees both or neither. In memory and per host instance by
    // design; a client that rejoins re-seeds from GET /snapshot.
    private long _revision;

    // Which counter _revision is (#295): minted fresh by every StartAsync, so no client can mistake a
    // revision from one sharing session for one from another. Not a secret — it only has to differ.
    private Guid _epoch;

    public IncidentHost(
        LocalIncidentSession session,
        IClock clock,
        string appVersion,
        IUiDispatcher ui,
        string pin,
        MasterDataSet? masterData = null,
        int protocolVersion = SyncProtocol.ProtocolVersion,
        int minimumProtocolVersion = SyncProtocol.MinimumProtocolVersion,
        string? identityKeyPath = null)
    {
        _session = session;
        _clock = clock;
        _appVersion = appVersion;
        _gate = new JoinGate(pin);
        _gate.Closed += () => JoinsClosedChanged?.Invoke(this, EventArgs.Empty);
        _ui = ui;

        // Overridable for tests only, the way ConnectAsync takes a reconnectPolicy. The app always
        // takes the defaults: a host advertising anything other than what this build actually speaks
        // is a lie. Tests need it because with MinimumProtocolVersion at its floor there is otherwise
        // no way to construct a legitimately-too-old peer, which would leave the 426 path below
        // shipping untested until the first release that raises the floor — during an Einsatz.
        _protocolVersion = protocolVersion;
        _minimumProtocolVersion = minimumProtocolVersion;

        // Where the host's persistent key lives (see HostIdentity). Null means a throwaway key per
        // share — what tests want, and never what the app does: its clients would have to compare a
        // new Kennung after every restart.
        _identityKeyPath = identityKeyPath;

        // Serialized once, here, rather than per request: the Stammdaten editor is a top-level view
        // that an open workspace replaces, so the host's set provably cannot change while sharing.
        // Caching it makes that guarantee structural rather than incidental (#183). Null means a
        // host that has never imported anything — it serves an empty set, and its clients run
        // empty too, because the host is the master unconditionally.
        _masterDataJson = MasterDataJson.Serialize(masterData ?? MasterDataSet.Empty);
    }

    /// <summary>
    /// Raised when <see cref="JoinsClosed"/> flips: from a request thread when the PIN budget runs
    /// out (#288), and from the caller of <see cref="ReplacePin"/> when joins reopen.
    /// </summary>
    public event EventHandler? JoinsClosedChanged;

    public bool IsRunning => _app is not null;

    /// <summary>
    /// Whether too many wrong PINs have closed joins. Devices already joined keep working; new ones
    /// are refused until <see cref="ReplacePin"/>.
    /// </summary>
    public bool JoinsClosed => _gate.JoinsClosed;

    /// <summary>
    /// Makes <paramref name="pin"/> the PIN new joins need and reopens joins with a fresh budget.
    /// Devices already joined keep the PIN they joined with.
    /// </summary>
    public void ReplacePin(string pin)
    {
        _gate.ReplacePin(pin);
        JoinsClosedChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// The Kennung joined clients pin this host by (see <see cref="HostKennung"/>), shown next to
    /// the PIN so a changed one can be compared. Null until <see cref="StartAsync"/>.
    /// </summary>
    public string? Kennung { get; private set; }

    /// <summary>
    /// The port the host is listening on, or null while it is not. It differs from the port passed
    /// to <see cref="StartAsync"/> only when that was 0, which has the OS pick a free one as part of
    /// the bind.
    /// </summary>
    public int? BoundPort { get; private set; }

    public async Task StartAsync(IPAddress bindAddress, int port = SyncProtocol.Port, CancellationToken cancellationToken = default)
    {
        if (_app is not null)
        {
            return;
        }

        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();

        // Serve TLS with a fresh self-signed cert minted per share session, carrying the host's
        // persistent key; the client pins that key via Trust-on-First-Use (§ P0 #2) rather than the
        // OS trust store, so the next share is still recognised as this host.
        using (var key = _identityKeyPath is null
                   ? ECDsa.Create(ECCurve.NamedCurves.nistP256)
                   : HostIdentity.LoadOrCreate(_identityKeyPath))
        {
            (_cert, _) = SyncCertificate.Generate(key);
        }

        Kennung = HostKennung.Of(_cert);
        _epoch = Guid.NewGuid();
        builder.WebHost.UseKestrel(o =>
        {
            // "Bind everything" is requested as either wildcard depending on caller history/tests;
            // ListenAnyIP binds a dual-stack (IPv4+IPv6) socket and falls back to IPv4-only itself
            // if the platform doesn't support IPv6, so callers don't need their own retry logic.
            // A specific address (e.g. loopback, used by every test) still binds exactly that.
            if (bindAddress.Equals(IPAddress.Any) || bindAddress.Equals(IPAddress.IPv6Any))
            {
                o.ListenAnyIP(port, l => l.UseHttps(_cert));
            }
            else
            {
                o.Listen(bindAddress, port, l => l.UseHttps(_cert));
            }
        });

        // IncidentHub asks this host for the current state.
        builder.Services.AddSingleton(this);

        // Keep the hub's JSON aligned with SyncJson: enums as strings, web (camelCase) naming.
        builder.Services.AddSignalR().AddJsonProtocol(o =>
            o.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter()));

        // Bind the polymorphic SyncCommand body with the same enum-as-string contract as the client.
        builder.Services.ConfigureHttpJsonOptions(o =>
            o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

        var app = builder.Build();

        // The join gate (§ #64): every request — the version/snapshot/command HTTP calls and the hub's
        // negotiate/transport requests — must carry the share PIN in SyncProtocol.PinHeader. Rejecting
        // here, before routing, keeps every endpoint and the hub gated with one check. The PIN now
        // travels over TLS (not cleartext), so a LAN sniffer no longer sees it; the gate still stops
        // uninvited joins that know or guess it. JoinGate spends one budget per PIN across every
        // address and closes joins when it runs out (#288); a refusal is a 401 either way, so a
        // guesser learns nothing from it and older clients need nothing new. It is the only brake on
        // guessing: a per-address backoff used to sit in front of it, but it never capped the odds,
        // and its 429s kept a person's retries from counting against the budget at all.
        app.Use(async (context, next) =>
        {
            if (!_gate.Check(context.Connection.RemoteIpAddress?.ToString(), context.Request.Headers[SyncProtocol.PinHeader]))
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return;
            }

            await next();
        });

        // Wire-contract gate (§7): a peer announces the protocol revision it speaks in
        // SyncProtocol.ProtocolHeader, and anything below the oldest revision this host still
        // understands is refused here rather than later, on a command it cannot parse. Deliberately
        // after the PIN gate — auth precedes content, so an uninvited peer never learns which
        // revisions this host speaks.
        //
        // The test is one-sided: below the floor is refused, above the ceiling is not. A peer
        // claiming something newer has already read /version, seen this host's range and chosen to
        // speak down to it; refusing it here would reject a client its own handshake had just
        // approved, and it would find out only on its second request. The host receives one number
        // and cannot evaluate the overlap anyway — the client is the end that decides.
        //
        // SyncProtocol.VersionPath is exempt because it *is* the negotiation endpoint: a peer that
        // cannot read it can never learn why it was refused, or which of the two devices to update.
        // It sits behind the PIN gate already, and carries nothing but two constants and a version
        // string, so exempting it discloses nothing. Note this means a peer with the right PIN but an
        // unusable protocol can poll /version unthrottled — correct, a mismatch is not a brute-force
        // attempt, and moving this block above the PIN check to "fix" that would break the rule above.
        app.Use(async (context, next) =>
        {
            if (!context.Request.Path.Equals(new PathString(SyncProtocol.VersionPath), StringComparison.OrdinalIgnoreCase)
                && !ProtocolAccepted(context.Request.Headers[SyncProtocol.ProtocolHeader], _minimumProtocolVersion))
            {
                context.Response.StatusCode = StatusCodes.Status426UpgradeRequired;

                // The only failure in this pipeline with a body: a 401 is answered by a client that
                // knows what it means, while this one can reach a human through a generic error
                // banner. Charset spelled out because WriteAsync encodes UTF-8 but does not say so,
                // and the message carries an umlaut.
                context.Response.ContentType = "text/plain; charset=utf-8";
                await context.Response.WriteAsync("Dieses Gerät ist zu alt für den Host. Bitte dieses Gerät aktualisieren.");
                return;
            }

            await next();
        });

        app.MapHub<IncidentHub>(SyncProtocol.HubPath);
        app.MapGet(
            SyncProtocol.VersionPath,
            () => Results.Json(new VersionInfo(_appVersion, _protocolVersion, _minimumProtocolVersion), SyncJson.Options));

        // Dispatched onto the UI thread, like HandleCommand: this used to read _session.Incident
        // straight from a Kestrel request thread while the UI thread mutated it, which could enumerate
        // a List<T> mid-Add. Now it also has to be atomic with _revision — a client that recorded a
        // revision it does not hold the content for would discard the very broadcast that fixes it,
        // silently and for good. Reading both inside one dispatched action removes both hazards.
        app.MapGet(SyncProtocol.SnapshotPath, async () =>
            await _ui.InvokeAsync(() => Results.Json(CurrentSnapshot(), SyncJson.Options)));

        // The poll endpoint (#295). Takes the same UI hop so _revision stays single-threaded; it reads
        // one long, so the hop costs nothing worth saving. The host's time rides along, so a joined
        // client can run its countdowns on the clock that stamped them.
        app.MapGet(SyncProtocol.RevisionPath, async () =>
            await _ui.InvokeAsync(() => Results.Json(new RevisionInfo(_revision, _epoch, _clock.Now), SyncJson.Options)));

        // Results.Content, not Results.Json: the payload is already serialized JSON text, and
        // Results.Json would re-encode it into a JSON string literal. MasterDataJson.Serialize uses
        // UnsafeRelaxedJsonEscaping, so umlauts in e.g. Wachen names travel as raw UTF-8 bytes rather
        // than \uXXXX escapes — pass the encoding explicitly so the response's charset says so too,
        // matching /snapshot's Results.Json (which emits charset=utf-8 by default).
        app.MapGet(SyncProtocol.MasterDataPath, () => Results.Content(_masterDataJson, "application/json", Encoding.UTF8));
        app.MapPost(SyncProtocol.CommandPath, HandleCommand);
        app.MapGet(SyncProtocol.FilesRouteTemplate, HandleGetFile);
        app.MapPut(SyncProtocol.FilesRouteTemplate, HandleUploadFile);

        _hub = app.Services.GetRequiredService<IHubContext<IncidentHub>>();
        _session.Changed += OnSessionChanged; // the host's own edits reach clients too
        try
        {
            await app.StartAsync(cancellationToken);
        }
        catch
        {
            // A failed bind — the port is taken — leaves nothing behind (#665): a retry would
            // otherwise subscribe a second handler, and _app is still null, so StopAsync never
            // disposes this application or the certificate.
            _session.Changed -= OnSessionChanged;
            _hub = null;
            await app.DisposeAsync();
            _cert?.Dispose();
            _cert = null;
            Kennung = null;
            throw;
        }

        _app = app;

        // After the start, Urls holds what Kestrel actually bound (port 0 resolved to the real one).
        BoundPort = new Uri(app.Urls.First()).Port;
    }

    [SuppressMessage(
        "Design",
        "CA1031",
        Justification = "A failed byte delete after a landed RemoveFileCommand surfaces as an explicit 500 to the client, whose banner names the code; the persistence exception types are not Sync.Hosting's to enumerate.")]
    private async Task<IResult> HandleCommand(SyncCommand command)
    {
        // A Kestrel request thread runs this. Apply on the UI thread so the host's authoritative
        // Incident is only ever mutated there (matching solo mode) and the Changed it raises reaches
        // the host's own Avalonia-bound views — which reject an off-thread mutation. An AddFileCommand
        // carries metadata only (issue #167 P1 #2) — the attachment's bytes arrive separately via
        // HandleUploadFile — and a RemoveFileCommand's byte cleanup below runs the same way, off the
        // UI thread, once the metadata mutation and the broadcasted snapshot have already landed.
        //
        // Every command reaching this endpoint comes from a peer — the host's own UI edits go
        // straight through its local session, never over HTTP. Closing the incident is the host's
        // call alone (#465): a joined device, or an older client that still offers the button,
        // must not be able to end the Einsatz for everyone.
        if (command is CloseIncidentCommand)
        {
            return Results.StatusCode(StatusCodes.Status403Forbidden);
        }

        try
        {
            var removedFile = await _ui.InvokeAsync(() => CommandApplier.Apply(command, _session.Incident, _clock));

            var result = await _ui.InvokeAsync(() =>
            {
                // Enqueue persist + raise the session's Changed, which refreshes the host's own UI and,
                // through OnSessionChanged, broadcasts the new snapshot to every client — the same path
                // a host edit takes (§5), so a client's contribution appears live on the host too.
                // SaveExternalChange only queues the write (issue #167 P0 #1: IncidentStore's
                // background writer owns the actual SQLite I/O), so this dispatch is a snapshot copy,
                // not a full save.
                _session.SaveExternalChange();
                return Results.Json(CurrentSnapshot(), SyncJson.Options);
            });

            // The other half of RemoveFile's metadata/bytes split: CommandApplier only removed the
            // domain record, so the attachment's bytes are deleted from the incident file here — a
            // database write against already-persisted state, like HandleUploadFile/HandleGetFile,
            // so it doesn't need the UI-thread dispatch the mutation above uses. The delete throws
            // when the bytes cannot be wiped (IIncidentFileStore.DeleteBytesAsync). The metadata
            // removal has landed and been broadcast by then, so the failure is answered with an
            // explicit 500 rather than swallowed or reported as a rejected command. Be clear about what
            // that costs: the removal DID land and the next snapshot shows the file gone, yet the
            // client's banner reads as if the host refused the change, and the bytes may remain
            // unwiped in the incident file until it is next opened. The host's Lagebuchführer is
            // told through LocalIncidentSession.FileBytesNotWiped (#762).
            if (command is RemoveFileCommand or RemoveMapOverlayCommand && removedFile is not null)
            {
                try
                {
                    await _session.DeleteFileBytesAsync(IncidentFile.StorageFileName(removedFile.Id, removedFile.FileName));
                }
                catch (Exception)
                {
                    return Results.StatusCode(StatusCodes.Status500InternalServerError);
                }
            }

            return result;
        }
        catch (Exception ex) when (ex is IncidentClosedException or ArgumentException or InvalidOperationException
                                       or KeyNotFoundException)
        {
            // The same domain guards a local edit hits — reject cleanly rather than 500. An unknown
            // id (KeyNotFoundException, e.g. EditJournalEntry/RenameFile/ToggleChecklistItem against
            // a stale or forged id) belongs here too, not just the argument/state guards. Its message
            // only echoes the id the peer sent, so it gets one fixed sentence instead (#602); the
            // other guards' messages are the German sentences the local UI shows for the same edit,
            // without the runtime's English " (Parameter 'x')".
            return Results.BadRequest(ex is KeyNotFoundException ? UnknownIdReason : DomainRefusal.Reason(ex));
        }
    }

    // On-demand pull (§5): the snapshot carries file metadata only, so a client fetches the actual
    // bytes here — the first time it needs them (opening the tab, exporting a PDF), not on every
    // broadcast. Runs on a Kestrel request thread like HandleCommand, but this is a pure read
    // against already-persisted state, so it doesn't need the UI-thread dispatch HandleCommand uses.
    private async Task<IResult> HandleGetFile(Guid id)
    {
        var bytes = await _session.GetFileBytesAsync(id);
        if (bytes is null)
        {
            return Results.NotFound();
        }

        var file = _session.Incident.Files.FirstOrDefault(f => f.Id == id);
        return Results.Bytes(bytes, file?.ContentType ?? IncidentFile.DefaultMimeType, fileDownloadName: file?.FileName);
    }

    // The other half of the metadata/bytes split (issue #167 P1 #2): a client PUTs the raw attachment
    // bytes here, keyed by the id its AddFileCommand already registered. A database write against
    // already-persisted domain state — like HandleGetFile, this doesn't need the UI-thread dispatch
    // HandleCommand uses, and unlike the old inline byte write, it streams straight into the incident
    // file (never a whole-file byte[] in memory here or in IncidentFileStore.SaveStreamAsync).
    private async Task<IResult> HandleUploadFile(Guid id, HttpRequest request, CancellationToken cancellationToken)
    {
        var file = _session.Incident.Files.FirstOrDefault(f => f.Id == id);
        if (file is null)
        {
            return Results.NotFound();
        }

        if (request.ContentLength is { } contentLength && contentLength > IncidentFile.MaxSizeBytes)
        {
            return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
        }

        // Belt-and-suspenders for a body sent without Content-Length (or one that lies about it):
        // Kestrel aborts the read with a 413 once the body exceeds this, even without the check above.
        var maxBodySizeFeature = request.HttpContext.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>();
        if (maxBodySizeFeature is { IsReadOnly: false })
        {
            maxBodySizeFeature.MaxRequestBodySize = IncidentFile.MaxSizeBytes;
        }

        try
        {
            await _session.SaveFileStreamAsync(IncidentFile.StorageFileName(file.Id, file.FileName), request.Body, cancellationToken);
        }
        catch (KeyNotFoundException)
        {
            // The attachment was removed while its body was still arriving (#761). The store kept
            // none of it, so the answer is the one a request for an unknown id gets.
            return Results.NotFound();
        }

        // A Kartenebene is drawn from its file, and every device, this one included, went looking
        // for it the moment the snapshot named it -- before these bytes had arrived. Announcing the
        // upload is what makes them look again. A plain attachment is fetched when it is opened, so
        // it needs no second announcement.
        // Looked up off the UI thread like the file itself above, so a plain attachment's upload
        // still never waits on the UI dispatcher; only the announcement goes through it.
        if (_session.Incident.MapOverlays.Any(o => o.FileId == id))
        {
            await _ui.InvokeAsync(() =>
            {
                _session.SaveExternalChange();
                return true;
            });
        }

        return Results.NoContent();
    }

    // No header at all is a pre-negotiation peer (v0.6.1 or older), which by construction speaks
    // SyncProtocol.LegacyProtocolVersion and is gated like any other peer claiming that number —
    // served while the floor still includes it, refused once the floor has risen above it (protocol
    // 3, the Beteiligte commands). Anything present must be exactly one header
    // and must parse: a duplicated or garbled one is refused rather than silently coalesced, the same
    // rule JoinGate.Check applies. Indexed after the count check because StringValues converts implicitly
    // to both string and string[], which makes passing it to TryParse directly ambiguous.
    private static bool ProtocolAccepted(Microsoft.Extensions.Primitives.StringValues header, int minimum) =>
        (header.Count == 0 && minimum <= SyncProtocol.LegacyProtocolVersion)
        || (header.Count == 1
            && int.TryParse(header[0], System.Globalization.CultureInfo.InvariantCulture, out var claimed)
            && claimed >= minimum);

    private void OnSessionChanged()
    {
        // Increment BEFORE serializing. (N, content_of_N+1) is harmless — the client applies content
        // it will simply re-accept as N+1 — but (N+1, content_of_N) strands it, and reading the
        // aggregate before the increment is the only way to produce that pair.
        _revision++;
        _ = Broadcast(CurrentSnapshot());
    }

    /// <summary>
    /// The aggregate and its position as one value. Callers must already be on the UI thread, which is
    /// what makes the pair consistent — see <see cref="_revision"/>.
    /// </summary>
    private IncidentSnapshot CurrentSnapshot() =>
        SnapshotMapper.ToSnapshot(_session.Incident) with { Revision = _revision, Epoch = _epoch };

    /// <summary><see cref="CurrentSnapshot"/> for a caller that is not on the UI thread.</summary>
    internal Task<IncidentSnapshot> CurrentSnapshotAsync() => _ui.InvokeAsync(CurrentSnapshot);

    private Task Broadcast(IncidentSnapshot snapshot) =>
        _hub is null ? Task.CompletedTask : _hub.Clients.All.SendAsync(SyncProtocol.SnapshotMethod, snapshot);

    public async Task StopAsync(CancellationToken cancellationToken = default)
    {
        _session.Changed -= OnSessionChanged;
        if (_app is not null)
        {
            await _app.StopAsync(cancellationToken);
            await _app.DisposeAsync();
            _app = null;
            _hub = null;
            _cert?.Dispose();
            _cert = null;
            Kennung = null;
            BoundPort = null;
        }
    }

    public async ValueTask DisposeAsync() => await StopAsync();
}
