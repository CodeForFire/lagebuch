using System.Text.Json.Serialization;
using LageBuch.Domain;
using LageBuch.Domain.Etb;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using static LageBuch.Sync.Hosting.Tests.SnapshotFixture;

namespace LageBuch.Sync.Hosting.Tests;

/// <summary>
/// The push channel runs on Server-Sent Events and nothing else (#781). SignalR's default
/// negotiation tried WebSockets first; the socket checked the host's self-signed certificate against
/// the system store, failed with UntrustedRoot, and the client negotiated a second time before
/// settling on SSE — on every connect and every reconnect. The hub only pushes snapshots, which is
/// exactly what an SSE stream carries, so the client now asks for that transport directly.
/// </summary>
public class HubTransportTests
{
    [Fact]
    public async Task A_joined_client_negotiates_once_and_listens_over_server_sent_events()
    {
        await using var host = await ScriptedSnapshotHost.StartAsync(BaseSnapshot());
        await using var client = await ConnectAsync(host);

        // A push that arrives proves the stream is up, not merely requested.
        await host.PushAsync(Revised(host.Current, 1, "Lage erkundet"));
        await WaitForClient(client, () => JournalOf(client).Contains("Lage erkundet"), "the pushed snapshot");

        var requests = host.HubRequests;
        Assert.Single(requests, r => r.IsNegotiate);
        Assert.Contains(requests, r => r.IsServerSentEvents);
        Assert.DoesNotContain(requests, r => r.IsWebSocket);
    }

    // Long polling is not a fallback either: it was never exercised, and the reconcile poll already
    // keeps a device converging when no push arrives. A network that breaks SSE fails the join, where
    // the Lagebuchführer sees it, instead of quietly switching to a third transport.
    [Fact]
    public async Task A_host_that_refuses_server_sent_events_fails_the_join_rather_than_long_polling()
    {
        await using var host = await ScriptedSnapshotHost.StartAsync(BaseSnapshot());
        host.RefuseServerSentEvents = true;

        await Assert.ThrowsAnyAsync<Exception>(() => ConnectAsync(host));

        Assert.DoesNotContain(host.HubRequests, r => !r.IsNegotiate && !r.IsServerSentEvents);
    }

    // SignalR tells the client it is connected before the server adds it to Clients.All. A change made
    // in between was broadcast past the joining device, which then showed the old Stand until its next
    // reconcile pass, up to ten seconds later. A bare connection, without the session's own reconcile
    // pass, shows that the host sends the Stand by itself.
    [Fact]
    public async Task A_connecting_client_is_sent_the_current_state_without_waiting_for_a_change()
    {
        var clock = new FixedClock();
        var session = TestSession.StartNew(
            new InMemoryStore(),
            clock,
            new SessionOperator("Host", "FFB 1"),
            "/x.lagebuch",
            Array.Empty<(string, bool)>(),
            Array.Empty<(string, bool)>());
        var (host, port) = await TestHost.StartAsync(session, clock);
        await using var _ = host;
        session.AddJournalEntry(EtbDirection.Incoming, "Vor dem Beitritt");

        await using var hub = new HubConnectionBuilder()
            .WithUrl(new Uri($"https://127.0.0.1:{port}{SyncProtocol.HubPath}"), o =>
            {
                o.Headers.Add(SyncProtocol.PinHeader, TestHost.DefaultPin);
                o.Headers.Add(SyncProtocol.ProtocolHeader, $"{SyncProtocol.ProtocolVersion}");
                o.HttpMessageHandlerFactory = _ => TestHost.InsecureTrustAllHandler();
                o.Transports = HttpTransportType.ServerSentEvents;
            })
            .AddJsonProtocol(o => o.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter()))
            .Build();
        var received = new TaskCompletionSource<IncidentSnapshot>(TaskCreationOptions.RunContinuationsAsynchronously);
        hub.On<IncidentSnapshot>(SyncProtocol.SnapshotMethod, snapshot => received.TrySetResult(snapshot));
        await hub.StartAsync();

        var state = await received.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(1, state.Revision);
        Assert.Contains(state.Journal, e => e.Text == "Vor dem Beitritt");
    }
}
