using LageBuch.AppLogic;
using LageBuch.Domain;
using LageBuch.Domain.Etb;

namespace LageBuch.Sync.Hosting.Tests;

/// <summary>
/// The other half of #295: a command the host refuses used to vanish. <c>Send</c> discarded the task
/// and <c>SendAsync</c> called <c>EnsureSuccessStatusCode</c>, so a 400 went into a dropped task —
/// the operator's input was silently lost, which at an ELW is indistinguishable from the screen being
/// stale. And the snapshot the host already returns on success was thrown away.
/// </summary>
public class CommandRejectionTests
{
    private static readonly TimeSpan Never = TimeSpan.FromMinutes(10);

    private static LocalIncidentSession HostSession(FixedClock clock) => TestSession.StartNew(
        new InMemoryStore(),
        clock,
        new SessionOperator("Host", "FFB 1"),
        "/x.lagebuch",
        Array.Empty<(string, bool)>(),
        Array.Empty<(string, bool)>());

    private static async Task<string> NextRejection(RemoteIncidentSession client, TimeSpan? timeout = null)
    {
        var tcs = new TaskCompletionSource<string>();
        void Handler(string reason) => tcs.TrySetResult(reason);
        client.CommandRejected += Handler;
        try
        {
            return await tcs.Task.WaitAsync(timeout ?? TimeSpan.FromSeconds(5));
        }
        finally
        {
            client.CommandRejected -= Handler;
        }
    }

    [Fact]
    public async Task A_rejected_fire_and_forget_command_reaches_the_operator_with_the_hosts_reason()
    {
        var clock = new FixedClock();
        var hostSession = HostSession(clock);
        await using var host = new IncidentHost(hostSession, clock, "1.0.0", new ImmediateUiDispatcher(), "1234");
        var port = await TestHost.StartOnFreePortAsync(host);

        await using var client = await RemoteIncidentSession.ConnectAsync(
            "127.0.0.1",
            new SessionOperator("Client", "RUF 1"),
            "1.0.0",
            new ImmediateUiDispatcher(),
            new InMemoryTrustStore(),
            "1234",
            port,
            reconcileInterval: Never);

        var rejection = NextRejection(client);

        // Void, fire-and-forget, like the ~40 mutation methods on this class. An unknown entry id is a
        // KeyNotFoundException at the host, i.e. a 400. A fixed id rather than Guid.NewGuid(): the
        // host's sentence names the id, so a random one containing "400" failed the status-text
        // check below about once in 150 runs.
        client.EditJournalEntry(Guid.Parse("5d1c3a7e-0b6f-4e2a-9c81-2f7d6e5b1a39"), "geht nicht", null, null);

        var reason = await rejection;

        // The host's own German sentence, unquoted -- the 400 body is a JSON string literal (see
        // IncidentHostTests.A_rejected_command_answers_with_the_hosts_reason_as_a_json_string), not the
        // HTTP status text the operator used to get nothing of.
        Assert.Contains("nicht gefunden", reason, StringComparison.Ordinal);
        Assert.DoesNotContain("\"", reason, StringComparison.Ordinal);
        Assert.DoesNotContain("400", reason, StringComparison.Ordinal);
    }

    // #602: a peer that sends a stale or forged id gets one fixed German sentence back -- not the
    // exception's own text, which echoed the id and, for a Checklistenpunkt, was English.
    [Fact]
    public async Task An_unknown_id_is_answered_with_a_fixed_reason_that_echoes_nothing()
    {
        var clock = new FixedClock();
        var hostSession = HostSession(clock);
        await using var host = new IncidentHost(hostSession, clock, "1.0.0", new ImmediateUiDispatcher(), "1234");
        var port = await TestHost.StartOnFreePortAsync(host);

        await using var client = await RemoteIncidentSession.ConnectAsync(
            "127.0.0.1",
            new SessionOperator("Client", "RUF 1"),
            "1.0.0",
            new ImmediateUiDispatcher(),
            new InMemoryTrustStore(),
            "1234",
            port,
            reconcileInterval: Never);

        var forged = Guid.Parse("5d1c3a7e-0b6f-4e2a-9c81-2f7d6e5b1a39");
        var rejection = NextRejection(client);
        client.ToggleChecklistItem(forged);
        var reason = await rejection;

        Assert.Equal(IncidentHost.UnknownIdReason, reason);
        Assert.DoesNotContain(forged.ToString(), reason, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("not found", reason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task A_command_against_a_closed_incident_is_reported_with_the_domain_guards_words()
    {
        var clock = new FixedClock();
        var hostSession = HostSession(clock);
        await using var host = new IncidentHost(hostSession, clock, "1.0.0", new ImmediateUiDispatcher(), "1234");
        var port = await TestHost.StartOnFreePortAsync(host);

        await using var client = await RemoteIncidentSession.ConnectAsync(
            "127.0.0.1",
            new SessionOperator("Client", "RUF 1"),
            "1.0.0",
            new ImmediateUiDispatcher(),
            new InMemoryTrustStore(),
            "1234",
            port,
            reconcileInterval: Never);

        hostSession.Close();

        var rejection = NextRejection(client);
        client.AddJournalEntry(EtbDirection.Incoming, "Zu spät");

        Assert.Equal("Der Einsatz ist abgeschlossen und schreibgeschützt.", await rejection);
    }

    [Fact]
    public async Task An_awaited_command_throws_instead_of_raising_the_event()
    {
        // AddFileAsync/RemoveFileAsync are awaited by FilesViewModel, which catches and shows the
        // message itself. They must keep throwing, and must not *also* raise CommandRejected, or the
        // operator gets the same failure twice in two places.
        var clock = new FixedClock();
        var hostSession = HostSession(clock);
        await using var host = new IncidentHost(hostSession, clock, "1.0.0", new ImmediateUiDispatcher(), "1234");
        var port = await TestHost.StartOnFreePortAsync(host);

        await using var client = await RemoteIncidentSession.ConnectAsync(
            "127.0.0.1",
            new SessionOperator("Client", "RUF 1"),
            "1.0.0",
            new ImmediateUiDispatcher(),
            new InMemoryTrustStore(),
            "1234",
            port,
            reconcileInterval: Never);

        var raised = 0;
        client.CommandRejected += _ => Interlocked.Increment(ref raised);

        var rejected = await Assert.ThrowsAsync<CommandRejectedException>(
            () => client.RemoveFileAsync(Guid.NewGuid()));

        Assert.Contains("nicht gefunden", rejected.Message, StringComparison.Ordinal);
        Assert.Equal(0, Volatile.Read(ref raised));
    }

    [Fact]
    public async Task A_commands_own_response_brings_the_sender_up_to_date()
    {
        // Against a scripted host that answers with the fresh snapshot and pushes nothing at all, so the
        // only thing that can have updated the client is the response to its own command.
        var basis = SnapshotFixture.BaseSnapshot();
        await using var scripted = await ScriptedSnapshotHost.StartAsync(basis);
        await using var client = await SnapshotFixture.ConnectAsync(scripted, Never);

        scripted.Current = SnapshotFixture.Revised(basis, 1, "Vom Host übernommen");

        await client.SendAsync(new AddJournalEntryCommand(
            new OperatorDto("Client", "RUF 1"), EtbDirection.Incoming, "Meldung", null, null));

        Assert.Equal(1, scripted.CommandsReceived);
        Assert.Equal(new[] { "Vom Host übernommen" }, SnapshotFixture.JournalOf(client));
    }

    [Fact]
    public async Task A_command_the_host_fails_with_a_server_error_reaches_the_operator()
    {
        // Not a 400, so not a domain guard -- but the connection stays up and the revision does not
        // move, so neither Disconnected nor the reconcile poll would ever notice. Swallowing this would
        // lose the operator's input silently while the footer kept reporting a confirmed Stand.
        var basis = SnapshotFixture.BaseSnapshot();
        await using var scripted = await ScriptedSnapshotHost.StartAsync(basis);
        await using var client = await SnapshotFixture.ConnectAsync(scripted, Never);

        scripted.FailCommandsWith = System.Net.HttpStatusCode.InternalServerError;

        var rejection = NextRejection(client);
        client.AddJournalEntry(EtbDirection.Incoming, "Geht verloren");

        Assert.Equal("Der Host hat die Änderung nicht angenommen (Fehler 500).", await rejection);
        Assert.DoesNotContain("Geht verloren", SnapshotFixture.JournalOf(client));
    }

    [Theory]
    [InlineData(System.Net.HttpStatusCode.Unauthorized, "Der Host hat die PIN nicht angenommen.")]
    [InlineData(System.Net.HttpStatusCode.TooManyRequests, "Der Host nimmt nach zu vielen Fehlversuchen gerade nichts an.")]
    [InlineData(System.Net.HttpStatusCode.UpgradeRequired, "Dieses Gerät ist zu alt für den Host. Bitte dieses Gerät aktualisieren.")]
    [InlineData(System.Net.HttpStatusCode.RequestEntityTooLarge, "Die Änderung ist zu groß für den Host.")]
    public async Task A_refusal_from_the_hosts_own_middleware_says_what_it_means(System.Net.HttpStatusCode status, string expected)
    {
        // These are the statuses the host's PIN gate, protocol gate and Kestrel produce, plus the 429
        // an older host's rate limiter still sends.
        // "Fehler 426" tells a Lagebuchführer nothing; the sentence tells them which device to update.
        var basis = SnapshotFixture.BaseSnapshot();
        await using var scripted = await ScriptedSnapshotHost.StartAsync(basis);
        await using var client = await SnapshotFixture.ConnectAsync(scripted, Never);

        scripted.FailCommandsWith = status;

        var rejection = NextRejection(client);
        client.AddJournalEntry(EtbDirection.Incoming, "Abgewiesen");

        Assert.Equal(expected, await rejection);
    }

    [Fact]
    public async Task A_rejection_reason_cannot_reorder_or_break_the_banner()
    {
        // The reason is a sync peer's text on the Lagebuchführer's screen: a right-to-left override
        // would make it read backwards, and control characters would break the line.
        var basis = SnapshotFixture.BaseSnapshot();
        await using var scripted = await ScriptedSnapshotHost.StartAsync(basis);
        await using var client = await SnapshotFixture.ConnectAsync(scripted, Never);

        scripted.RejectCommandsWith = "Punkt\u202E A\u200B ist\u0007\r\nunbekannt.";

        var rejection = NextRejection(client);
        client.AddJournalEntry(EtbDirection.Incoming, "Wird abgelehnt");

        Assert.Equal("Punkt A ist  unbekannt.", await rejection);
    }

    [Fact]
    public async Task An_oversized_rejection_reason_is_cut_to_banner_length()
    {
        // The 400 body comes from a sync peer, which is outside the trust boundary; it ends up on a
        // banner, so however much the host sends, only a banner's worth is read and shown.
        var basis = SnapshotFixture.BaseSnapshot();
        await using var scripted = await ScriptedSnapshotHost.StartAsync(basis);
        await using var client = await SnapshotFixture.ConnectAsync(scripted, Never);

        scripted.RejectCommandsWith = new string('x', 1_000_000);

        var rejection = NextRejection(client);
        client.AddJournalEntry(EtbDirection.Incoming, "Wird abgelehnt");

        var reason = await rejection;
        Assert.InRange(reason.Length, 1, 300);
    }

    [Fact]
    public async Task A_rejected_command_leaves_the_clients_state_alone()
    {
        var basis = SnapshotFixture.BaseSnapshot();
        await using var scripted = await ScriptedSnapshotHost.StartAsync(SnapshotFixture.Revised(basis, 2, "Unverändert"));
        await using var client = await SnapshotFixture.ConnectAsync(scripted, Never);

        scripted.RejectCommandsWith = "Punkt A ist unbekannt.";

        var rejection = NextRejection(client);
        client.AddJournalEntry(EtbDirection.Incoming, "Wird abgelehnt");

        Assert.Equal("Punkt A ist unbekannt.", await rejection);
        Assert.Equal(new[] { "Unverändert" }, SnapshotFixture.JournalOf(client));
    }

    private static async Task<(LocalIncidentSession HostSession, Guid SicherheitId)> TwoTruppsOfOneFahrzeug(FixedClock clock)
    {
        var hostSession = HostSession(clock);
        await hostSession.AddScbaTruppAsync("Angriffstrupp", Domain.Atemschutz.TruppMember.Crew("Müller", "Schmidt"), 300, callSign: "HLF 1");
        await hostSession.AddScbaTruppAsync("Sicherheitstrupp", Domain.Atemschutz.TruppMember.Crew("Huber", "Maier"), 290, callSign: "HLF 1");
        return (hostSession, hostSession.Incident.ScbaTrupps[^1].Id);
    }

    private static Task<RemoteIncidentSession> Join(int port) => RemoteIncidentSession.ConnectAsync(
        "127.0.0.1",
        new SessionOperator("Client", "RUF 1"),
        "1.0.0",
        new ImmediateUiDispatcher(),
        new InMemoryTrustStore(),
        "1234",
        port,
        reconcileInterval: Never);

    // CodeRabbit on #986: the Trupp-Art change is awaited, so its caller writes the ETB line only for
    // a change the host made -- yet it still reports a refusal on the banner, as a void mutation does,
    // because the Atemschutz row has no field of its own to show it in.
    [Fact]
    public async Task A_refused_trupp_art_change_answers_false_and_reaches_the_operator()
    {
        var clock = new FixedClock();
        var (hostSession, sicherheitId) = await TwoTruppsOfOneFahrzeug(clock);
        await using var host = new IncidentHost(hostSession, clock, "1.0.0", new ImmediateUiDispatcher(), "1234");
        var port = await TestHost.StartOnFreePortAsync(host);
        await using var client = await Join(port);
        var rejection = NextRejection(client);

        var accepted = await client.ChangeScbaTruppTypeAsync(sicherheitId, "Angriffstrupp", 30, 10);

        Assert.False(accepted);
        Assert.Equal("„HLF 1 · Angriffstrupp“ ist bereits eingetragen.", await rejection);
        Assert.Equal("Sicherheitstrupp", hostSession.Incident.ScbaTrupps.Single(t => t.Id == sicherheitId).Designation);
    }

    [Fact]
    public async Task An_accepted_trupp_art_change_answers_true()
    {
        var clock = new FixedClock();
        var (hostSession, sicherheitId) = await TwoTruppsOfOneFahrzeug(clock);
        await using var host = new IncidentHost(hostSession, clock, "1.0.0", new ImmediateUiDispatcher(), "1234");
        var port = await TestHost.StartOnFreePortAsync(host);
        await using var client = await Join(port);

        var accepted = await client.ChangeScbaTruppTypeAsync(sicherheitId, "CSA-Trupp", 20, 6);

        Assert.True(accepted);
        Assert.Equal("CSA-Trupp", client.Incident.ScbaTrupps.Single(t => t.Id == sicherheitId).Designation);
    }
}
