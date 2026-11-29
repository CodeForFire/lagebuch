using LageBuch.AppLogic;
using LageBuch.AppLogic.Services;
using LageBuch.AppLogic.ViewModels;
using LageBuch.Domain;
using LageBuch.Domain.Atemschutz;
using LageBuch.Domain.Etb;
using LageBuch.Domain.Leadership;
using LageBuch.Domain.Tasks;
using LageBuch.Domain.Time;
using LageBuch.Persistence.MasterData;
using Microsoft.AspNetCore.SignalR.Client;

namespace LageBuch.Sync.Hosting.Tests;

/// <summary>
/// End-to-end multi-device acceptance: one device hosts an incident over loopback and another joins
/// as a thin client, both driving the real <see cref="IncidentWorkspaceViewModel"/>. Asserts that
/// edits converge in both directions through the VM layer, that the host closing the incident flips
/// the client's workspace read-only, and that losing the host disconnects then returns the client
/// Home (#52 §4/§5/§7).
/// </summary>
public class WorkspaceCollaborationTests
{
    private static LocalIncidentSession HostSession(FixedClock clock) =>
        TestSession.StartNew(
            new InMemoryStore(),
            clock,
            new SessionOperator("Host", "FFB 1"),
            "/x.lagebuch",
            new[] { ("Punkt A", false) },
            Array.Empty<(string, bool)>());

    private static IncidentWorkspaceViewModel Workspace(IIncidentSession session, IClock clock) =>
        new(
            session,
            clock,
            new NoTicker(),
            MasterDataSet.Empty,
            new NoDialogs(),
            new NoAlarm(),
            new NoopIncidentHostController());

    // Completes once the client's cached incident satisfies <paramref name="condition"/>, re-checked
    // on every host broadcast (times out so a broken push fails fast).
    //
    // Use this rather than counting NextChange calls whenever one user action fans out into more than
    // one command: the commands travel as separate POSTs, and the host broadcasts a fresh snapshot per
    // command it applies. The number of broadcasts the client ends up seeing is not fixed — the guard
    // drops whichever of a response and its broadcast arrives second — so only the converged state is
    // a sound thing to wait for (#326).
    //
    // Waiting on the client also settles the host: IncidentHost broadcasts from inside the session's
    // Changed raise, which the host's own workspace (subscribed first, at construction) has already
    // handled -- so anything the client can see, the host has applied and projected into its header.
    private static async Task WaitForClient(
        RemoteIncidentSession session,
        Func<bool> condition,
        string description,
        TimeSpan? timeout = null)
    {
        var tcs = new TaskCompletionSource();
        void Handler()
        {
            if (condition())
            {
                tcs.TrySetResult();
            }
        }

        // Subscribe before the first evaluation, so a broadcast can't slip through the gap between them.
        session.Changed += Handler;
        try
        {
            Handler();
            await tcs.Task.WaitAsync(timeout ?? TimeSpan.FromSeconds(5));
        }
        catch (TimeoutException ex)
        {
            throw new TimeoutException($"Timed out waiting for {description}.", ex);
        }
        finally
        {
            session.Changed -= Handler;
        }
    }

    // Completes when the client next applies a host broadcast (times out so a broken push fails fast).
    private static Task NextChange(RemoteIncidentSession session, TimeSpan? timeout = null)
    {
        var tcs = new TaskCompletionSource();
        void Handler() => tcs.TrySetResult();
        session.Changed += Handler;
        return tcs.Task.WaitAsync(timeout ?? TimeSpan.FromSeconds(5))
            .ContinueWith(
                t =>
                {
                    session.Changed -= Handler;
                    t.GetAwaiter().GetResult();
                },
                TaskContinuationOptions.ExecuteSynchronously);
    }

    [Fact]
    public async Task Client_workspace_reflects_an_edit_made_on_the_host()
    {
        var clock = new FixedClock();
        var hostSession = HostSession(clock);
        var (host, port) = await TestHost.StartAsync(hostSession, clock);
        await using var _ = host;

        await using var client = await RemoteIncidentSession.ConnectAsync(
            "127.0.0.1", new SessionOperator("Client", "RUF 1"), "1.0.0", new ImmediateUiDispatcher(), new InMemoryTrustStore(), TestHost.DefaultPin, port);
        var clientWs = Workspace(client, clock);

        var change = NextChange(client);
        hostSession.AddJournalEntry(EtbDirection.Incoming, "Lage erkundet", "Leitstelle", "ELW");
        await change;

        Assert.Contains(clientWs.Etb.Entries, e => e.Text == "Lage erkundet");
    }

    [Fact]
    public async Task Host_workspace_reflects_an_edit_made_on_a_client()
    {
        var clock = new FixedClock();
        var hostSession = HostSession(clock);
        var hostWs = Workspace(hostSession, clock);
        var (host, port) = await TestHost.StartAsync(hostSession, clock);
        await using var _ = host;

        await using var client = await RemoteIncidentSession.ConnectAsync(
            "127.0.0.1", new SessionOperator("Client", "RUF 1"), "1.0.0", new ImmediateUiDispatcher(), new InMemoryTrustStore(), TestHost.DefaultPin, port);

        var change = NextChange(client);
        client.AddJournalEntry(EtbDirection.Outgoing, "Rückmeldung an ILS", "ELW", "Leitstelle");
        await change; // the client's own command has round-tripped through the host broadcast

        // The host's own UI sees the client's contribution live (not only after a host edit).
        Assert.Contains(hostWs.Etb.Entries, e => e.Text == "Rückmeldung an ILS");
        var entry = Assert.Single(hostSession.Incident.Journal, e => e.Text == "Rückmeldung an ILS");
        Assert.Equal("Client (RUF 1)", entry.EnteredBy); // attributed to the device that typed it (§6)
    }

    [Fact]
    public async Task A_client_files_its_entry_under_an_abschnitt_and_moves_it_to_another()
    {
        var clock = new FixedClock();
        var hostSession = HostSession(clock);
        hostSession.AddCommandNode(CommandNodeKind.Abschnitt, "Nord");
        hostSession.AddCommandNode(CommandNodeKind.Abschnitt, "Süd");
        var nord = hostSession.Incident.CommandNodes.Single(n => n.Name == "Nord").Id;
        var sued = hostSession.Incident.CommandNodes.Single(n => n.Name == "Süd").Id;
        var (host, port) = await TestHost.StartAsync(hostSession, clock);
        await using var _ = host;

        await using var client = await RemoteIncidentSession.ConnectAsync(
            "127.0.0.1", new SessionOperator("Client", "RUF 1"), "1.0.0", new ImmediateUiDispatcher(), new InMemoryTrustStore(), TestHost.DefaultPin, port);

        var added = NextChange(client);
        var id = client.AddJournalEntry(EtbDirection.Internal, "Riegelstellung aufgebaut", sectionId: nord);
        await added;
        Assert.Equal("Nord", hostSession.Incident.Journal.Single(e => e.Id == id).SectionName);

        var moved = NextChange(client);
        client.AssignJournalEntrySection(id, sued);
        await moved;
        Assert.Equal(sued, hostSession.Incident.Journal.Single(e => e.Id == id).SectionId);
        Assert.Equal("Süd", client.Incident.Journal.Single(e => e.Id == id).SectionName);
    }

    [Fact]
    public async Task Client_workspace_reflects_a_journal_entry_edited_on_the_host()
    {
        var clock = new FixedClock();
        var hostSession = HostSession(clock);
        var entry = hostSession.Incident.AddJournalEntry(
            clock,
            new SessionOperator("Host", "FFB 1"),
            EtbDirection.Incoming,
            "Lage erkundet",
            "Leitstelle",
            "ELW");
        var (host, port) = await TestHost.StartAsync(hostSession, clock);
        await using var _ = host;

        await using var client = await RemoteIncidentSession.ConnectAsync(
            "127.0.0.1", new SessionOperator("Client", "RUF 1"), "1.0.0", new ImmediateUiDispatcher(), new InMemoryTrustStore(), TestHost.DefaultPin, port);
        var clientWs = Workspace(client, clock);
        Assert.Contains(clientWs.Etb.Entries, e => e.Text == "Lage erkundet");

        var change = NextChange(client);
        hostSession.EditJournalEntry(entry.Id, "Lage erkundet, Rückzug angeordnet", entry.From, entry.To);
        await change;

        Assert.Contains(clientWs.Etb.Entries, e => e.Text == "Lage erkundet, Rückzug angeordnet");
        Assert.DoesNotContain(clientWs.Etb.Entries, e => e.Text == "Lage erkundet");
    }

    [Fact]
    public async Task Host_closing_the_incident_flips_the_client_workspace_read_only()
    {
        var clock = new FixedClock();
        var hostSession = HostSession(clock);
        var (host, port) = await TestHost.StartAsync(hostSession, clock);
        await using var _ = host;

        await using var client = await RemoteIncidentSession.ConnectAsync(
            "127.0.0.1", new SessionOperator("Client"), "1.0.0", new ImmediateUiDispatcher(), new InMemoryTrustStore(), TestHost.DefaultPin, port);
        var clientWs = Workspace(client, clock);
        Assert.False(clientWs.IsReadOnly);

        var change = NextChange(client);
        hostSession.Close();
        await change;

        Assert.True(clientWs.IsReadOnly);
    }

    [Fact]
    public async Task A_read_only_flip_from_the_host_keeps_the_client_on_its_open_module()
    {
        // The flip rebuilds every module on the client because of something done on another
        // device; the rail must not jump back to the first tab under the user (#542).
        var clock = new FixedClock();
        var hostSession = HostSession(clock);
        var (host, port) = await TestHost.StartAsync(hostSession, clock);
        await using var _ = host;

        await using var client = await RemoteIncidentSession.ConnectAsync(
            "127.0.0.1", new SessionOperator("Client"), "1.0.0", new ImmediateUiDispatcher(), new InMemoryTrustStore(), TestHost.DefaultPin, port);
        var clientWs = Workspace(client, clock);
        clientWs.SelectedNavItem = clientWs.NavItems.Single(i => i.ModuleKey == NavModules.Scba);

        var change = NextChange(client);
        hostSession.Close();
        await change;

        Assert.True(clientWs.IsReadOnly);
        Assert.Same(clientWs.Scba, clientWs.SelectedNavItem?.Content);
    }

    [Fact]
    public async Task Client_header_reflects_einsatzdaten_edited_on_the_host()
    {
        var clock = new FixedClock();
        var hostSession = HostSession(clock);
        var (host, port) = await TestHost.StartAsync(hostSession, clock);
        await using var _ = host;

        await using var client = await RemoteIncidentSession.ConnectAsync(
            "127.0.0.1", new SessionOperator("Client"), "1.0.0", new ImmediateUiDispatcher(), new InMemoryTrustStore(), TestHost.DefaultPin, port);
        var clientWs = Workspace(client, clock);
        Assert.Equal("Unbenannter Einsatz", clientWs.HeroText);

        var change = NextChange(client);
        hostSession.SetKeyword("B3P");
        await change;
        change = NextChange(client);
        hostSession.SetAddress("Hauptstr. 12", "FFB");
        await change;

        // The header is a projection refreshed on every host broadcast, not only for the number.
        Assert.Equal("B3P", clientWs.HeroText);
        Assert.Equal("Hauptstr. 12, FFB", clientWs.AddressDisplay);
    }

    [Fact]
    public async Task Host_header_reflects_einsatzdaten_saved_in_a_clients_dialog()
    {
        var clock = new FixedClock();
        var hostSession = HostSession(clock);
        var hostWs = Workspace(hostSession, clock);
        var (host, port) = await TestHost.StartAsync(hostSession, clock);
        await using var _ = host;

        await using var client = await RemoteIncidentSession.ConnectAsync(
            "127.0.0.1", new SessionOperator("Client"), "1.0.0", new ImmediateUiDispatcher(), new InMemoryTrustStore(), TestHost.DefaultPin, port);
        var clientWs = Workspace(client, clock);

        clientWs.EditIncidentDataCommand.Execute(null);
        var dialog = clientWs.PendingIncidentDataDialog!;
        dialog.IncidentNumber = "B 1.2 260715 123";
        dialog.Street = "Hauptstr. 12";

        // Save sends two commands (number, address) that broadcast back one at a time, so wait for
        // both to have landed rather than for a fixed number of broadcasts.
        dialog.SaveCommand.Execute(null);
        await WaitForClient(
            client,
            () => client.Incident.IncidentNumber is not null && client.Incident.Street is not null,
            "the Einsatznummer and the Adresse to round-trip back to the client");

        Assert.Equal("B 1.2 260715 123", hostSession.Incident.IncidentNumber!.Value);
        Assert.Equal("Hauptstr. 12", hostSession.Incident.Street);
        Assert.Equal("B 1.2 260715 123", hostWs.HeroText);
        Assert.Equal("Hauptstr. 12", hostWs.AddressDisplay);
        Assert.Equal("B 1.2 260715 123", clientWs.HeroText);
    }

    [Fact]
    public async Task Tasks_converge_between_host_and_client()
    {
        var clock = new FixedClock();
        var hostSession = HostSession(clock);
        var (host, port) = await TestHost.StartAsync(hostSession, clock);
        await using var _ = host;

        await using var client = await RemoteIncidentSession.ConnectAsync(
            "127.0.0.1",
            new SessionOperator("Client", "RUF 1"),
            "1.0.0",
            new ImmediateUiDispatcher(),
            new InMemoryTrustStore(),
            TestHost.DefaultPin,
            port);

        // Host creates -> client sees it appear with a host-clock due time.
        var change = NextChange(client);
        hostSession.AddTask("Tür sichern", "FFB 1/44/1", TaskImportance.High, TaskUrgency.High, 5);
        await change;

        var task = Assert.Single(client.Incident.Tasks);
        Assert.Equal("Tür sichern", task.Text);
        Assert.Equal(clock.Now.AddMinutes(5), task.DueAt);

        // Client corrects a typo and reassigns -> the host's aggregate picks up the edit (#246).
        var edited = NextChange(client);
        client.UpdateTask(task.Id, "Tür sichern (Rückseite)", "FFB 2/44/1", TaskImportance.Medium, TaskUrgency.Medium);
        await edited;

        var updated = Assert.Single(hostSession.Incident.Tasks);
        Assert.Equal("Tür sichern (Rückseite)", updated.Text);
        Assert.Equal("FFB 2/44/1", updated.Assignee);

        // Client extends the timer by 5 minutes (#246 "+5" quick action).
        var extended = NextChange(client);
        var dueBefore = updated.DueAt;
        client.ExtendTaskTimer(task.Id, 5);
        await extended;

        Assert.Equal(dueBefore.AddMinutes(5), Assert.Single(hostSession.Incident.Tasks).DueAt);

        // Client types the time until the reminder (#964): the host counts it from its own clock.
        var set = NextChange(client);
        client.SetTaskTimer(task.Id, 30);
        await set;

        Assert.Equal(clock.Now.AddMinutes(30), Assert.Single(hostSession.Incident.Tasks).DueAt);
        Assert.Equal(clock.Now.AddMinutes(30), Assert.Single(client.Incident.Tasks).DueAt);

        // Client completes -> the host's own aggregate flips too, attributed to the client device.
        var roundTrip = NextChange(client);
        client.SetTaskCompleted(task.Id, true);
        await roundTrip;

        var done = Assert.Single(hostSession.Incident.Tasks);
        Assert.True(done.IsCompleted);
        Assert.Equal("Client (RUF 1)", done.CompletedBy);
    }

    // The dock's HINZUFÜGEN & AUFGABE on a joined device: the host mints nothing the client has to
    // wait for, so the dialog opened at once already carries the entry's id, and the Aufgabe saved
    // from it arrives linked on the host -- whichever of the two commands gets there first.
    [Fact]
    public async Task A_joined_clients_hinzufuegen_und_aufgabe_links_the_aufgabe_on_the_host()
    {
        var clock = new FixedClock();
        var hostSession = HostSession(clock);
        var (host, port) = await TestHost.StartAsync(hostSession, clock);
        await using var _ = host;

        await using var client = await RemoteIncidentSession.ConnectAsync(
            "127.0.0.1",
            new SessionOperator("Client", "RUF 1"),
            "1.0.0",
            new ImmediateUiDispatcher(),
            new InMemoryTrustStore(),
            TestHost.DefaultPin,
            port);
        using var workspace = Workspace(client, clock);

        workspace.Etb.NewText = "Stromleitung hängt tief";
        workspace.Etb.AddEntryAndCreateTaskCommand.Execute(null);
        var dialog = Assert.IsType<TaskDialogViewModel>(workspace.PendingTaskDialog);
        dialog.Text = "EVU informieren";
        dialog.SaveCommand.Execute(null);

        await WaitForClient(
            client,
            () => client.Incident.Tasks.Count == 1
                && client.Incident.Journal.Any(e => e.Text == "Stromleitung hängt tief"),
            "the entry and the Aufgabe to reach the client");

        var entry = hostSession.Incident.Journal.Single(e => e.Text == "Stromleitung hängt tief");
        Assert.Equal(entry.Id, Assert.Single(hostSession.Incident.Tasks).SourceEntryId);
        Assert.Equal(entry.Id, Assert.Single(client.Incident.Tasks).SourceEntryId);
        Assert.Equal("1 Aufgabe · 1 offen", workspace.Etb.Entries.Single(r => r.Id == entry.Id).TaskBadge);
    }

    [Fact]
    public async Task A_trupp_the_host_refuses_leaves_no_bereitgestellt_line_in_the_etb()
    {
        // The client's form cannot see the collision: the Funkrufname is free-typed, and the first
        // "CSA-Trupp 1" is already abgenommen, which frees its name for the form's duplicate check
        // (#968) but not its number. Only the host's guard knows "CSA-Trupp 1" is taken (#995).
        var clock = new FixedClock();
        var hostSession = HostSession(clock);
        await hostSession.AddScbaTruppAsync("CSA-Trupp", TruppMember.Crew("Anna Beispiel", "Ben Muster", null), 300, callSign: "CSA-Trupp 1");
        var first = hostSession.Incident.ScbaTrupps[0].Id;
        hostSession.StartScbaTrupp(first);
        hostSession.WithdrawScbaTrupp(first);
        hostSession.MarkScbaRemoved(first);
        var (host, port) = await TestHost.StartAsync(hostSession, clock);
        await using var _ = host;

        await using var client = await RemoteIncidentSession.ConnectAsync(
            "127.0.0.1", new SessionOperator("Client", "RUF 1"), "1.0.0", new ImmediateUiDispatcher(), new InMemoryTrustStore(), TestHost.DefaultPin, port);
        using var workspace = Workspace(client, clock);
        var form = workspace.Scba;
        form.NewDesignation = "CSA-Trupp";
        form.NewCallSign = "CSA-Trupp 1";
        form.NewTruppfuehrer = "Clara Probe";
        form.NewTruppmann = "Dana Test";

        await form.AddTruppCommand.ExecuteAsync(null);

        // Commands leave one at a time, in order: once this one is through, so is anything before it.
        client.AddJournalEntry(EtbDirection.Outgoing, "Kontrolle", "ELW", null);
        await WaitForClient(
            client, () => client.Incident.Journal.Any(e => e.Text == "Kontrolle"), "the sentinel entry to reach the client");

        Assert.Single(hostSession.Incident.ScbaTrupps);
        Assert.DoesNotContain(hostSession.Incident.Journal, e => e.Text.Contains("bereitgestellt", StringComparison.Ordinal));
        Assert.Equal("CSA-Trupp 1 ist bereits vergeben.", form.ErrorSummary);
        Assert.Equal("Clara Probe", form.NewTruppfuehrer); // kept for the correction

        form.NewCallSign = "CSA-Trupp 2";
        await form.AddTruppCommand.ExecuteAsync(null);
        await WaitForClient(
            client,
            () => client.Incident.Journal.Any(e => e.Text.StartsWith("CSA-Trupp 2 bereitgestellt", StringComparison.Ordinal)),
            "the corrected Trupp's entry to reach the client");

        Assert.Equal(2, hostSession.Incident.ScbaTrupps.Count);
        Assert.Null(form.ErrorSummary);
    }

    [Fact]
    public async Task Involved_parties_converge_between_host_and_client()
    {
        var clock = new FixedClock();
        var hostSession = HostSession(clock);
        var (host, port) = await TestHost.StartAsync(hostSession, clock);
        await using var _ = host;

        await using var client = await RemoteIncidentSession.ConnectAsync(
            "127.0.0.1",
            new SessionOperator("Client", "RUF 1"),
            "1.0.0",
            new ImmediateUiDispatcher(),
            new InMemoryTrustStore(),
            TestHost.DefaultPin,
            port);
        var journalBefore = hostSession.Incident.Journal.Count;

        // Client adds -> the host's aggregate holds it, credited to the client device.
        var added = NextChange(client);
        client.AddInvolvedParty("Erika Beispiel", null, "Hauseigentümerin");
        await added;

        var party = Assert.Single(hostSession.Incident.InvolvedParties);
        Assert.Equal("Client (RUF 1)", party.CreatedBy);

        // Client corrects -> host sees the phone number.
        var updated = NextChange(client);
        client.UpdateInvolvedParty(party.Id, "Erika Beispiel", "0171 0000001", "Hauseigentümerin");
        await updated;
        Assert.Equal("0171 0000001", Assert.Single(hostSession.Incident.InvolvedParties).Phone);
        Assert.Equal("0171 0000001", Assert.Single(client.Incident.InvolvedParties).Phone);

        // Client removes -> gone on both ends, and no ETB line was written along the way.
        var removed = NextChange(client);
        client.RemoveInvolvedParty(party.Id);
        await removed;
        Assert.Empty(hostSession.Incident.InvolvedParties);
        Assert.Empty(client.Incident.InvolvedParties);
        Assert.Equal(journalBefore, hostSession.Incident.Journal.Count);
    }

    [Fact]
    public async Task Losing_the_host_disconnects_then_returns_the_client_home()
    {
        var clock = new FixedClock();
        var hostSession = HostSession(clock);
        var (host, port) = await TestHost.StartAsync(hostSession, clock);

        // Reconnect once quickly then give up, so "host gone" resolves in the test rather than after
        // the production two-minute window — while still exercising the transient-drop banner first.
        await using var client = await RemoteIncidentSession.ConnectAsync(
            "127.0.0.1", new SessionOperator("Client"), "1.0.0", new ImmediateUiDispatcher(), new InMemoryTrustStore(), TestHost.DefaultPin, port, new GiveUpAfterOneRetry());
        var clientWs = Workspace(client, clock);

        var disconnected = new TaskCompletionSource();
        var wentHome = new TaskCompletionSource();
        client.Disconnected += () => disconnected.TrySetResult();
        clientWs.GoHomeRequested = () => wentHome.TrySetResult();

        await host.DisposeAsync(); // the host goes away

        await disconnected.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.False(clientWs.IsConnected);   // banner shown, input disabled
        Assert.False(clientWs.IsInputEnabled);

        await wentHome.Task.WaitAsync(TimeSpan.FromSeconds(10)); // reconnect gave up → back to Home
    }

    // #279 P1 finding: IncidentWorkspaceViewModel subscribed all four RemoteIncidentSession lifecycle
    // events (Changed, Disconnected, Reconnected, Ended) in its constructor with no matching -=, so a
    // joined client's workspace kept reacting (and its children kept re-rendering off Changed) even
    // after the shell navigated away from it.
    [Fact]
    public async Task Disposing_the_workspace_unsubscribes_from_every_remote_session_event()
    {
        var clock = new FixedClock();
        var hostSession = HostSession(clock);
        var (host, port) = await TestHost.StartAsync(hostSession, clock);
        await using var _ = host;

        await using var client = await RemoteIncidentSession.ConnectAsync(
            "127.0.0.1", new SessionOperator("Client", "RUF 1"), "1.0.0", new ImmediateUiDispatcher(), new InMemoryTrustStore(), TestHost.DefaultPin, port);
        var clientWs = Workspace(client, clock);

        clientWs.Dispose();

        Assert.Equal(0, RemoteEventSubscriberCount(client, nameof(RemoteIncidentSession.Changed))); // workspace + every child
        Assert.Equal(0, RemoteEventSubscriberCount(client, nameof(RemoteIncidentSession.Disconnected)));
        Assert.Equal(0, RemoteEventSubscriberCount(client, nameof(RemoteIncidentSession.Reconnected)));
        Assert.Equal(0, RemoteEventSubscriberCount(client, nameof(RemoteIncidentSession.Ended)));
        Assert.Equal(0, RemoteEventSubscriberCount(client, nameof(RemoteIncidentSession.Reconciled)));
        Assert.Equal(0, RemoteEventSubscriberCount(client, nameof(RemoteIncidentSession.ReconcileFailed)));
        Assert.Equal(0, RemoteEventSubscriberCount(client, nameof(RemoteIncidentSession.CommandRejected)));
    }

    private static int RemoteEventSubscriberCount(RemoteIncidentSession session, string eventName)
    {
        var field = typeof(RemoteIncidentSession).GetField(
            eventName, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        var handler = (Delegate?)field!.GetValue(session);
        return handler?.GetInvocationList().Length ?? 0;
    }

    // A joined client's view only updates if the host broadcast is marshalled onto the UI thread:
    // EtbViewModel mutates an Avalonia-bound ObservableCollection, which Avalonia rejects off-thread.
    // The other tests here pass because a headless xUnit run has no UI thread to reject the mutation;
    // this one pins the thread down so a regression to raising Changed on SignalR's receive loop fails.
    [Fact]
    public async Task Client_applies_a_host_broadcast_on_the_ui_thread()
    {
        var clock = new FixedClock();
        var hostSession = HostSession(clock);
        var (host, port) = await TestHost.StartAsync(hostSession, clock);
        await using var _ = host;

        using var ui = new SingleThreadUiDispatcher();
        await using var client = await RemoteIncidentSession.ConnectAsync(
            "127.0.0.1", new SessionOperator("Client", "RUF 1"), "1.0.0", ui, new InMemoryTrustStore(), TestHost.DefaultPin, port);
        var clientWs = Workspace(client, clock);

        int? mutatedOnThread = null;
        clientWs.Etb.Entries.CollectionChanged += (_, _) => mutatedOnThread = Environment.CurrentManagedThreadId;

        var change = NextChange(client);
        hostSession.AddJournalEntry(EtbDirection.Incoming, "Lage erkundet", "Leitstelle", "ELW");
        await change;

        Assert.Contains(clientWs.Etb.Entries, e => e.Text == "Lage erkundet");
        Assert.Equal(ui.ThreadId, mutatedOnThread); // marshalled onto the UI thread, not SignalR's receive loop
    }

    // The symmetric guard for the host: a client's command is applied on a Kestrel request thread, so
    // IncidentHost must hop onto the UI thread before SaveExternalChange raises Changed into the host's
    // own bound views.
    [Fact]
    public async Task Host_applies_a_client_command_on_the_ui_thread()
    {
        var clock = new FixedClock();
        using var ui = new SingleThreadUiDispatcher();
        var hostSession = HostSession(clock);
        var hostWs = Workspace(hostSession, clock);
        var (host, port) = await TestHost.StartAsync(hostSession, clock, "1.0.0", ui);
        await using var _ = host;

        await using var client = await RemoteIncidentSession.ConnectAsync(
            "127.0.0.1", new SessionOperator("Client", "RUF 1"), "1.0.0", new ImmediateUiDispatcher(), new InMemoryTrustStore(), TestHost.DefaultPin, port);

        int? mutatedOnThread = null;
        hostWs.Etb.Entries.CollectionChanged += (_, _) => mutatedOnThread = Environment.CurrentManagedThreadId;

        var change = NextChange(client);
        client.AddJournalEntry(EtbDirection.Outgoing, "Rückmeldung an ILS", "ELW", "Leitstelle");
        await change; // the command has round-tripped: host applied + broadcast, client received

        Assert.Contains(hostWs.Etb.Entries, e => e.Text == "Rückmeldung an ILS");
        Assert.Equal(ui.ThreadId, mutatedOnThread); // applied on the UI thread, not a Kestrel request thread
    }

    // One quick retry, then give up. The first (non-null) delay makes SignalR raise Reconnecting
    // (→ Disconnected banner); when that retry fails against the gone host, the next null delay
    // closes the connection (→ Ended → Home). A policy that returns null immediately would skip the
    // Reconnecting event entirely, so we deliberately retry once.
    private sealed class GiveUpAfterOneRetry : IRetryPolicy
    {
        public TimeSpan? NextRetryDelay(RetryContext retryContext) =>
            retryContext.PreviousRetryCount == 0 ? TimeSpan.FromMilliseconds(50) : null;
    }

    [Fact]
    public async Task A_joined_clients_workspace_reports_a_sync_state_where_the_host_reports_a_saved_one()
    {
        // A joined client writes nothing to disk, yet the footer used to read "gespeichert HH:mm:ss" on
        // it, because OnChanged stamps LastSavedAt on every broadcast. What it can honestly state is the
        // host's Stand, so the two devices report different things here.
        var clock = new FixedClock();
        var hostSession = HostSession(clock);
        var (host, port) = await TestHost.StartAsync(hostSession, clock);
        await using var _ = host;

        var hostWs = Workspace(hostSession, clock);

        await using var client = await RemoteIncidentSession.ConnectAsync(
            "127.0.0.1", new SessionOperator("Client", "RUF 1"), "1.0.0", new ImmediateUiDispatcher(), new InMemoryTrustStore(), TestHost.DefaultPin, port);
        var clientWs = Workspace(client, clock);

        Assert.Equal(WorkspaceSyncState.Local, hostWs.SyncState);
        Assert.True(hostWs.ShowLocalSavedStatus);
        Assert.False(hostWs.ShowSyncCurrentStatus);

        Assert.Equal(WorkspaceSyncState.Current, clientWs.SyncState);
        Assert.False(clientWs.ShowLocalSavedStatus);
        Assert.True(clientWs.ShowSyncCurrentStatus);
        Assert.False(clientWs.ShowSyncUnconfirmedStatus);
    }

    [Fact]
    public async Task An_applied_broadcast_stamps_the_time_the_client_was_last_level_with_the_host()
    {
        var clock = new FixedClock();
        var hostSession = HostSession(clock);
        var (host, port) = await TestHost.StartAsync(hostSession, clock);
        await using var _ = host;

        await using var client = await RemoteIncidentSession.ConnectAsync(
            "127.0.0.1", new SessionOperator("Client", "RUF 1"), "1.0.0", new ImmediateUiDispatcher(), new InMemoryTrustStore(), TestHost.DefaultPin, port);
        var clientWs = Workspace(client, clock);

        // Wait on the workspace's own notification, subscribed before anything is triggered. Waiting
        // on the journal instead samples too early and fails roughly one run in six under load:
        // ApplySnapshot swaps _incident inside its lock and only then raises Changed, and the
        // workspace stamps the Stand partway down that handler chain — so the entry is visible to a
        // poller a moment before LastSyncedAt is set.
        var stamped = new TaskCompletionSource();
        clientWs.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(clientWs.LastSyncedAt))
            {
                stamped.TrySetResult();
            }
        };

        clock.Now = clock.Now.AddMinutes(7);
        hostSession.AddJournalEntry(EtbDirection.Outgoing, "Vom Host");

        await stamped.Task.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal(clock.Now, clientWs.LastSyncedAt);
        Assert.Contains(client.Incident.Journal, e => e.Text == "Vom Host");
    }

    [Fact]
    public async Task Losing_the_connection_leaves_the_clients_currency_unconfirmed()
    {
        var clock = new FixedClock();
        var hostSession = HostSession(clock);
        var (host, port) = await TestHost.StartAsync(hostSession, clock);

        await using var client = await RemoteIncidentSession.ConnectAsync(
            "127.0.0.1", new SessionOperator("Client"), "1.0.0", new ImmediateUiDispatcher(), new InMemoryTrustStore(), TestHost.DefaultPin, port, new GiveUpAfterOneRetry());
        var clientWs = Workspace(client, clock);

        Assert.Equal(WorkspaceSyncState.Current, clientWs.SyncState);

        var disconnected = new TaskCompletionSource();
        client.Disconnected += () => disconnected.TrySetResult();
        clientWs.GoHomeRequested = () => { };

        await host.DisposeAsync();
        await disconnected.Task.WaitAsync(TimeSpan.FromSeconds(10));

        // Said straight away rather than one poll interval later: the footer must not keep claiming a
        // Stand it can no longer confirm.
        Assert.Equal(WorkspaceSyncState.Unconfirmed, clientWs.SyncState);
        Assert.True(clientWs.ShowSyncUnconfirmedStatus);
        Assert.False(clientWs.ShowSyncCurrentStatus);
    }

    [Fact]
    public async Task A_rejected_command_shows_on_the_clients_workspace_and_can_be_dismissed()
    {
        var clock = new FixedClock();
        var hostSession = HostSession(clock);
        var (host, port) = await TestHost.StartAsync(hostSession, clock);
        await using var _ = host;

        await using var client = await RemoteIncidentSession.ConnectAsync(
            "127.0.0.1", new SessionOperator("Client", "RUF 1"), "1.0.0", new ImmediateUiDispatcher(), new InMemoryTrustStore(), TestHost.DefaultPin, port);
        var clientWs = Workspace(client, clock);

        Assert.Null(clientWs.CommandRejected);

        var shown = new TaskCompletionSource();
        clientWs.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(clientWs.CommandRejected) && clientWs.CommandRejected is not null)
            {
                shown.TrySetResult();
            }
        };

        client.EditJournalEntry(Guid.NewGuid(), "geht nicht", null, null);
        await shown.Task.WaitAsync(TimeSpan.FromSeconds(10));

        var shownReason = clientWs.CommandRejected;
        Assert.NotNull(shownReason);
        Assert.Contains("nicht gefunden", shownReason, StringComparison.Ordinal);

        clientWs.DismissCommandRejectedCommand.Execute(null);
        Assert.Null(clientWs.CommandRejected);
    }

    // A joined client's move returns once it is queued, not once the host took it. A refusal that
    // arrives after the offer must withdraw it, or RÜCKGÄNGIG would later put back a place the host
    // never left, over whatever a peer did meanwhile.
    [Fact]
    public async Task A_refused_command_withdraws_the_undo_offer()
    {
        var clock = new FixedClock();
        var hostSession = HostSession(clock);
        hostSession.AddCommandNode(CommandNodeKind.Abschnitt, "Abschnitt Süd", null);
        var sued = hostSession.Incident.CommandNodes[^1].Id;
        hostSession.AddForceUnit("FF Emmering", 9, "Florian Emmering 40/1", scbaCount: 4, officerCount: 1);
        var unit = hostSession.Incident.Forces[^1].Id;
        var (host, port) = await TestHost.StartAsync(hostSession, clock);
        await using var _ = host;

        await using var client = await RemoteIncidentSession.ConnectAsync(
            "127.0.0.1", new SessionOperator("Client", "RUF 1"), "1.0.0", new ImmediateUiDispatcher(), new InMemoryTrustStore(), TestHost.DefaultPin, port);
        var clientWs = Workspace(client, clock);

        Assert.True(clientWs.Leadership.MoveUnit(unit, sued));
        Assert.NotNull(clientWs.UndoNotice);

        var shown = new TaskCompletionSource();
        clientWs.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(clientWs.CommandRejected) && clientWs.CommandRejected is not null)
            {
                shown.TrySetResult();
            }
        };

        client.EditJournalEntry(Guid.NewGuid(), "geht nicht", null, null);
        await shown.Task.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Null(clientWs.UndoNotice);
    }
}
