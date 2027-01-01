using LageBuch.AppLogic.Services;
using LageBuch.AppLogic.ViewModels;
using LageBuch.Domain;
using LageBuch.Domain.Atemschutz;
using LageBuch.Domain.Tasks;
using LageBuch.Domain.Time;
using LageBuch.Persistence;
using LageBuch.Persistence.MasterData;
using Microsoft.Data.Sqlite;

namespace LageBuch.AppLogic.Tests;

// #1106: a damaged Einsatzdatei opens and says where it is damaged, but is never written to.
public sealed class DamagedIncidentTests : IDisposable
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 30, 14, 32, 0, TimeSpan.FromHours(1));

    private static readonly SessionOperator Op = new("Muster");

    private readonly string _dir = Directory.CreateTempSubdirectory("lagebuch-test-").FullName;

    private string File_ => Path.Join(_dir, "einsatz.lagebuch");

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(_dir, recursive: true);
    }

    [Fact]
    public void A_healthy_file_shows_no_notice_and_can_be_edited()
    {
        IncidentRepository.Save(File_, Incident.Start(new FixedClock(T0), Op));

        using var vm = Workspace(new IncidentStore(), File_);

        Assert.Null(vm.DamageNotice);
        Assert.True(vm.CanContinueEditing);
    }

    [Fact]
    public void A_damaged_file_says_where_and_stays_read_only()
    {
        SaveDamaged();

        using var vm = Workspace(new IncidentStore(), File_);

        Assert.Equal("Nicht alles ist lesbar in: ETB, Protokoll. Der Einsatz kann nur gelesen werden.", vm.DamageNotice);
        Assert.True(vm.IsReadOnly);
        Assert.False(vm.ContinueEditingCommand.CanExecute(null));

        vm.DismissDamageNoticeCommand.Execute(null);

        Assert.Null(vm.DamageNotice);
        Assert.False(vm.ContinueEditingCommand.CanExecute(null));
    }

    [Fact]
    public void The_session_itself_refuses_to_edit_a_damaged_file_and_leaves_it_as_it_is()
    {
        SaveDamaged();
        var clock = new FixedClock(T0);
        var session = LocalIncidentSession.OpenReadOnly(new IncidentStore(), clock, File_);

        Assert.Throws<InvalidOperationException>(() => session.ContinueEditing(Op));
        Assert.Throws<InvalidOperationException>(() => LocalIncidentSession.Open(new IncidentStore(), clock, File_, Op));

        Assert.True(session.IsReadOnly);
        using var cn = Connect();
        using var cmd = cn.CreateCommand();
        cmd.CommandText = "SELECT DISTINCT timestamp FROM etb_entries;";
        Assert.Equal("not-a-date", cmd.ExecuteScalar());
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
        store.Save("/x.lagebuch", incident);

        using var vm = Workspace(store, "/x.lagebuch");

        var row = Assert.Single(vm.Scba.Trupps);
        Assert.Equal(("Zeit unlesbar", "—", "überzogen", true), (row.StartTimeDisplay, row.ElapsedDisplay, row.RemainingDisplay, row.IsAlarm));
        vm.Tasks.Filter = TaskFilterKind.All;
        Assert.Equal("ERLEDIGT · Zeit unlesbar", Assert.Single(vm.Tasks.Rows).CompletedDisplay);
    }

    private void SaveDamaged()
    {
        IncidentRepository.Save(File_, Incident.Start(new FixedClock(T0), Op));
        using var cn = Connect();
        using var cmd = cn.CreateCommand();
        cmd.CommandText = "UPDATE etb_entries SET timestamp = 'not-a-date'; UPDATE audit_events SET at = 'not-a-date';";
        cmd.ExecuteNonQuery();
    }

    private SqliteConnection Connect()
    {
        var cn = new SqliteConnection($"Data Source={File_}");
        cn.Open();
        return cn;
    }

    private static IncidentWorkspaceViewModel Workspace(IIncidentStore store, string path)
    {
        var clock = new FixedClock(T0);
        return new IncidentWorkspaceViewModel(
            LocalIncidentSession.OpenReadOnly(store, clock, path),
            clock,
            new FakeTicker(),
            MasterDataSet.Empty,
            new FakeDialogs(),
            new FakeAlarmService(),
            new NoopIncidentHostController());
    }
}
