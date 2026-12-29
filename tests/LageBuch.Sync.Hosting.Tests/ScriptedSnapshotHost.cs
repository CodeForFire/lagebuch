using System.Net;
using System.Text.Json.Serialization;
using LageBuch.Persistence.MasterData;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace LageBuch.Sync.Hosting.Tests;

/// <summary>
/// A stand-in host whose served state and pushes are driven entirely by the test, over real Kestrel,
/// real TLS and a real SignalR hub — so the client under test is the production
/// <see cref="RemoteIncidentSession"/>, unmodified.
/// <para>
/// It exists because the real <see cref="IncidentHost"/> <em>structurally cannot</em> produce the two
/// failures this reconcile work is about (#295). It broadcasts unconditionally on every applied
/// change, and SignalR delivers in order over one connection, so a host that skips a broadcast or
/// delivers one late is not reachable through it. The alternatives are all worse: killing the
/// transport mid-flight is indeterminate, stopping and restarting the host mints a fresh certificate
/// and the client's Trust-on-First-Use pin then ends the session, joining late still starts current
/// because <c>ConnectAsync</c> fetches <c>/snapshot</c> first, and mutating the host's
/// <c>Incident</c> directly bypasses <c>Changed</c> so its revision never moves.
/// </para>
/// <para>
/// <see cref="Current"/> models the host's true state: <c>/snapshot</c> serves it and
/// <c>/revision</c> serves its epoch and revision, so the two can never
/// disagree — exactly the invariant the real host maintains by reading both on its UI thread.
/// <see cref="PushAsync"/> deliberately does <em>not</em> touch it, which is what lets a test model a
/// stale broadcast still in flight while the host has already moved on.
/// </para>
/// No PIN middleware: the client's header is simply ignored.
/// </summary>
internal sealed class ScriptedSnapshotHost : IAsyncDisposable
{
    private readonly WebApplication _app;
    private readonly IHubContext<ScriptedHub> _hub;
    private readonly ClientRegistration _registration;
    private readonly SemaphoreSlim _revisionRequests = new(0);
    private readonly SemaphoreSlim _commandRequests = new(0);
    private readonly System.Collections.Concurrent.ConcurrentQueue<SyncCommand> _received = new();
    private readonly System.Collections.Concurrent.ConcurrentQueue<HubRequest> _hubRequests = new();
    private int _commandsReceived;
    private TaskCompletionSource? _revisionGate;
    private TaskCompletionSource? _commandGate;

    private ScriptedSnapshotHost(WebApplication app, IHubContext<ScriptedHub> hub, IncidentSnapshot initial)
    {
        _app = app;
        _hub = hub;
        _registration = app.Services.GetRequiredService<ClientRegistration>();
        Current = initial;
    }

    /// <summary>The port Kestrel bound; 0 until <see cref="StartAsync"/> has started it.</summary>
    public int Port { get; private set; }

    /// <summary>
    /// What the host would say if asked right now: served by <c>GET /snapshot</c>, and its
    /// epoch and revision by <c>GET /revision</c>. Set it to move the host forward (or, with a new
    /// epoch, to model a host that started sharing again).
    /// </summary>
    public IncidentSnapshot Current { get; set; }

    /// <summary>
    /// When set, <c>POST /command</c> answers 400 with this reason instead of applying anything —
    /// the shape the real host produces from a domain guard.
    /// </summary>
    public string? RejectCommandsWith { get; set; }

    /// <summary>
    /// When set, <c>POST /command</c> answers with this status and no body instead of applying
    /// anything — a host failing in some way other than a domain guard's 400.
    /// </summary>
    public HttpStatusCode? FailCommandsWith { get; set; }

    /// <summary>
    /// How many commands reached <c>POST /command</c>. Lets a test prove a command was actually sent
    /// rather than inferring it from state that something else might have produced.
    /// </summary>
    public int CommandsReceived => _commandsReceived;

    /// <summary>The commands that reached <c>POST /command</c>, in the order they arrived.</summary>
    public IReadOnlyList<SyncCommand> ReceivedCommands => _received.ToArray();

    /// <summary>
    /// Every request that reached the hub's path — negotiate, transport and close — in arrival order,
    /// so a test can see which transport the client chose and how often it negotiated (#781).
    /// </summary>
    public IReadOnlyList<HubRequest> HubRequests => _hubRequests.ToArray();

    /// <summary>
    /// When set, the hub answers an SSE stream request with 404 — a network that breaks the one
    /// transport the client speaks, which leaves it no other to fall back to.
    /// </summary>
    public bool RefuseServerSentEvents { get; set; }

    /// <summary>
    /// When set, <c>GET /revision</c> answers with this status and no body — a reconcile pass that
    /// reaches the host but cannot learn its position.
    /// </summary>
    public HttpStatusCode? FailRevisionWith { get; set; }

    /// <summary>
    /// When set, <c>GET /snapshot</c> answers with a body one byte over
    /// <see cref="SyncProtocol.MaxResponseBytes"/>, streamed so the test host never holds it.
    /// </summary>
    public bool ServeOversizedSnapshot { get; set; }

    /// <summary>
    /// The host's clock as <c>GET /revision</c> reports it, read when the request is answered. The
    /// wall clock by default, like the real host; a function returning null answers without it, which
    /// is what a host older than protocol 14 does.
    /// </summary>
    public Func<DateTimeOffset?> HostTime { get; set; } = () => TimeProvider.System.GetUtcNow();

    public static async Task<ScriptedSnapshotHost> StartAsync(IncidentSnapshot initial, string version = "1.0.0")
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();

        var (cert, _) = SyncCertificate.Generate();

        // Port 0: the OS picks a free port during the bind, read back once started (see
        // TestHost.StartOnFreePortAsync for why not to pick one first).
        builder.WebHost.UseKestrel(o => o.Listen(IPAddress.Loopback, 0, l => l.UseHttps(cert)));
        builder.Services.AddSingleton(new ClientRegistration());
        builder.Services.AddSignalR().AddJsonProtocol(o =>
            o.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
        builder.Services.ConfigureHttpJsonOptions(o =>
            o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

        var app = builder.Build();
        var host = new ScriptedSnapshotHost(app, app.Services.GetRequiredService<IHubContext<ScriptedHub>>(), initial);

        app.Use(async (context, next) =>
        {
            if (context.Request.Path.StartsWithSegments(SyncProtocol.HubPath, StringComparison.Ordinal))
            {
                var request = new HubRequest(
                    context.Request.Method,
                    context.Request.Path.Value ?? string.Empty,
                    context.Request.Headers.Accept.ToString(),
                    context.WebSockets.IsWebSocketRequest);
                host._hubRequests.Enqueue(request);
                if (host.RefuseServerSentEvents && request.IsServerSentEvents)
                {
                    context.Response.StatusCode = StatusCodes.Status404NotFound;
                    return;
                }
            }

            await next();
        });

        app.MapHub<ScriptedHub>(SyncProtocol.HubPath);
        app.MapGet(
            SyncProtocol.VersionPath,
            () => Results.Json(
                new VersionInfo(version, SyncProtocol.ProtocolVersion, SyncProtocol.MinimumProtocolVersion), SyncJson.Options));
        app.MapGet(SyncProtocol.SnapshotPath, () => host.ServeOversizedSnapshot
            ? Results.Stream(OversizedBodyAsync, "application/json")
            : Results.Json(host.Current, SyncJson.Options));
        app.MapGet(SyncProtocol.RevisionPath, async (CancellationToken aborted) =>
        {
            if (host._revisionGate is { } gate)
            {
                // Counted only once held: an answered request, like the pass ConnectAsync runs, is
                // over before a test could act on it (see WaitForRevisionRequestAsync).
                host._revisionRequests.Release();
                await gate.Task.WaitAsync(aborted);
            }

            return host.FailRevisionWith is { } status
                ? Results.StatusCode((int)status)
                : Results.Json(new RevisionInfo(host.Current.Revision, host.Current.Epoch, host.HostTime()), SyncJson.Options);
        });
        app.MapGet(SyncProtocol.MasterDataPath, () => Results.Content(
            MasterDataJson.Serialize(MasterDataSet.Empty), "application/json"));

        // Answers like the real host -- the fresh snapshot as the 200 body, or a 400 carrying the
        // reason -- but deliberately pushes nothing. That is what makes "the sender converges from its
        // own response" observable at all: on the real host a broadcast is dispatched before the
        // response is written, so it could always have been the broadcast that did it.
        app.MapPost(SyncProtocol.CommandPath, async (SyncCommand command, CancellationToken aborted) =>
        {
            Interlocked.Increment(ref host._commandsReceived);
            host._received.Enqueue(command);
            if (host._commandGate is { } gate)
            {
                host._commandRequests.Release();
                await gate.Task.WaitAsync(aborted);
            }

            if (host.FailCommandsWith is { } status)
            {
                return Results.StatusCode((int)status);
            }

            return host.RejectCommandsWith is { } reason
                ? Results.BadRequest(reason)
                : Results.Json(host.Current, SyncJson.Options);
        });

        await app.StartAsync();
        host.Port = new Uri(app.Urls.First()).Port;
        return host;
    }

    /// <summary>
    /// Pushes one snapshot down the hub, without changing <see cref="Current"/> — so a test can send
    /// a snapshot the host has already superseded, which is what a delayed broadcast looks like.
    /// Waits for the first client to be registered: SignalR reports it as connected a moment earlier,
    /// and a push in between would reach nobody.
    /// </summary>
    public async Task PushAsync(IncidentSnapshot snapshot)
    {
        await _registration.Registered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await _hub.Clients.All.SendAsync(SyncProtocol.SnapshotMethod, snapshot);
    }

    /// <summary>
    /// From now on, every <c>GET /revision</c> is held open until <see cref="ReleaseRevisionRequests"/>
    /// — a host that accepted the request and then went silent, which is what a half-open link looks
    /// like from the client's side.
    /// </summary>
    public void HoldRevisionRequests() =>
        _revisionGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Lets every held <c>GET /revision</c> answer, and stops holding new ones.</summary>
    public void ReleaseRevisionRequests()
    {
        var gate = _revisionGate;
        _revisionGate = null;
        gate?.TrySetResult();
    }

    /// <summary>
    /// Completes once one more <c>GET /revision</c> is being held (see <see cref="HoldRevisionRequests"/>)
    /// — proof that a reconcile pass is in flight, so a test never has to guess that it "very likely" is.
    /// </summary>
    /// <remarks>
    /// Requests answered straight away do not count. ConnectAsync runs a pass of its own, and when that
    /// one counted, this returned before the tick's pass existed — so a test that then advanced time
    /// past the pass's deadline did so before the deadline was armed, and waited on it forever.
    /// </remarks>
    public async Task WaitForRevisionRequestAsync(TimeSpan? timeout = null)
    {
        if (!await _revisionRequests.WaitAsync(timeout ?? TimeSpan.FromSeconds(5)))
        {
            throw new TimeoutException("No GET /revision reached the scripted host.");
        }
    }

    /// <summary>
    /// From now on, every <c>POST /command</c> is held open, unanswered, until
    /// <see cref="ReleaseCommands"/> — a host still busy applying what it was sent.
    /// </summary>
    public void HoldCommands() =>
        _commandGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Lets every held <c>POST /command</c> answer. Holding goes on only if <paramref name="keepHolding"/>.</summary>
    public void ReleaseCommands(bool keepHolding = false)
    {
        var gate = _commandGate;
        _commandGate = keepHolding
            ? new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously)
            : null;
        gate?.TrySetResult();
    }

    /// <summary>Completes once one more <c>POST /command</c> is being held (see <see cref="HoldCommands"/>).</summary>
    public async Task WaitForHeldCommandAsync(TimeSpan? timeout = null)
    {
        if (!await _commandRequests.WaitAsync(timeout ?? TimeSpan.FromSeconds(5)))
        {
            throw new TimeoutException("No POST /command reached the scripted host.");
        }
    }

    public async ValueTask DisposeAsync()
    {
        ReleaseRevisionRequests();
        ReleaseCommands();
        await _app.DisposeAsync();
        _revisionRequests.Dispose();
        _commandRequests.Dispose();
    }

    private static async Task OversizedBodyAsync(Stream body)
    {
        var chunk = new byte[64 * 1024];
        Array.Fill(chunk, (byte)' ');
        for (var remaining = SyncProtocol.MaxResponseBytes + 1; remaining > 0; remaining -= chunk.Length)
        {
            await body.WriteAsync(chunk.AsMemory(0, (int)Math.Min(chunk.Length, remaining)));
        }
    }

    /// <summary>Completes once the server has added the first client to <c>Clients.All</c>.</summary>
    internal sealed class ClientRegistration
    {
        public TaskCompletionSource Registered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    /// <summary>Unlike <see cref="IncidentHub"/> it sends nothing by itself: the test does all the pushing.</summary>
    [System.Diagnostics.CodeAnalysis.SuppressMessage(
        "Performance",
        "CA1812",
        Justification = "SignalR creates it, through MapHub.")]
    internal sealed class ScriptedHub(ClientRegistration registration) : Hub
    {
        public override Task OnConnectedAsync()
        {
            registration.Registered.TrySetResult();
            return Task.CompletedTask;
        }
    }

    /// <summary>One request to the hub's path, as <see cref="HubRequests"/> records it.</summary>
    internal sealed record HubRequest(string Method, string Path, string Accept, bool IsWebSocket)
    {
        public bool IsNegotiate => Path.EndsWith("/negotiate", StringComparison.Ordinal);

        public bool IsServerSentEvents =>
            Method == "GET" && Accept.Contains("text/event-stream", StringComparison.Ordinal);
    }
}
