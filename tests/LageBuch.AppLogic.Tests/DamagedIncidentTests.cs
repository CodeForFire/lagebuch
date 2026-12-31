using LageBuch.AppLogic.Services;
using LageBuch.AppLogic.ViewModels;
using LageBuch.Domain;
using LageBuch.Domain.Atemschutz;
using LageBuch.Domain.Tasks;
using LageBuch.Domain.Time;
using LageBuch.Persistence;
using LageBuch.Persistence.MasterData;

namespace LageBuch.AppLogic.Tests;

// #1106: a damaged Einsatzdatei opens, says what is unreadable, and is copied before the first edit
// overwrites it.
public sealed class DamagedIncidentTests
{
    private const string File = "/x.lagebuch";

    private static readonly DateTimeOffset T0 = new(2026, 12, 30, 14, 32, 0, TimeSpan.FromHours(1));

    private static readonly SessionOperator Op = new("Muster");

    private static readonly LoadDamage Damaged = new(["ETB: 2 Zeiten unlesbar", "Atemschutz: 1 Eintrag nicht zuzuordnen"], LosesOriginal: true);

    [Fact]
    public void A_healthy_file_shows_no_notice()
    {
        using var vm = Open(LoadDamage.None, out _);

        Assert.Null(vm.DamageNotice);
    }

    [Fact]
    public void A_damaged_file_says_what_is_unreadable_and_that_a_copy_will_be_made()
    {
        using var vm = Open(Damaged, out _);

        Assert.Equal(
            "Einsatzdatei beschädigt: ETB: 2 Zeiten unlesbar · Atemschutz: 1 Eintrag nicht zuzuordnen. Vor dem Weiterbearbeiten wird eine Kopie der Datei angelegt.",
            vm.DamageNotice);
        vm.DismissDamageNoticeCommand.Execute(null);
        Assert.Null(vm.DamageNotice);
    }

    [Fact]
    public void A_closed_damaged_file_promises_no_copy_because_nobody_can_edit_it()
    {
        using var vm = Open(Damaged, out _, closed: true);

        Assert.Equal("Einsatzdatei beschädigt: ETB: 2 Zeiten unlesbar · Atemschutz: 1 Eintrag nicht zuzuordnen.", vm.DamageNotice);
    }

    [Fact]
    public void Editing_starts_only_once_the_copy_is_there()
    {
        using var vm = Open(Damaged, out var store);
        var saves = store.SaveCount;

        ContinueEditing(vm);

        Assert.True(vm.IsReadOnly);
        Assert.False(vm.ContinueEditingCommand.CanExecute(null));
        Assert.Equal([saves], store.SaveCountAtCopy);
        Assert.Equal(saves, store.SaveCount);

        store.Copy.SetResult("/x (beschädigt).lagebuch");

        Assert.False(vm.IsReadOnly);
        Assert.True(store.SaveCount > saves);
        Assert.EndsWith("Die beschädigte Datei bleibt erhalten als „x (beschädigt).lagebuch“.", vm.DamageNotice, StringComparison.Ordinal);
    }

    [Fact]
    public void Without_a_copy_the_Einsatz_stays_read_only_and_says_why()
    {
        using var vm = Open(Damaged, out var store);
        var saves = store.SaveCount;

        ContinueEditing(vm);
        store.Copy.SetException(new IOException("Datenträger voll"));

        Assert.True(vm.IsReadOnly);
        Assert.Equal(saves, store.SaveCount);
        Assert.EndsWith("weil keine Kopie der Datei angelegt werden konnte: Datenträger voll", vm.DamageNotice, StringComparison.Ordinal);
        Assert.True(vm.ContinueEditingCommand.CanExecute(null)); // to try again once there is room
    }

    [Fact]
    public void Leaving_while_the_copy_is_written_changes_nothing()
    {
        var vm = Open(Damaged, out var store);
        var saves = store.SaveCount;

        ContinueEditing(vm);
        vm.Dispose();
        store.Copy.SetResult("/x (beschädigt).lagebuch");

        Assert.Equal(saves, store.SaveCount);
    }

    [Fact]
    public void A_file_with_nothing_left_to_lose_is_edited_without_a_copy()
    {
        using var vm = Open(Damaged with { LosesOriginal = false }, out var store);

        ContinueEditing(vm);

        Assert.False(vm.IsReadOnly);
        Assert.Empty(store.SaveCountAtCopy);
    }

    [Fact]
    public void The_session_itself_refuses_to_edit_a_damaged_file_without_a_copy()
    {
        var store = Stored(Damaged);
        var session = LocalIncidentSession.OpenReadOnly(store, new FixedClock(T0), File);

        Assert.Throws<InvalidOperationException>(() => session.ContinueEditing(Op));
        Assert.True(session.IsReadOnly);
        Assert.Throws<InvalidOperationException>(() => LocalIncidentSession.Open(store, new FixedClock(T0), File, Op));
    }

    [Fact]
    public void A_Trupp_and_an_Aufgabe_with_unreadable_times_show_no_made_up_ones()
    {
        var unreadable = new FixedClock(UnreadableTime.Value);
        var incident = Incident.Start(unreadable, Op);
        var trupp = incident.AddScbaTrupp(unreadable, "Angriffstrupp", TruppMember.Crew("A", "B"), 300);
        incident.StartScbaTrupp(unreadable, trupp.Id);
        incident.AddTask(unreadable, Op, "Tür sichern", null, TaskImportance.High, TaskUrgency.High, 0);
        incident.SetTaskCompleted(incident.Tasks[0].Id, true, unreadable, Op);
        var store = new FakeStore();
        store.Save(File, incident);

        using var vm = Workspace(store);

        var row = Assert.Single(vm.Scba.Trupps);
        Assert.Equal(("Zeit unlesbar", "—", "überzogen", true), (row.StartTimeDisplay, row.ElapsedDisplay, row.RemainingDisplay, row.IsAlarm));
        vm.Tasks.Filter = TaskFilterKind.All;
        Assert.Equal("ERLEDIGT · Zeit unlesbar", Assert.Single(vm.Tasks.Rows).CompletedDisplay);
    }

    private static FakeStore Stored(LoadDamage damage, bool closed = false)
    {
        var clock = new FixedClock(T0);
        var incident = Incident.Start(clock, Op);
        if (closed)
        {
            incident.Close(clock, Op);
        }

        var store = new FakeStore { Damage = damage };
        store.Save(File, incident);
        return store;
    }

    private static IncidentWorkspaceViewModel Open(LoadDamage damage, out FakeStore store, bool closed = false)
    {
        store = Stored(damage, closed);
        return Workspace(store);
    }

    private static IncidentWorkspaceViewModel Workspace(FakeStore store)
    {
        var clock = new FixedClock(T0);
        return new IncidentWorkspaceViewModel(
            LocalIncidentSession.OpenReadOnly(store, clock, File),
            clock,
            new FakeTicker(),
            MasterDataSet.Empty,
            new FakeDialogs(),
            new FakeAlarmService(),
            new NoopIncidentHostController());
    }

    private static void ContinueEditing(IncidentWorkspaceViewModel vm)
    {
        vm.ContinueEditingCommand.Execute(null);
        vm.PendingPrompt!.OperatorName = "Schmidt";
        vm.PendingPrompt.ConfirmCommand.Execute(null);
        vm.ConfirmPendingPrompt();
    }
}
