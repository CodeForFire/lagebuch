using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using LageBuch.Domain;
using LageBuch.Domain.Atemschutz;
using LageBuch.Domain.CoMeasurement;
using LageBuch.Domain.Etb;
using LageBuch.Domain.Files;
using LageBuch.Domain.Leadership;
using LageBuch.Domain.Map;
using LageBuch.Domain.Tasks;
using LageBuch.Domain.Time;
using LageBuch.Domain.ValueObjects;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;

namespace LageBuch.Sync;

/// <summary>
/// A thin client onto another device's hosted incident (§4). It holds no authority: every mutation
/// is POSTed to the host as a command and nothing is written locally — the cached <see cref="Incident"/>
/// is only ever replaced by a host broadcast, so this device renders exactly what the host says.
/// On a dropped connection it raises <see cref="Disconnected"/>; on reconnect it re-fetches the full
/// snapshot rather than attempting incremental catch-up (§7).
/// </summary>
public sealed class RemoteIncidentSession : IIncidentSession, IAsyncDisposable
{
    /// <summary>
    /// Default cap for the attachment cache (issue #167 P2: the disk cache in
    /// <see cref="GetFileBytesAsync"/> had no eviction at all). 500 MB comfortably covers a normal
    /// incident's attachments while bounding what a device that has joined many incidents over
    /// time accumulates on disk.
    /// </summary>
    public const long DefaultCacheMaxBytes = 500L * 1024 * 1024;

    /// <summary>
    /// What the Lagebuchführer is told when a command got no answer: the link broke or went silent
    /// while it was on its way. Whether the host applied it is unknown, so it asks to check rather
    /// than claiming either.
    /// </summary>
    public const string CommandLostReason = "Verbindung zum Host unterbrochen – bitte prüfen und ggf. neu eingeben.";

    // How long leaving waits for the host to acknowledge the hub's close. A host on the LAN answers
    // in milliseconds; one that has not answered by then is not going to.
    private static readonly TimeSpan CloseGrace = TimeSpan.FromSeconds(2);

    private readonly HttpClient _http;
    private readonly HttpClientHandler _handler;
    private readonly HubConnection _hub;
    private readonly IUiDispatcher _ui;
    private readonly string? _cacheRoot;
    private readonly long _cacheMaxBytes;
    private readonly object _cacheEvictionGate = new();

    // Guards the (_incident, _applied) pair, which must move together: the guard below is a
    // read-modify-write, so Interlocked on the field alone would not do. It is contended for real,
    // not defensively — ImmediateUiDispatcher.Post runs inline, so under it "the UI thread" is
    // whichever thread called, and SignalR's receive loop, a command's response and the reconcile
    // poll genuinely race here.
    private readonly object _applyGate = new();

    // Orders this device's commands (see SendAsync) by guarding _lastSend.
    private readonly object _sendOrderGate = new();
    private readonly CancellationTokenSource _reconcileCts = new();

    // Cancels every request the hub's transport still has open once the polite stop in DisposeAsync
    // has had CloseGrace: on a link gone silent nothing else ends them before SignalR's own 120 s.
    private readonly CancellationTokenSource _transportAbort = new();

    // Created with the session rather than inside the loop, so it exists the moment ConnectAsync returns:
    // a tick that comes due before Task.Run has scheduled the loop is then held by the timer rather than
    // lost, which is what lets a test advance a fake clock straight away.
    private readonly PeriodicTimer _reconcileTimer;
    private readonly TimeProvider _time;
    private Incident _incident;
    private SyncPosition _applied;
    private Task? _reconcileLoop;
    private int _disposed;

    // Completes once the newest command has its answer; the next one waits for it (see SendAsync).
    private Task _lastSend = Task.CompletedTask;

    // Ticks, so the reconcile loop can write it and the UI thread read it without a lock.
    private long _hostClockOffsetTicks;

    public SessionOperator? Operator { get; private set; }

    /// <summary>
    /// The host's Stammdaten, verbatim, in the <c>MasterDataJson</c> interchange format (#183).
    /// Deliberately left unparsed here: this project references only LageBuch.Domain, while
    /// MasterDataSet lives in LageBuch.Persistence — AppLogic, which references both, owns the
    /// parse. Never null: <see cref="ConnectAsync"/> either fetches the payload or throws.
    /// </summary>
    public string HostMasterDataJson { get; }

    public Incident Incident => _incident;

    /// <summary>
    /// How far the host's clock is ahead of this device's (negative: behind), as learned from the last
    /// reconcile pass that answered quickly. Zero until known, and for good against a host older than
    /// protocol 14.
    /// </summary>
    public TimeSpan HostClockOffset => TimeSpan.FromTicks(Interlocked.Read(ref _hostClockOffsetTicks));

    /// <summary>
    /// This device's clock moved by <see cref="HostClockOffset"/>. Every instant in the incident was
    /// stamped by the host, so the workspace measures countdowns against this — on its own clock, a
    /// device three minutes slow would show a Trupp three minutes it does not have.
    /// </summary>
    public IClock HostClock { get; }

    // The client never writes locally, so it is never "read-only" in the editing sense — but a
    // closed incident rejects mutations at the host anyway, and the workspace uses this to grey out.
    public bool IsReadOnly => _incident.State == IncidentState.Closed;

    // This is the joined-client side: autonomous time-driven logging belongs to the host (§ IsRemote).
    public bool IsRemote => true;

    /// <summary>Raised after the cached incident is replaced by a host broadcast (or a resync).</summary>
    [SuppressMessage("Design", "CA1003", Justification = "In-process fire-and-forget event with C#-only subscribers; see IIncidentSession.Changed.")]
    public event Action? Changed;

    /// <summary>
    /// Raised when the connection drops but automatic reconnect is still trying — the UI should
    /// disable input and show "Verbindung getrennt — verbinde neu…". A successful retry raises
    /// <see cref="Reconnected"/>; giving up raises <see cref="Ended"/>.
    /// </summary>
    [SuppressMessage("Design", "CA1003", Justification = "In-process fire-and-forget event with C#-only subscribers; see IIncidentSession.Changed.")]
    public event Action? Disconnected;

    /// <summary>Raised after a reconnect + full resync — the UI can re-enable input.</summary>
    [SuppressMessage("Design", "CA1003", Justification = "In-process fire-and-forget event with C#-only subscribers; see IIncidentSession.Changed.")]
    public event Action? Reconnected;

    /// <summary>
    /// Raised after a reconcile pass confirmed this device is on the host's revision — whether or not
    /// it had to fetch anything. The workspace stamps its "Stand" from this: it is the only positive
    /// evidence that what is on screen is current, as opposed to merely un-contradicted.
    /// </summary>
    [SuppressMessage("Design", "CA1003", Justification = "In-process fire-and-forget event with C#-only subscribers; see IIncidentSession.Changed.")]
    public event Action? Reconciled;

    /// <summary>
    /// Raised when a reconcile pass could not reach the host, so currency is unconfirmed. Deliberately
    /// not <see cref="Disconnected"/>: SignalR owns that, and this fires in the case SignalR cannot see
    /// — the hub believing it is connected while the host is in fact unreachable.
    /// </summary>
    [SuppressMessage("Design", "CA1003", Justification = "In-process fire-and-forget event with C#-only subscribers; see IIncidentSession.Changed.")]
    public event Action? ReconcileFailed;

    /// <summary>
    /// Raised when the host refused one of the fire-and-forget mutations, carrying its own reason. The
    /// workspace shows it as a banner. The <c>void</c> mutations report here, and so does
    /// <see cref="ChangeScbaTruppTypeAsync"/>, which only answers false; the other awaited ones
    /// (<see cref="AddFileAsync"/>, <see cref="RemoveFileAsync"/>) throw
    /// <see cref="CommandRejectedException"/> to their caller instead, so nothing is reported twice.
    /// </summary>
    [SuppressMessage("Design", "CA1003", Justification = "In-process fire-and-forget event with C#-only subscribers; see IIncidentSession.Changed.")]
    public event Action<string>? CommandRejected;

    /// <summary>
    /// Raised when the connection is gone for good — reconnect attempts were exhausted or the host
    /// stopped sharing. The UI returns to Home (§7); nothing further arrives on this session.
    /// </summary>
    [SuppressMessage("Design", "CA1003", Justification = "In-process fire-and-forget event with C#-only subscribers; see IIncidentSession.Changed.")]
    public event Action? Ended;

    private RemoteIncidentSession(
        HttpClient http,
        HttpClientHandler handler,
        HubConnection hub,
        IUiDispatcher ui,
        SessionOperator op,
        Incident initial,
        SyncPosition initialPosition,
        string? cacheRoot,
        long cacheMaxBytes,
        string hostMasterDataJson,
        TimeSpan reconcileInterval,
        TimeProvider time)
    {
        _reconcileTimer = new PeriodicTimer(reconcileInterval, time);
        _time = time;
        _http = http;
        _handler = handler;
        _hub = hub;
        _ui = ui;
        Operator = op;
        _incident = initial;
        _applied = initialPosition;
        _cacheRoot = cacheRoot;
        _cacheMaxBytes = cacheMaxBytes;
        HostMasterDataJson = hostMasterDataJson;
        HostClock = new OffsetClock(this);
    }

    /// <summary>
    /// Version-handshakes, fetches the initial snapshot, and opens the push channel. Throws
    /// <see cref="PinRejectedException"/> when the host refuses the share PIN (either a wrong/missing
    /// PIN, i.e. a 401, or, from a host older than #288, a 429 after too many failed attempts),
    /// <see cref="VersionMismatchException"/> when the two devices' wire contracts do not overlap
    /// (differing app versions on their own are fine — see <see cref="SyncProtocol.ProtocolVersion"/>),
    /// <see cref="CertificateChangedException"/> when the host presents a certificate that differs
    /// from the one previously trusted for that address, and
    /// <see cref="HttpRequestException"/> when the host isn't sharing / is unreachable — including
    /// when the Stammdaten fetch itself fails, which surfaces the same way.
    /// </summary>
    /// <param name="host">The host's LAN address to dial.</param>
    /// <param name="op">This device's operator, attributed on every command it sends.</param>
    /// <param name="localVersion">
    /// This device's app version. Display only — it names this device in a refusal message and is
    /// never what the refusal is decided on; that is <see cref="SyncProtocol.ProtocolVersion"/>.
    /// </param>
    /// <param name="ui">Dispatcher used to marshal SignalR callbacks onto the UI thread.</param>
    /// <param name="trustStore">
    /// Store of trusted TLS thumbprints, keyed by host address, driving Trust-on-First-Use: on first
    /// contact the presented certificate's thumbprint is saved and accepted; on a later connect the
    /// host's certificate is accepted only if its thumbprint still matches the saved one, otherwise
    /// <see cref="CertificateChangedException"/> is thrown. Required — every caller must supply one
    /// (both app heads always do via <c>JsonTrustStore</c>); there is no "accept any certificate"
    /// fallback, so a joined session is never unpinned.
    /// </param>
    /// <param name="pin">The host's share PIN, if it requires one.</param>
    /// <param name="port">The host's port — <see cref="SyncProtocol.Port"/> unless overridden (tests).</param>
    /// <param name="reconnectPolicy">Overrides the default reconnect policy (tests only).</param>
    /// <param name="cacheRoot">
    /// Folder to cache pulled attachment bytes in, keyed by incident and file id (see
    /// <see cref="GetFileBytesAsync"/>). This project has no platform path knowledge, so callers
    /// supply it (a folder under the app's data/cache dir). Null disables caching — bytes are
    /// re-fetched from the host on every call, which is correct, just not free.
    /// </param>
    /// <param name="cacheMaxBytes">
    /// Size cap for <paramref name="cacheRoot"/> across every incident cached there; once a newly
    /// cached file pushes the total over this, the oldest files (by last-write time) are deleted
    /// until it is back under. Defaults to <see cref="DefaultCacheMaxBytes"/>; irrelevant when
    /// <paramref name="cacheRoot"/> is null.
    /// </param>
    /// <param name="reconcileInterval">
    /// How often to poll <c>GET /revision</c> and re-fetch when it disagrees with what this device has
    /// applied — the net that catches a broadcast lost without the connection dropping (#295). Defaults
    /// to <see cref="SyncProtocol.DefaultReconcileInterval"/>; tests shorten it, or push it past the end
    /// of the test and drive <see cref="ReconcileAsync"/> directly.
    /// </param>
    /// <param name="timeProvider">
    /// Drives the reconcile timer and each pass's <see cref="SyncProtocol.ReconcileTimeout"/>. Defaults
    /// to <see cref="TimeProvider.System"/>; tests pass a fake and advance it instead of waiting on the
    /// wall clock.
    /// </param>
    /// <param name="ct">Cancels the connect handshake.</param>
    public static async Task<RemoteIncidentSession> ConnectAsync(
        string host,
        SessionOperator op,
        string localVersion,
        IUiDispatcher ui,
        ITrustStore trustStore,
        string? pin = null,
        int port = SyncProtocol.Port,
        IRetryPolicy? reconnectPolicy = null,
        string? cacheRoot = null,
        long cacheMaxBytes = DefaultCacheMaxBytes,
        TimeSpan? reconcileInterval = null,
        TimeProvider? timeProvider = null,
        CancellationToken ct = default)
    {
        // Both halves in one go, for callers that know the operator up front. The join dialog runs
        // them apart (#459), asking for the operator only once the host's Stammdaten are in hand.
        await using var join = await RemoteJoin.OpenAsync(host, localVersion, trustStore, pin, port, ct);
        return await join.ConnectAsync(
            op, ui, reconnectPolicy, cacheRoot, cacheMaxBytes, reconcileInterval, timeProvider, ct);
    }

    /// <summary>
    /// The second half of a join (see <see cref="RemoteJoin.ConnectAsync"/>): opens the push channel on
    /// the connection <see cref="RemoteJoin.OpenAsync"/> established and takes ownership of it — on
    /// failure too, when it is released before the exception leaves.
    /// </summary>
    [SuppressMessage(
        "Design",
        "CA1031",
        Justification = "The reconnect handler's catch-up failure surfaces on ReconcileFailed (an unconfirmed-state footer) and is retried by the poll; rethrowing inside a SignalR callback would instead leave Reconnected un-raised, which strands the workspace with its input disabled.")]
    internal static async Task<RemoteIncidentSession> StartAsync(
        HttpClient http,
        HttpClientHandler handler,
        Uri baseUri,
        string? pin,
        IncidentSnapshot initialSnapshot,
        string hostMasterDataJson,
        SessionOperator op,
        IUiDispatcher ui,
        IRetryPolicy? reconnectPolicy,
        string? cacheRoot,
        long cacheMaxBytes,
        TimeSpan? reconcileInterval,
        TimeProvider? timeProvider,
        CancellationToken ct)
    {
        // Set once the session exists, because from then on it owns the hub as well as the
        // connection, and only its own DisposeAsync releases all three in the right order.
        RemoteIncidentSession? created = null;
        try
        {
            var initial = SnapshotMapper.FromSnapshot(initialSnapshot);
            var hub = new HubConnectionBuilder()
                .WithUrl(new Uri(baseUri, SyncProtocol.HubPath), o =>
                {
                    if (!string.IsNullOrEmpty(pin))
                    {
                        o.Headers.Add(SyncProtocol.PinHeader, pin);
                    }

                    // A second, independent header bag: HttpMessageHandlerFactory below shares the
                    // handler, not the HttpClient, so nothing set on DefaultRequestHeaders reaches the
                    // negotiate and transport requests. Omitting it here would let /version,
                    // /masterdata and /snapshot all succeed and fail only at StartAsync.
                    o.Headers.Add(
                        SyncProtocol.ProtocolHeader,
                        SyncProtocol.ProtocolVersion.ToString(CultureInfo.InvariantCulture));

                    // Wrapped, never the handler itself: SignalR disposes what this factory returns
                    // whenever a connection ends, and _http runs on the same handler. Handing it over
                    // bare meant the first dropped link disposed both — every reconnect attempt then
                    // failed with ObjectDisposedException, every command with it, until the policy
                    // gave up and the session ended. The wrapper is SignalR's to dispose; the handler
                    // stays this session's, released in DisposeAsync.
                    // SignalR asks for a handler when the hub starts and on each reconnect, both after
                    // the session exists, so its abort token is there to hand over.
                    o.HttpMessageHandlerFactory = _ => new BorrowedHandler(handler, created?._transportAbort.Token ?? CancellationToken.None);

                    // Server-Sent Events and nothing else (#781). The hub only pushes snapshots,
                    // which is exactly what an SSE stream carries, and SSE runs through the pinned
                    // handler above. SignalR's default tried WebSockets first, whose ClientWebSocket
                    // does its own TLS and refused the self-signed certificate (UntrustedRoot), and
                    // then negotiated again on every connect and reconnect. Long polling is left out
                    // too: it was never exercised, and the reconcile poll covers a device that
                    // receives no push.
                    o.Transports = HttpTransportType.ServerSentEvents;
                })
                .WithAutomaticReconnect(reconnectPolicy ?? new ReconnectForAWhile())
                .AddJsonProtocol(o => o.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter()))
                .Build();

            var session = new RemoteIncidentSession(
                http,
                handler,
                hub,
                ui,
                op,
                initial,
                SyncPosition.Of(initialSnapshot),
                cacheRoot,
                cacheMaxBytes,
                hostMasterDataJson,
                reconcileInterval ?? SyncProtocol.DefaultReconcileInterval,
                timeProvider ?? TimeProvider.System);
            created = session;
            hub.On<IncidentSnapshot>(SyncProtocol.SnapshotMethod, session.OnSnapshot);

            // Every SignalR callback below arrives on the hub's receive loop, off the UI thread; each is
            // marshalled onto the UI thread because it drives view state (the reconnect banner, the
            // return-Home navigation) exactly as OnSnapshot drives the journal.
            // Reconnecting = transient drop (keep the workspace open, disable input); Closed = the
            // reconnect window ran out or the host went away for good (return to Home).
            hub.Reconnecting += _ =>
            {
                session._ui.Post(() => session.Disconnected?.Invoke());
                return Task.CompletedTask;
            };
            hub.Reconnected += async _ =>
            {
                // Reconcile rather than resync blindly: only a position that differs costs a snapshot
                // fetch. Wrapped, and Reconnected raised regardless, because a throwing catch-up used to
                // leave Reconnected un-raised — which left IsConnected false and the workspace's input
                // disabled for good. A pass that fails here is exactly what the poll retries; one that
                // succeeds re-confirms the Stand straight away, because when nothing was missed it
                // applies nothing, and without Reconciled the footer would stay "nicht bestätigt" until
                // the next tick although the device is demonstrably current.
                try
                {
                    await session.ReconcileAsync(session._reconcileCts.Token);
                    session._ui.Post(() => session.Reconciled?.Invoke());
                }
                catch (Exception)
                {
                    session._ui.Post(() => session.ReconcileFailed?.Invoke());
                }

                session._ui.Post(() => session.Reconnected?.Invoke());
            };
            hub.Closed += _ =>
            {
                session._ui.Post(() => session.Ended?.Invoke());
                return Task.CompletedTask;
            };
            await hub.StartAsync(ct);

            // The snapshot was fetched when the join was opened, and the join dialog then waited on
            // the Lagebuchführer to type a name (#459); nothing the host broadcast in between reached
            // this device, since the hub was not up yet. One pass now, rather than leaving it to the
            // first poll: it costs a /revision round trip when nothing moved.
            await session.ReconcileAsync(ct);

            // Task.Run, not a bare call: ConnectAsync is awaited from the UI thread, so a bare call
            // would capture Avalonia's SynchronizationContext and resume every continuation in the loop
            // — the HTTP GET included — on the UI thread. CA2007 is off repo-wide, so ConfigureAwait
            // is not the house style; Task.Run clears the context and hands back a Task to await in
            // DisposeAsync.
            // CancellationToken.None to Run on purpose: the loop observes the token itself and must be
            // allowed to finish, because DisposeAsync awaits this task before disposing the HttpClient it
            // uses. Handing the token to Run instead could leave the task cancelled-before-start, and
            // that await would then throw on a perfectly ordinary teardown.
            session._reconcileLoop = Task.Run(
                () => session.ReconcileLoopAsync(session._reconcileCts.Token), CancellationToken.None);
            return session;
        }
        catch
        {
            if (created is not null)
            {
                await created.DisposeAsync();
            }
            else
            {
                http.Dispose();
                handler.Dispose();
            }

            throw;
        }
    }

    // --- IIncidentSession mutation surface: every call is a fire-and-forget command to the host;
    //     the resulting state arrives via the broadcast, never from these calls. ---
    // The new operator is only a client-side fact: each later command carries it through Op(), so
    // the host learns nothing beyond the logged handover itself (#469).
    public void ChangeOperator(SessionOperator op)
    {
        ArgumentNullException.ThrowIfNull(op);
        if (Operator == op)
        {
            return;
        }

        Send(new ChangeOperatorCommand(Op(), new OperatorDto(op.Name, op.CallSign)));
        Operator = op;
    }

    public Guid AddJournalEntry(EtbDirection direction, string text, string? from = null, string? to = null, Guid? sectionId = null)
    {
        var id = Guid.NewGuid();

        // Stryker disable once Statement : only Sync.Hosting.Tests drive RemoteIncidentSession (see AddChecklist).
        Send(new AddJournalEntryCommand(Op(), direction, text, from, to, id, sectionId));
        return id;
    }

    public void EditJournalEntry(Guid entryId, string text, string? from, string? to) =>
        Send(new EditJournalEntryCommand(Op(), entryId, text, from, to));

    public void AssignJournalEntrySection(Guid entryId, Guid? sectionId) =>
        Send(new AssignJournalEntrySectionCommand(Op(), entryId, sectionId));

    public void ToggleChecklistItem(Guid itemId) => Send(new ToggleChecklistItemCommand(Op(), itemId));

    public void AssignRole(
        string role,
        string personName,
        string? callSign = null,
        DateTimeOffset? from = null,
        DateTimeOffset? to = null,
        string? section = null,
        string? phone = null,
        Guid? nodeId = null,
        RoleSlot slot = RoleSlot.None) =>
        Send(new AssignRoleCommand(Op(), role, personName, callSign, from, to, section, phone, nodeId, slot));

    public void TransferRole(Guid assignmentId, string newPersonName, string? newCallSign = null, string? newPhone = null) =>
        Send(new TransferRoleCommand(Op(), assignmentId, newPersonName, newCallSign, newPhone));

    public void EditRolePhone(Guid assignmentId, string? phone) =>
        Send(new EditRolePhoneCommand(Op(), assignmentId, phone));

    public void EditRoleAssignment(Guid assignmentId, string personName, string? callSign, string? phone, string? section) =>
        Send(new EditRoleAssignmentCommand(Op(), assignmentId, personName, callSign, phone, section));

    public void AddCommandNode(
        CommandNodeKind kind,
        string name,
        Guid? parentId = null,
        string? auftrag = null,
        string? standort = null,
        string? funkgruppe = null,
        string? rufname = null,
        string? telefon = null,
        Funkgruppen? funkgruppen = null,
        string? fuehrungsfahrzeug = null) =>
        Send(new AddCommandNodeCommand(
            Op(), kind, name, parentId, auftrag, standort, funkgruppe, rufname, telefon, funkgruppen?.Tmo, funkgruppen?.Dmo, fuehrungsfahrzeug));

    public void UpdateCommandNode(
        Guid nodeId,
        string name,
        string? auftrag,
        string? standort,
        string? funkgruppe,
        string? rufname,
        string? telefon,
        Funkgruppen? funkgruppen = null,
        string? fuehrungsfahrzeug = null) =>
        Send(new UpdateCommandNodeCommand(
            Op(), nodeId, name, auftrag, standort, funkgruppe, rufname, telefon, funkgruppen?.Tmo, funkgruppen?.Dmo, fuehrungsfahrzeug));

    public void DissolveCommandNode(Guid nodeId) =>
        Send(new DissolveCommandNodeCommand(Op(), nodeId));

    public void MoveCommandNode(Guid nodeId, Guid? parentId, Guid? beforeNodeId) =>
        Send(new MoveCommandNodeCommand(Op(), nodeId, parentId, beforeNodeId));

    public void MoveForceUnit(Guid unitId, Guid? nodeId) =>
        Send(new MoveForceUnitCommand(Op(), unitId, nodeId));

    public void SetIncidentLocation(GeoPoint? location) =>
        Send(new SetIncidentLocationCommand(Op(), location?.Latitude, location?.Longitude));

    public void PlaceForceUnit(Guid unitId, GeoPoint? position) =>
        Send(new PlaceForceUnitCommand(Op(), unitId, position?.Latitude, position?.Longitude));

    public void SetForceUnitVehicleType(Guid unitId, string? vehicleType) =>
        Send(new SetForceUnitVehicleTypeCommand(Op(), unitId, vehicleType));

    public void MoveForceUnitLabel(Guid unitId, LabelOffset? offset) =>
        Send(new MoveForceUnitLabelCommand(Op(), unitId, offset?.Dx, offset?.Dy));

    public void PlaceCommandNode(Guid nodeId, GeoPoint? position) =>
        Send(new PlaceCommandNodeCommand(Op(), nodeId, position?.Latitude, position?.Longitude));

    public void MoveCommandNodeLabel(Guid nodeId, LabelOffset? offset) =>
        Send(new MoveCommandNodeLabelCommand(Op(), nodeId, offset?.Dx, offset?.Dy));

    public void AddMapSign(string key, string name, GeoPoint position)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(position);
        Send(new AddMapSignCommand(Op(), key, name, position.Latitude, position.Longitude));
    }

    public void MoveMapSign(Guid signId, GeoPoint position)
    {
        ArgumentNullException.ThrowIfNull(position);
        Send(new MoveMapSignCommand(Op(), signId, position.Latitude, position.Longitude));
    }

    public void ChangeMapSign(Guid signId, bool? isSuspected = null, bool? isAcute = null, int? turnBy = null) =>
        Send(new ChangeMapSignCommand(Op(), signId, isSuspected, isAcute, turnBy));

    public void RemoveMapSign(Guid signId) => Send(new RemoveMapSignCommand(Op(), signId));

    // Stryker disable all : only Sync.Hosting.Tests drive RemoteIncidentSession; MapSketchHostTests
    // sends it to a host and sees it on another client. The comment covers this one method only.
    public void AddMapSketch(string key, string name, bool isArea, IReadOnlyList<GeoPoint> points)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(points);
        Send(new AddMapSketchCommand(Op(), key, name, isArea, ToDtos(points)));
    }

    // Stryker disable all : only Sync.Hosting.Tests drive RemoteIncidentSession (see AddMapSketch).
    public Task ChangeMapSketchAsync(
        Guid sketchId, string? label = null, IReadOnlyList<GeoPoint>? points = null, bool? isPlanned = null, bool? isReversed = null, bool? hasArrows = null) =>
        SendAndReportAsync(new ChangeMapSketchCommand(Op(), sketchId, label, points is null ? null : ToDtos(points), isPlanned, isReversed, hasArrows));

    public void RemoveMapSketch(Guid sketchId) => Send(new RemoveMapSketchCommand(Op(), sketchId));

    // Stryker restore all
    private static List<GeoPointDto> ToDtos(IReadOnlyList<GeoPoint> points) =>
        points.Select(p => new GeoPointDto(p.Latitude, p.Longitude)).ToList();

    public void PlaceRoleAssignment(Guid assignmentId, Guid? nodeId, RoleSlot slot) =>
        Send(new PlaceRoleAssignmentCommand(Op(), assignmentId, nodeId, slot));

    public void EndRoleAssignment(Guid assignmentId) =>
        Send(new EndRoleAssignmentCommand(Op(), assignmentId));

    public void AdoptFreeTextSection(string section) =>
        Send(new AdoptFreeTextSectionCommand(Op(), section));

    public void SetNavVisibility(string key, bool visible) =>
        Send(new SetNavVisibilityCommand(Op(), key, visible));

    // Stryker disable all : only Sync.Hosting.Tests drive RemoteIncidentSession; the one-line
    // methods around this one are expression-bodied and offer no block or statement to remove.
    public void AddChecklist(ChecklistSeed seed)
    {
        ArgumentNullException.ThrowIfNull(seed);
        Send(new AddChecklistCommand(
            Op(), seed.Id, seed.Title, seed.Items.Select(i => new ChecklistSeedItemDto(i.Text, i.IsMandatory)).ToList()));

        // Stryker restore all
    }

    public void UpdateLeadershipPost(
        string? standort, string? rufname, string? telefon, Funkgruppen? funkgruppen, string? fuehrungsfahrzeug = null) =>
        Send(new UpdateLeadershipPostCommand(Op(), standort, rufname, telefon, funkgruppen?.Tmo, funkgruppen?.Dmo, fuehrungsfahrzeug));

    public void SetDispatchChannel(string? channel) => Send(new SetDispatchChannelCommand(Op(), channel));

    public void SetLagefuehrung(Guid? nodeId) => Send(new SetLagefuehrungCommand(Op(), nodeId));

    public void AddForceUnit(
        string brigade,
        int personnelCount,
        string? callSign = null,
        string? status = null,
        string? notes = null,
        int scbaCount = 0,
        int officerCount = 0,
        int zugfuehrerCount = 0,
        string? vehicleType = null) =>
        Send(new AddForceUnitCommand(Op(), brigade, personnelCount, callSign, status, notes, scbaCount, officerCount, zugfuehrerCount, vehicleType));

    public void UpdateForceUnit(Guid unitId, string? status, string? notes) =>
        Send(new UpdateForceUnitCommand(Op(), unitId, status, notes));

    public void UpdateForceStrength(Guid unitId, int officerCount, int personnelCount, int scbaCount, int zugfuehrerCount = 0) =>
        Send(new UpdateForceStrengthCommand(Op(), unitId, officerCount, personnelCount, scbaCount, zugfuehrerCount));

    public void RemoveForceUnit(Guid unitId) =>
        Send(new RemoveForceUnitCommand(Op(), unitId));

    public void AddTask(string text, string? assignee, TaskImportance importance, TaskUrgency urgency, int timerMinutes, Guid? sourceEntryId = null) =>
        Send(new AddTaskCommand(Op(), text, assignee ?? string.Empty, importance, urgency, timerMinutes, sourceEntryId));

    public void SetTaskCompleted(Guid taskId, bool isDone) =>
        Send(new SetTaskCompletedCommand(Op(), taskId, isDone));

    public void AddInvolvedParty(string name, string? phone, string? notes) =>
        Send(new AddInvolvedPartyCommand(Op(), name, phone, notes));

    public void UpdateInvolvedParty(Guid partyId, string name, string? phone, string? notes) =>
        Send(new UpdateInvolvedPartyCommand(partyId, name, phone, notes));

    public void RemoveInvolvedParty(Guid partyId) =>
        Send(new RemoveInvolvedPartyCommand(partyId));

    public void SetInvolvedPartyDwelling(Guid partyId, Guid? dwellingId) =>
        Send(new SetInvolvedPartyDwellingCommand(partyId, dwellingId));

    public void SetInvolvedPartyWhereabouts(Guid partyId, string? whereabouts) =>
        Send(new SetInvolvedPartyWhereaboutsCommand(partyId, whereabouts));

    public void AddSituationReport(
        string? reporter, string? location, string? situation, string? measures, string? units, string? requests) =>
        Send(new AddSituationReportCommand(Op(), reporter, location, situation, measures, units, requests));

    public void UpdateSituationReport(
        Guid reportId, string? reporter, string? location, string? situation, string? measures, string? units, string? requests) =>
        Send(new UpdateSituationReportCommand(reportId, reporter, location, situation, measures, units, requests));

    public void RemoveSituationReport(Guid reportId) =>
        Send(new RemoveSituationReportCommand(reportId));

    public void SendSituationReport(Guid reportId, string dispatchCentreName) =>
        Send(new SendSituationReportCommand(Op(), reportId, dispatchCentreName));

    public void IssueItem(string device, string issuedTo, string? issuedToPhone, string? issuedToDetails, string? remark) =>
        Send(new IssueItemCommand(Op(), device, issuedTo, issuedToPhone, issuedToDetails, remark));

    public void UpdateIssuedItem(Guid itemId, string device, string issuedTo, string? issuedToPhone, string? issuedToDetails, string? remark) =>
        Send(new UpdateIssuedItemCommand(itemId, device, issuedTo, issuedToPhone, issuedToDetails, remark));

    public void ReturnIssuedItem(Guid itemId) =>
        Send(new ReturnIssuedItemCommand(Op(), itemId));

    public void UndoIssuedItemReturn(Guid itemId) =>
        Send(new UndoIssuedItemReturnCommand(itemId));

    public void RemoveIssuedItem(Guid itemId) =>
        Send(new RemoveIssuedItemCommand(itemId));

    public void UpdateTask(Guid taskId, string text, string? assignee, TaskImportance importance, TaskUrgency urgency) =>
        Send(new UpdateTaskCommand(taskId, text, assignee ?? string.Empty, importance, urgency));

    public void ExtendTaskTimer(Guid taskId, int minutes) =>
        Send(new ExtendTaskTimerCommand(taskId, minutes));

    public void SetTaskTimer(Guid taskId, int minutes) =>
        Send(new SetTaskTimerCommand(taskId, minutes));

    // Awaited, under the same deadline the fire-and-forget commands get, so a host that goes silent
    // ends in an exception the form can show instead of a Bereitstellen button that never comes back.
    public async Task AddScbaTruppAsync(
        string designation,
        IEnumerable<TruppMember> members,
        int entryPressure,
        int? truppNumber = null,
        string? callSign = null,
        string? task = null,
        int maxDurationMinutes = AtemschutzTrupp.DefaultMaxDurationMinutes,
        int returnPressureBar = AtemschutzTrupp.DefaultReturnPressureBar,
        int pressureControlIntervalMinutes = AtemschutzTrupp.DefaultPressureControlIntervalMinutes,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(members);
        using var deadline = new CancellationTokenSource(SyncProtocol.CommandTimeout, _time);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(deadline.Token, cancellationToken);
        await SendAsync(
            new AddScbaTruppCommand(
                designation,
                members.Select(m => new TruppMemberDto(m.Role, m.Name)).ToList(),
                callSign,
                task,
                maxDurationMinutes,
                returnPressureBar,
                pressureControlIntervalMinutes,
                entryPressure,
                truppNumber),
            linked.Token);
    }

    public void StartScbaTrupp(Guid truppId) => Send(new StartScbaTruppCommand(truppId));

    public void RecordScbaPressure(Guid truppId, int bar, string? location = null) =>
        Send(new RecordScbaPressureCommand(truppId, bar, location));

    public void WithdrawScbaTrupp(Guid truppId) => Send(new WithdrawScbaTruppCommand(truppId));

    public void MarkScbaRemoved(Guid truppId) => Send(new MarkScbaRemovedCommand(truppId));

    public void SetScbaSafetyTrupp(Guid truppId, Guid? safetyTruppId) =>
        Send(new SetScbaSafetyTruppCommand(truppId, safetyTruppId));

    // Awaited so the caller can leave out the ETB line for a change the host refused, yet reported on
    // CommandRejected like a void mutation: the Atemschutz row has no field of its own to show it in.
    public Task<bool> ChangeScbaTruppTypeAsync(
        Guid truppId,
        string designation,
        int maxDurationMinutes,
        int pressureControlIntervalMinutes,
        CancellationToken cancellationToken = default) =>
        SendAndReportAsync(
            new ChangeScbaTruppTypeCommand(truppId, designation, maxDurationMinutes, pressureControlIntervalMinutes),
            cancellationToken);

    public void SetIncidentNumber(IncidentNumber? number) => Send(new SetIncidentNumberCommand(number?.Value));

    public void SetKeyword(string? keyword) => Send(new SetKeywordCommand(keyword));

    public void SetAddress(string? street, string? district, string? houseNumber = null, string? postalCode = null, string? place = null) =>
        Send(new SetAddressCommand(street, district, houseNumber, postalCode, place));

    public void SetStatus(string? status) => Send(new SetStatusCommand(status));

    // No-op: incident-level timers (the ILS reminder) are host-authoritative and never built on a
    // joined client (IncidentWorkspaceViewModel gates the reminder on !IsRemote), so this is unreachable
    // here. The host's persisted timer state still rides the broadcast snapshot as read-only display.
    public void UpsertTimer(string key, DateTimeOffset cycleAnchor, int intervalMinutes, int recurringIntervalMinutes, bool isRunning)
    {
    }

    // Closing the incident is the host's call alone (#465). The workspace hides the button on a
    // joined client and the host refuses the command with 403 anyway; throwing here keeps a
    // future caller from firing one off and losing the refusal in the fire-and-forget Send.
    public void Close() => throw new InvalidOperationException("Nur das Host-Gerät kann den Einsatz abschließen.");

    // Unlike every other mutation, this is a real upload — genuinely awaited (per IIncidentSession's
    // doc comment) rather than fire-and-forget, so the caller can show a spinner and catch a
    // rejection (over the size cap, unsupported type, closed incident, or a network failure here).
    // Issue #167 P1 #2: bytes no longer ride the AddFileCommand JSON — the client generates the file
    // id, registers metadata via the usual command, then PUTs the raw bytes as a second request, so
    // the base64/JSON inflation and the host's UI-thread block (issue #167 P1 #1) both go away.
    public async Task AddFileAsync(string fileName, string contentType, byte[] bytes, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        if (bytes.LongLength > IncidentFile.MaxSizeBytes)
        {
            throw new ArgumentException(IncidentFile.TooLargeMessage, nameof(bytes));
        }

        var fileId = Guid.NewGuid();
        await SendAsync(new AddFileCommand(Op(), fileId, fileName, contentType, bytes.LongLength), cancellationToken);

        using var content = new ByteArrayContent(bytes);
        content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(contentType);
        var response = await _http.PutAsync(new Uri(SyncProtocol.FilesPath(fileId), UriKind.RelativeOrAbsolute), content, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    // On-demand pull (§5): the cached incident carries only file metadata (from the snapshot), so
    // bytes are fetched from the host the first time they're needed and cached locally afterwards —
    // mirroring how a join fetches GET /snapshot once rather than having it pushed continuously.
    public async Task<byte[]?> GetFileBytesAsync(Guid fileId, CancellationToken cancellationToken = default)
    {
        var file = _incident.Files.FirstOrDefault(f => f.Id == fileId);
        if (file is null)
        {
            return null;
        }

        var cachePath = CachePathFor(fileId, file.FileName);
        if (cachePath is not null && File.Exists(cachePath))
        {
            try
            {
                return await File.ReadAllBytesAsync(cachePath, cancellationToken);
            }
            catch (IOException)
            {
                // An eviction pass can delete this file between the Exists check and the read; fall
                // through and re-fetch from the host rather than failing the whole call.
            }
        }

        HttpResponseMessage response;
        try
        {
            response = await _http.GetAsync(new Uri(SyncProtocol.FilesPath(fileId), UriKind.RelativeOrAbsolute), cancellationToken);
        }
        catch (HttpRequestException)
        {
            return null; // host unreachable — degrade quietly, same as a missing local file
        }

        if (!response.IsSuccessStatusCode)
        {
            return null;
        }

        var bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken);
        if (cachePath is not null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(cachePath)!);
            await File.WriteAllBytesAsync(cachePath, bytes, cancellationToken);
            EvictOldestCacheEntriesOverCap();
        }

        return bytes;
    }

    /// <summary>
    /// Deletes every incident's folder under <paramref name="cacheRoot"/> (#382). For startup: a
    /// session that ends deletes its own folder in <see cref="DisposeAsync"/>, but a crash or a killed
    /// app never gets there, and nothing re-reads a previous session's cache. Best-effort and never
    /// throws. Only folders named by an incident id go; anything else under the root is not ours to
    /// judge. A second instance started while a first one is joined clears the first one's cache too,
    /// which only costs it a re-fetch (see <see cref="GetFileBytesAsync"/>'s cache-hit fallback).
    /// </summary>
    public static void ClearAttachmentCache(string cacheRoot)
    {
        ArgumentNullException.ThrowIfNull(cacheRoot);
        string[] directories;
        try
        {
            directories = Directory.GetDirectories(cacheRoot);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // No root yet (DirectoryNotFoundException is an IOException) or not ours to read.
            return;
        }

        foreach (var directory in directories)
        {
            if (Guid.TryParse(Path.GetFileName(directory), out _))
            {
                DeleteCacheDirectory(directory);
            }
        }
    }

    private static void DeleteCacheDirectory(string directory)
    {
        try
        {
            Directory.Delete(directory, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A file still held open, most likely; the next start clears it.
        }
    }

    // One subfolder per incident, so a stale cache entry from a previously joined incident can
    // never collide with this one's file ids.
    private string? IncidentCacheDir => _cacheRoot is null ? null : Path.Join(_cacheRoot, _incident.Id.ToString());

    private string? CachePathFor(Guid fileId, string fileName) => IncidentCacheDir is { } dir
        ? Path.Join(dir, IncidentFile.StorageFileName(fileId, fileName))
        : null;

    /// <summary>
    /// Trims the cache back under <see cref="_cacheMaxBytes"/>, oldest by last-write time first.
    /// <para>
    /// Scoped to the whole cache root, not just this incident's subfolder: a second instance can be
    /// joined at the same time, and a crashed run's folder survives until the next start's
    /// <see cref="ClearAttachmentCache"/>. A backstop since #382, which deletes a session's folder
    /// when it ends. Last-write rather than
    /// last-read, because reads do not touch mtime — so this is "oldest written", which for a cache
    /// that is written once and then read is the same thing often enough to be worth the simplicity.
    /// </para>
    /// </summary>
    private void EvictOldestCacheEntriesOverCap()
    {
        if (_cacheRoot is null || !Directory.Exists(_cacheRoot))
        {
            return;
        }

        // Serialize eviction passes: two concurrent downloads would otherwise each enumerate and
        // sum the same tree before either deleted anything, and both would then delete against a
        // total that was already stale.
        lock (_cacheEvictionGate)
        {
            var files = new DirectoryInfo(_cacheRoot)
                .EnumerateFiles("*", SearchOption.AllDirectories)
                .OrderBy(f => f.LastWriteTimeUtc)
                .ToList();
            var totalBytes = files.Sum(f => f.Length);

            foreach (var file in files)
            {
                if (totalBytes <= _cacheMaxBytes)
                {
                    break;
                }

                var reclaimed = file.Length;
                try
                {
                    file.Delete();
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // Best-effort: a file another handle is using right now, or one that is
                    // read-only, simply stays -- and stays counted, so the pass carries on to the
                    // entries it can actually reclaim instead of stopping on a total that only
                    // looks like it is under the cap. The next pass gets another chance at it.
                    continue;
                }

                totalBytes -= reclaimed;
            }
        }
    }

    public void RenameFile(Guid fileId, string? displayName) => Send(new RenameFileCommand(fileId, displayName));

    // Genuinely awaited, like AddFileAsync — not the fire-and-forget Send() used elsewhere in this
    // file — so the caller can catch a rejection (closed incident, unknown id) and surface it.
    public Task RemoveFileAsync(Guid fileId, CancellationToken cancellationToken = default) =>
        SendAsync(new RemoveFileCommand(Op(), fileId), cancellationToken);

    // The AddFileAsync split: metadata as a command, then the bytes as a PUT to the file id the
    // command registered.
    public async Task<Guid> AddMapOverlayAsync(
        string fileName, string contentType, byte[] bytes, MapOverlaySummary summary, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        ArgumentNullException.ThrowIfNull(summary);
        if (bytes.LongLength > IncidentFile.MaxSizeBytes)
        {
            throw new ArgumentException(IncidentFile.TooLargeMessage, nameof(bytes));
        }

        var overlayId = Guid.NewGuid();
        var fileId = Guid.NewGuid();
        await SendAsync(
            new AddMapOverlayCommand(
                Op(),
                overlayId,
                fileId,
                fileName,
                contentType,
                bytes.LongLength,
                summary.Name,
                summary.FrameCount,
                summary.FirstTime,
                summary.LastTime,
                summary.Kind,
                summary.Bounds?.West,
                summary.Bounds?.South,
                summary.Bounds?.East,
                summary.Bounds?.North,
                summary.Attribution,
                HoseLineDto.From(summary.HoseLine)),
            cancellationToken);

        try
        {
            using var content = new ByteArrayContent(bytes);
            content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(contentType);
            using var response = await _http.PutAsync(new Uri(SyncProtocol.FilesPath(fileId), UriKind.RelativeOrAbsolute), content, cancellationToken);
            response.EnsureSuccessStatusCode();
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException)
        {
            // The Ebene is in the Einsatz now, with its ETB line, but without the file it is drawn
            // from. Take it back out, so the import failed as a whole and can simply be repeated.
            await TakeBackMapOverlayAsync(overlayId);
            throw;
        }

        return overlayId;
    }

    // Best effort, and deliberately not cancellable: the import's own token may be what failed. If
    // the host cannot be reached for this either, every device shows the Ebene as "noch nicht
    // verfügbar" with its remove button, which is where the Lagebuchführer finishes the job.
    private async Task TakeBackMapOverlayAsync(Guid overlayId)
    {
        try
        {
            await SendAsync(new RemoveMapOverlayCommand(Op(), overlayId), CancellationToken.None);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or CommandRejectedException)
        {
            // Surfaces on the Ebene's row as described above; the upload's own failure is rethrown.
        }
    }

    public Task RemoveMapOverlayAsync(Guid overlayId, CancellationToken cancellationToken = default) =>
        SendAsync(new RemoveMapOverlayCommand(Op(), overlayId), cancellationToken);

    public void AddCoBuilding(
        string name,
        int floorCount,
        int apartmentsPerFloor,
        int undergroundFloorCount = 0,
        IReadOnlyDictionary<string, string?>? apartmentLabels = null,
        IReadOnlyList<GasDefinition>? gases = null) =>
        Send(new AddCoBuildingCommand(Op(), name, floorCount, apartmentsPerFloor, undergroundFloorCount, apartmentLabels, gases?.Select(GasDefinitionDto.From).ToList()));

    public void UpdateCoBuildingStructure(Guid buildingId, int floorCount, int apartmentsPerFloor, int undergroundFloorCount = 0) =>
        Send(new UpdateCoBuildingStructureCommand(Op(), buildingId, floorCount, apartmentsPerFloor, undergroundFloorCount));

    public void RemoveCoBuilding(Guid buildingId) =>
        Send(new RemoveCoBuildingCommand(Op(), buildingId));

    public void RecordCoValues(Guid buildingId, int floorOrdinal, int apartmentNumber, IReadOnlyDictionary<Guid, decimal?> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        Send(new RecordCoValuesCommand(Op(), buildingId, floorOrdinal, apartmentNumber, values.Select(kv => new GasValueDto(kv.Key, kv.Value)).ToList()));
    }

    public void SetDwellingStatus(Guid buildingId, int floorOrdinal, int apartmentNumber, DwellingStatus status) =>
        Send(new SetDwellingStatusCommand(Op(), buildingId, floorOrdinal, apartmentNumber, status));

    public void SetDwellingDetails(Guid buildingId, int floorOrdinal, int apartmentNumber, string? residentName, KeyAvailability keyAvailable, string? keyNumber = null) =>
        Send(new UpdateDwellingDetailsCommand(buildingId, floorOrdinal, apartmentNumber, residentName, keyAvailable.ToNullableBool(), keyNumber));

    public void SetFloorDescription(Guid buildingId, int floorOrdinal, string? description) =>
        Send(new SetFloorDescriptionCommand(buildingId, floorOrdinal, description));

    public void SetApartmentLabel(Guid buildingId, int floorOrdinal, int apartmentNumber, string? label) =>
        Send(new SetApartmentLabelCommand(buildingId, floorOrdinal, apartmentNumber, label));

    public void SetApartmentCount(Guid buildingId, int floorOrdinal, int count) =>
        Send(new SetApartmentCountCommand(Op(), buildingId, floorOrdinal, count));

    public void RemoveDwellings(Guid buildingId, int floorOrdinal, IReadOnlyList<int> apartmentNumbers) =>
        Send(new RemoveDwellingsCommand(Op(), buildingId, floorOrdinal, apartmentNumbers));

    private OperatorDto Op() => new(Operator!.Name, Operator.CallSign);

    // The ~40 void mutations all land here. Still fire-and-forget -- they cannot await -- but the task
    // is observed now rather than discarded (#295).
    private void Send(SyncCommand command) => _ = SendAndReportAsync(command);

    /// <summary>
    /// Send half of <see cref="Send"/>: reports a refusal on <see cref="CommandRejected"/> instead of
    /// dropping it with the task. Kept separate from <see cref="SendAsync"/> so the awaited callers keep
    /// getting an exception and the operator is never told the same thing twice.
    /// </summary>
    /// <returns>
    /// Whether the host applied the command, for <see cref="ChangeScbaTruppTypeAsync"/>; <see cref="Send"/>
    /// discards it.
    /// </returns>
    [SuppressMessage(
        "Design",
        "CA1031",
        Justification = "This is the end of a fire-and-forget path: a refusal, any other HTTP error status and a command that got no answer surface on CommandRejected (a workspace banner); an unreadable success body surfaces on the reconcile poll, because the host's revision has moved. Rethrowing would fault a discarded task and take the process down mid-Einsatz.")]
    private async Task<bool> SendAndReportAsync(SyncCommand command, CancellationToken cancellationToken = default)
    {
        using var deadline = new CancellationTokenSource(SyncProtocol.CommandTimeout, _time);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(deadline.Token, cancellationToken);
        try
        {
            await SendAsync(command, linked.Token);
            return true;
        }
        catch (CommandRejectedException ex)
        {
            _ui.Post(() => CommandRejected?.Invoke(ex.Message));
            return false;
        }
        catch (HttpRequestException ex) when (ex.StatusCode is { } status)
        {
            // The host answered, but not with a domain guard's 400: a server error, a PIN the rate
            // limiter now refuses, an oversized body. The connection stays up and the revision does
            // not move, so nothing else would ever notice that this input was lost.
            _ui.Post(() => CommandRejected?.Invoke(DescribeRefusal(status)));
            return false;
        }
        catch (Exception ex) when (ex is HttpRequestException
                                       || (ex is OperationCanceledException && linked.IsCancellationRequested))
        {
            // No answer at all: the link broke under the command, or went silent until the deadline.
            // Disconnected says that the connection is gone, but not that this input went with it, and
            // the reconcile poll afterwards restores a Stand that simply lacks it — so this is the only
            // place the Lagebuchführer can learn which entry to check.
            _ui.Post(() => CommandRejected?.Invoke(CommandLostReason));
            return false;
        }
        catch (Exception)
        {
            // An unreadable success body: the host applied the command and its revision moved, so the
            // reconcile poll brings the result over. Teardown lands here too, with nobody left to tell.
            return true;
        }
    }

    /// <summary>
    /// Sends one command to the host and adopts the snapshot it answers with.
    /// </summary>
    /// <remarks>
    /// The host has always returned the snapshot its apply produced; it used to be thrown away, leaving
    /// the sender to wait for the broadcast. Applying it costs nothing and makes a device that is
    /// actually being used converge from its own round trip. The broadcast carries the same position,
    /// so whichever of the two arrives second is dropped by the guard in <see cref="ApplySnapshot"/>.
    /// That the two travel different channels — an HTTP response and the hub — with nothing ordering
    /// them against each other is exactly why the guard exists.
    /// </remarks>
    /// <exception cref="CommandRejectedException">
    /// The host refused the command (400) — a domain guard, a closed incident, an unknown id.
    /// </exception>
    public async Task SendAsync(SyncCommand command, CancellationToken ct = default)
    {
        // One command on the wire at a time, in the order they were made. Concurrent POSTs each take
        // whichever pooled connection is free, so a correction typed right after its entry could reach
        // the host first and be refused as an unknown id. The new tail is published before anything is
        // awaited, so a command made from inside a Changed handler still queues behind this one.
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task previous;
        lock (_sendOrderGate)
        {
            previous = _lastSend;
            _lastSend = done.Task;
        }

        try
        {
            // Never faults: it is the previous command's TaskCompletionSource, completed either way.
            await previous;

            using var content = new StringContent(SyncJson.Serialize(command), Encoding.UTF8, "application/json");
            using var response = await _http.PostAsync(new Uri(SyncProtocol.CommandPath, UriKind.RelativeOrAbsolute), content, ct);
            if (response.StatusCode == HttpStatusCode.BadRequest)
            {
                throw new CommandRejectedException(await ReadRejectionAsync(response, ct));
            }

            response.EnsureSuccessStatusCode();
            ApplySnapshot(SyncJson.Deserialize<IncidentSnapshot>(await response.Content.ReadAsStringAsync(ct)));
        }
        finally
        {
            done.SetResult();
        }
    }

    /// <summary>
    /// What to tell the Lagebuchführer when the host refused a command with something other than a
    /// domain guard's 400. The statuses the host's own middleware produces get a sentence that says
    /// what to do; anything else names its code, because it is the host's fault and not the input's.
    /// </summary>
    private static string DescribeRefusal(HttpStatusCode status) => status switch
    {
        HttpStatusCode.Unauthorized => "Der Host hat die PIN nicht angenommen.",
        HttpStatusCode.TooManyRequests => "Der Host nimmt nach zu vielen Fehlversuchen gerade nichts an.",
        HttpStatusCode.UpgradeRequired => "Dieses Gerät ist zu alt für den Host. Bitte dieses Gerät aktualisieren.",
        HttpStatusCode.RequestEntityTooLarge => "Die Änderung ist zu groß für den Host.",
        _ => $"Der Host hat die Änderung nicht angenommen (Fehler {(int)status}).",
    };

    /// <summary>
    /// Pulls the host's reason out of a 400 body.
    /// </summary>
    /// <remarks>
    /// <c>Results.BadRequest(string)</c> in a minimal API goes through <c>TypedResults.BadRequest&lt;T&gt;</c>
    /// and is written as JSON, so the reason arrives as a string <em>literal</em> — quotes and all —
    /// rather than as plain text. Both shapes are accepted anyway, so a later change at the host cannot
    /// put quotation marks on an operator's screen. Length-capped because this ends up in a banner, not
    /// a log viewer, and read-capped because the body comes from a sync peer: however much it sends,
    /// only <c>maxBodyBytes</c> of it is ever buffered. For the same reason control and formatting
    /// characters are dropped: a peer's text must not be able to reorder itself with a bidi override
    /// or break the banner's layout.
    /// </remarks>
    [SuppressMessage(
        "Design",
        "CA1031",
        Justification = "A body that cannot be read at all must still produce a readable German sentence for the banner; the alternative is the silent loss this change exists to remove.")]
    private static async Task<string> ReadRejectionAsync(HttpResponseMessage response, CancellationToken ct)
    {
        const int maxLength = 300;
        const int maxBodyBytes = 4096;

        string body;
        bool truncated;
        try
        {
            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            var buffer = new byte[maxBodyBytes];
            var read = 0;
            int n;
            while (read < buffer.Length && (n = await stream.ReadAsync(buffer.AsMemory(read), ct)) > 0)
            {
                read += n;
            }

            truncated = read == buffer.Length;
            body = Encoding.UTF8.GetString(buffer, 0, read).Trim();
        }
        catch (Exception)
        {
            return "Die Änderung wurde vom Host abgelehnt.";
        }

        if (body.Length > 1 && body.StartsWith('"') && body.EndsWith('"'))
        {
            try
            {
                body = SyncJson.Deserialize<string>(body);
            }
            catch (JsonException)
            {
                // Not a JSON string after all — fall through and use it as it came.
            }
        }
        else if (truncated && body.StartsWith('"'))
        {
            // A JSON string literal cut off by the read cap has lost its closing quote; drop the
            // opening one too rather than show half a pair.
            body = body[1..];
        }

        body = Displayable(body);
        if (string.IsNullOrWhiteSpace(body))
        {
            return "Die Änderung wurde vom Host abgelehnt.";
        }

        return body.Length > maxLength ? body[..maxLength] : body;
    }

    // Line breaks and tabs become spaces so words stay apart; every other control or format character
    // (bidi overrides, zero-width joiners, BEL) is dropped.
    private static string Displayable(string text)
    {
        var builder = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            if (char.IsWhiteSpace(c))
            {
                builder.Append(char.IsControl(c) ? ' ' : c);
            }
            else if (!char.IsControl(c) && CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.Format)
            {
                builder.Append(c);
            }
        }

        return builder.ToString().Trim();
    }

    // Arrives on SignalR's receive loop. Swap the cached incident and raise Changed on the UI thread:
    // the subscribers (EtbViewModel.Sync et al.) mutate Avalonia-bound collections, which Avalonia
    // rejects off-thread — so a broadcast raised here would otherwise never reach the view.
    private void OnSnapshot(IncidentSnapshot snapshot) => ApplySnapshot(snapshot);

    /// <summary>
    /// Adopts <paramref name="snapshot"/> unless it does not supersede what this device holds (#295).
    /// </summary>
    /// <remarks>
    /// Every channel lands here — the hub push, a command's own response, a resync — because nothing
    /// orders those channels against each other: the same state can arrive twice, and an older copy can
    /// arrive after a newer one. <see cref="SyncPosition.Supersedes"/> makes that harmless.
    /// </remarks>
    private void ApplySnapshot(IncidentSnapshot snapshot) => _ui.Post(() =>
    {
        lock (_applyGate)
        {
            var incoming = SyncPosition.Of(snapshot);
            if (!incoming.Supersedes(_applied))
            {
                return;
            }

            _incident = SnapshotMapper.FromSnapshot(snapshot);
            _applied = incoming;
        }

        // Outside the lock: subscribers re-enter this object and touch the UI, and holding a lock
        // across that is how a deadlock gets built.
        Changed?.Invoke();
    });

    /// <summary>
    /// Polls the host's revision forever, healing whenever the two disagree. A tick's failure is
    /// reported and the loop carries on — the whole point of this net is to keep trying when something
    /// nobody enumerated has gone wrong.
    /// </summary>
    /// <remarks>
    /// Runs while disconnected too. A succeeding poll during SignalR's reconnect window is real
    /// information, and a failing one is what puts the footer in its "nicht bestätigt" state. The
    /// notifications go out through <see cref="IUiDispatcher.Post"/> and never
    /// <c>InvokeAsync</c>: the workspace awaits <see cref="DisposeAsync"/> from the UI thread and
    /// disposal awaits this loop, so a loop that awaited the UI thread would deadlock there.
    /// <para>
    /// On Android the process freezes while backgrounded. <see cref="PeriodicTimer"/> simply does not
    /// tick then and does not replay what it missed, so resuming costs exactly one catch-up pass —
    /// which is the wanted behaviour. Nothing here derives state from a wall-clock delta, because a
    /// frozen process would make that lie.
    /// </para>
    /// </remarks>
    [SuppressMessage(
        "Design",
        "CA1031",
        Justification = "A reconcile tick must never fault the loop: every failure surfaces on ReconcileFailed, which the workspace shows as an unconfirmed-state footer, and the next tick retries.")]
    private async Task ReconcileLoopAsync(CancellationToken ct)
    {
        try
        {
            while (await _reconcileTimer.WaitForNextTickAsync(ct))
            {
                try
                {
                    await ReconcileAsync(ct);
                    _ui.Post(() => Reconciled?.Invoke());
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception)
                {
                    // Including an OperationCanceledException that is *not* our shutdown: the pass's
                    // own deadline, or an HTTP client timeout. Treating those as shutdown would end the
                    // loop for good after one slow request, silently, which is the failure it exists
                    // to catch.
                    _ui.Post(() => ReconcileFailed?.Invoke());
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Shutdown: DisposeAsync cancelled the token, which WaitForNextTickAsync throws on.
        }
    }

    /// <summary>
    /// One reconcile pass: ask the host its position and re-fetch the snapshot when it differs from
    /// what this device has applied.
    /// </summary>
    /// <remarks>
    /// Any difference fetches, not only a host ahead of us: a different epoch means a different sharing
    /// session, whose revisions say nothing about ours. Whether the fetched snapshot is then adopted is
    /// <see cref="ApplySnapshot"/>'s decision, so a broadcast that overtakes the fetch still wins.
    /// <para>
    /// The whole pass runs against <see cref="SyncProtocol.ReconcileTimeout"/>, measured on the injected
    /// <see cref="TimeProvider"/>, and throws <see cref="OperationCanceledException"/> when it runs
    /// out while <paramref name="ct"/> is still live.
    /// </para>
    /// <para>
    /// Internal so tests can drive exactly one pass instead of racing the timer.
    /// </para>
    /// </remarks>
    internal async Task ReconcileAsync(CancellationToken ct = default)
    {
        using var deadline = new CancellationTokenSource(SyncProtocol.ReconcileTimeout, _time);
        using var pass = CancellationTokenSource.CreateLinkedTokenSource(ct, deadline.Token);

        var sent = _time.GetTimestamp();
        var info = SyncJson.Deserialize<RevisionInfo>(
            await _http.GetStringAsync(new Uri(SyncProtocol.RevisionPath, UriKind.RelativeOrAbsolute), pass.Token));
        var roundTrip = _time.GetElapsedTime(sent);

        // A time within a year of either end of DateTimeOffset's range is no clock, and HostClock would
        // overflow adding it to this device's time; the host is outside the trust boundary.
        if (info.HostTime is { } hostTime
            && roundTrip <= SyncProtocol.MaxClockSampleRoundTrip
            && hostTime > DateTimeOffset.MinValue.AddYears(1)
            && hostTime < DateTimeOffset.MaxValue.AddYears(-1))
        {
            // The host read its clock somewhere in the round trip; the midpoint is the best guess.
            var offset = hostTime - (_time.GetUtcNow() - (roundTrip / 2));
            Interlocked.Exchange(ref _hostClockOffsetTicks, offset.Ticks);
        }

        var host = SyncPosition.Of(info);

        SyncPosition applied;
        lock (_applyGate)
        {
            applied = _applied;
        }

        if (host == applied)
        {
            return;
        }

        ApplySnapshot(SyncJson.Deserialize<IncidentSnapshot>(
            await _http.GetStringAsync(new Uri(SyncProtocol.SnapshotPath, UriKind.RelativeOrAbsolute), pass.Token)));
    }

    private sealed class OffsetClock(RemoteIncidentSession session) : IClock
    {
        public DateTimeOffset Now => session._time.GetLocalNow() + session.HostClockOffset;
    }

    // .NET wraps an exception thrown inside ServerCertificateCustomValidationCallback in an
    // HttpRequestException, keeping it as an inner cause rather than letting it propagate as-is; walk
    // the inner chain so the typed CertificateChangedException can be surfaced to the caller.
    private static TException? FindInner<TException>(Exception ex)
        where TException : Exception
    {
        for (var e = ex; e is not null; e = e.InnerException)
        {
            if (e is TException t)
            {
                return t;
            }
        }

        return null;
    }

    public async ValueTask DisposeAsync()
    {
        // Idempotent on purpose: IncidentWorkspaceViewModel.LeaveAsync disposes the session and then
        // whoever owns it disposes it again (the shell on shutdown, an `await using` in a test).
        // Everything below has always tolerated a second call; the CancellationTokenSource would not,
        // and it would throw from a thread-pool thread and take the process with it.
        if (Interlocked.Exchange(ref _disposed, 1) == 1)
        {
            return;
        }

        // Stop the reconcile loop and *wait for it* before disposing anything it holds: a tick with a
        // GET in flight would otherwise land on a disposed HttpClient, in a task nobody observes.
        // Deliberately no timeout on that await — capping it would put the hazard straight back.
        await _reconcileCts.CancelAsync();
        if (_reconcileLoop is { } loop)
        {
            await loop;
        }

        // The hub's transport uses _handler (via HttpMessageHandlerFactory) for as long as it's
        // running, so it must be torn down first; only then are the HttpClient and the handler it
        // doesn't own (disposeHandler: false, above) both disposed here explicitly.
        // The stop POSTs a close to the host and waits for it; over a link gone silent that wait is
        // SignalR's 120 s HTTP timeout, and leaving the Einsatz waits with it. The host does not need
        // the close — it sees the connection drop — so after CloseGrace the requests are cancelled.
        var stopped = _hub.DisposeAsync().AsTask();
        try
        {
            await stopped.WaitAsync(CloseGrace, _time);
        }
        catch (TimeoutException)
        {
            await _transportAbort.CancelAsync();
            await stopped;
        }

        _http.Dispose();
        _handler.Dispose();
        _reconcileTimer.Dispose();
        _reconcileCts.Dispose();
        _transportAbort.Dispose();

        // Last, once nothing can fetch into it any more: the host's files do not outlive the session
        // on this device (#382).
        if (IncidentCacheDir is { } cacheDir)
        {
            DeleteCacheDirectory(cacheDir);
        }
    }

    /// <summary>
    /// Lends the session's handler to a SignalR connection without handing over its lifetime.
    /// </summary>
    [SuppressMessage(
        "Usage",
        "CA2215",
        Justification = "Deliberately does not call base.Dispose: DelegatingHandler.Dispose disposes the inner handler, which is exactly what must not happen here — the session owns it and disposes it in DisposeAsync.")]
    private sealed class BorrowedHandler(HttpMessageHandler inner, CancellationToken abort) : DelegatingHandler(inner)
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, abort);
            return await base.SendAsync(request, linked.Token);
        }

        protected override void Dispose(bool disposing)
        {
        }
    }

    // SignalR's default policy gives up after ~30s; on a callout a device's mobile data can blip for
    // longer than that, and dumping the user back to Home over a brief outage is worse than waiting.
    // Retry every few seconds for a couple of minutes, then give up (→ Closed → Ended → Home).
    private sealed class ReconnectForAWhile : IRetryPolicy
    {
        public TimeSpan? NextRetryDelay(RetryContext retryContext) =>
            retryContext.ElapsedTime < TimeSpan.FromMinutes(2) ? TimeSpan.FromSeconds(3) : null;
    }
}
