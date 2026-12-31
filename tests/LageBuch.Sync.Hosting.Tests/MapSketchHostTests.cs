using LageBuch.Domain;

namespace LageBuch.Sync.Hosting.Tests;

public class MapSketchHostTests
{
    [Fact]
    public async Task What_a_client_draws_changes_and_removes_reaches_the_host_and_every_peer()
    {
        var clock = new FixedClock();
        var hostSession = TestSession.StartNew(
            new InMemoryStore(), clock, new SessionOperator("Host", "FFB 1"), "/x.lagebuch", Array.Empty<(string, bool)>(), Array.Empty<(string, bool)>());
        var (host, port) = await TestHost.StartAsync(hostSession, clock, "1.0.0");
        await using var _ = host;
        await using var drawer = await Join(port, "A");
        await using var observer = await Join(port, "B");

        await Seen(observer, i => i.MapSketches.Count == 1, () =>
            drawer.AddMapSketch("riegelstellung", "Riegelstellung", isArea: false, [new(48.1785, 11.2555), new(48.1763, 11.2588)]));
        var id = hostSession.Incident.MapSketches[0].Id;

        await Seen(observer, i => i.MapSketches[0].IsPlanned, () =>
            drawer.ChangeMapSketchAsync(id, "Nord", [new(48, 11), new(49, 11), new(49, 12)], isPlanned: true, isReversed: true, hasArrows: true));
        var seen = observer.Incident.MapSketches[0];
        Assert.Equal((id, "riegelstellung", "Nord", 3), (seen.Id, seen.Key, seen.Label, seen.Points.Count));
        Assert.Equal((true, true, "A (RUF 1)"), (seen.IsReversed, seen.HasArrows, seen.DrawnBy));

        await Seen(observer, i => i.MapSketches[0].Label is null, () => drawer.ChangeMapSketchAsync(id, label: string.Empty));
        Assert.Equal(3, hostSession.Incident.MapSketches[0].Points.Count);

        await Seen(observer, i => i.MapSketches.Count == 0, () => drawer.RemoveMapSketch(id));
        Assert.Empty(hostSession.Incident.MapSketches);
    }

    private static Task<RemoteIncidentSession> Join(int port, string name) =>
        RemoteIncidentSession.ConnectAsync(
            "127.0.0.1", new SessionOperator(name, "RUF 1"), "1.0.0", new ImmediateUiDispatcher(), new InMemoryTrustStore(), TestHost.DefaultPin, port);

    private static async Task Seen(RemoteIncidentSession observer, Func<Incident, bool> expected, Action act)
    {
        var seen = new TaskCompletionSource();
        void Check()
        {
            if (expected(observer.Incident))
            {
                seen.TrySetResult();
            }
        }

        observer.Changed += Check;
        act();
        await seen.Task.WaitAsync(TimeSpan.FromSeconds(5));
        observer.Changed -= Check;
    }
}
