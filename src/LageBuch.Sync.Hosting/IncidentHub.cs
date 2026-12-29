using Microsoft.AspNetCore.SignalR;

namespace LageBuch.Sync.Hosting;

/// <summary>
/// The push channel. Clients connect and receive <see cref="SyncProtocol.SnapshotMethod"/> messages
/// carrying the full <see cref="IncidentSnapshot"/>: once on connecting, then after every applied
/// command. The hub itself carries no server-callable methods.
/// </summary>
public sealed class IncidentHub(IncidentHost host) : Hub
{
    /// <summary>
    /// Sends the caller the current state. SignalR reports a client as connected before the server has
    /// added it to <c>Clients.All</c>, so a change in between is broadcast past it. This runs once it is
    /// added and closes that gap; a client that already holds the state discards the copy.
    /// </summary>
    public override async Task OnConnectedAsync() =>
        await Clients.Caller.SendAsync(SyncProtocol.SnapshotMethod, await host.CurrentSnapshotAsync());
}
