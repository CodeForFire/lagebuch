using System.Diagnostics.CodeAnalysis;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CommunityToolkit.Mvvm.Input;
using LageBuch.App.Shared.Views;
using LageBuch.AppLogic;
using LageBuch.AppLogic.Services;
using LageBuch.AppLogic.ViewModels;
using LageBuch.Domain;
using LageBuch.Domain.Etb;
using LageBuch.Domain.Time;
using LageBuch.Persistence;
using LageBuch.Persistence.MasterData;

// SA1649 (file name must match first type name) doesn't fit here: this is a deliberate grab-bag
// of small shared test doubles (no single type is "the" WorkspaceAcceptanceTests type), the same
// grouping convention SA1402 is already disabled repo-wide for.
#pragma warning disable SA1649

namespace LageBuch.Acceptance.Tests;

internal sealed class FakeStore : IIncidentStore
{
    private readonly Dictionary<string, Incident> _d = new();

    public int SaveCount { get; private set; }

    public void Save(string path, Incident incident)
    {
        _d[path] = incident;
        SaveCount++;
    }

    public Task FlushAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task<string> KeepDamagedCopyAsync(string path) => throw new NotSupportedException();

    public LoadDamage Damage { get; set; } = LoadDamage.None;

    public LoadedIncident Load(string path) => new(_d[path], Damage);

    public IncidentState? TryReadState(string path) => _d.TryGetValue(path, out var i) ? i.State : null;

    private readonly Dictionary<string, byte[]> _files = new();

    public Task SaveFileBytesAsync(string path, string storageFileName, byte[] bytes, CancellationToken cancellationToken = default)
    {
        _files[$"{path}/{storageFileName}"] = bytes;
        return Task.CompletedTask;
    }

    public async Task SaveFileStreamAsync(string path, string storageFileName, Stream source, CancellationToken cancellationToken = default)
    {
        using var ms = new MemoryStream();
        await source.CopyToAsync(ms, cancellationToken);
        await SaveFileBytesAsync(path, storageFileName, ms.ToArray(), cancellationToken);
    }

    public Task<byte[]?> TryReadFileBytesAsync(string path, string storageFileName, CancellationToken cancellationToken = default) =>
        Task.FromResult(_files.TryGetValue($"{path}/{storageFileName}", out var b) ? b : null);

    public Task DeleteFileBytesAsync(string path, string storageFileName, CancellationToken cancellationToken = default)
    {
        _files.Remove($"{path}/{storageFileName}");
        return Task.CompletedTask;
    }

    public event Action<Exception>? SaveFailed
    {
        add { }
        remove { }
    }

    public event Action? SaveSucceeded
    {
        add { }
        remove { }
    }
}

internal sealed class FakeDialogs : IFileDialogService
{
    /// <summary>What the Stammdaten Import picker hands back; null, as if cancelled, by default.</summary>
    public string? ImportJsonPath { get; init; }

    /// <summary>What the Stammdaten Export picker hands back; null, as if cancelled, by default.</summary>
    public string? ExportJsonPath { get; init; }

    public Task<string?> PickSaveAsync(string suggestedFileName, string? initialFolder = null) => Task.FromResult<string?>("/x.lagebuch");

    public Task<string?> PickOpenAsync() => Task.FromResult<string?>(null);

    public Task<string?> PickExportPdfAsync(string suggestedFileName) => Task.FromResult<string?>(null);

    public Task<string?> PickImportJsonAsync() => Task.FromResult(ImportJsonPath);

    public Task<string?> PickExportJsonAsync(string suggestedFileName) => Task.FromResult(ExportJsonPath);

    public Task<string?> PickAttachmentAsync() => Task.FromResult<string?>(null);

    public Task OpenFileAsync(string path) => Task.CompletedTask;

    public Task OpenUrlAsync(string url) => Task.CompletedTask;

    public Task OpenMailAsync(string address) => Task.CompletedTask;

    public Task OpenPhoneAsync(string number) => Task.CompletedTask;

    /// <summary>False, like the desktop; set to stand in for Android's share sheet.</summary>
    public bool CanShareFiles { get; init; }

    public Task ShareFileAsync(string path, string mimeType) => Task.CompletedTask;
}

// Mirrors FakeDialogs but returns a caller-supplied path from PickAttachmentAsync, so a UI-driven
// "add file" test can exercise a real AddFileCommand execution without a real OS file picker.
internal sealed class AttachmentDialogs : IFileDialogService
{
    private readonly string? _path;

    public AttachmentDialogs(string? path) => _path = path;

    public string? LastOpenedPath { get; private set; }

    public string? LastOpenedUrl { get; private set; }

    public string? LastMailAddress { get; private set; }

    public string? LastPhoneNumber { get; private set; }

    public Task<string?> PickSaveAsync(string suggestedFileName, string? initialFolder = null) => Task.FromResult<string?>("/x.lagebuch");

    public Task<string?> PickOpenAsync() => Task.FromResult<string?>(null);

    public Task<string?> PickExportPdfAsync(string suggestedFileName) => Task.FromResult<string?>(null);

    public Task<string?> PickImportJsonAsync() => Task.FromResult<string?>(null);

    public Task<string?> PickExportJsonAsync(string suggestedFileName) => Task.FromResult<string?>(null);

    public Task<string?> PickAttachmentAsync() => Task.FromResult(_path);

    public Task OpenFileAsync(string path)
    {
        LastOpenedPath = path;
        return Task.CompletedTask;
    }

    public Task OpenUrlAsync(string url)
    {
        LastOpenedUrl = url;
        return Task.CompletedTask;
    }

    public Task OpenMailAsync(string address)
    {
        LastMailAddress = address;
        return Task.CompletedTask;
    }

    public Task OpenPhoneAsync(string number)
    {
        LastPhoneNumber = number;
        return Task.CompletedTask;
    }

    public bool CanShareFiles => false;

    public Task ShareFileAsync(string path, string mimeType) => Task.CompletedTask;
}

internal sealed class FixedClock : IClock
{
    public DateTimeOffset Now { get; set; } = new(2026, 6, 22, 9, 0, 0, TimeSpan.FromHours(2));
}

internal sealed class NoopTicker : ITicker
{
    public IDisposable Subscribe(Action onTick) => new Sub();

    private sealed class Sub : IDisposable
    {
        public void Dispose()
        {
        }
    }
}

internal sealed class NoopAlarmService : IAlarmService
{
    [SuppressMessage("Performance", "CA1822", Justification = "Implements IAlarmService; interface members cannot be static.")]
    public void Start()
    {
    }

    [SuppressMessage("Performance", "CA1822", Justification = "Implements IAlarmService; interface members cannot be static.")]
    public void Stop()
    {
    }

    public void Play(AlarmSound sound)
    {
    }

    public Task<bool> PlayTestAsync(CancellationToken cancellationToken = default) => Task.FromResult(false);
}

public class WorkspaceAcceptanceTests
{
    private static ChecklistViewModel FirstChecklist(IncidentWorkspaceViewModel vm) =>
        (ChecklistViewModel)vm.NavItems.First(i => i.IsChecklist).Content;

    private static MasterDataSet Md() => MasterDataSet.Empty with
    {
        Roles = new[] { new Role("EL") },
        ChecklistTemplates = ChecklistTemplate.AufbauAbbau(new[] { new ChecklistTemplateItem("Blaulicht aus?", false) }, null),
        TruppTypes = new[] { new TruppType("Angriffstrupp") },
        Vehicles = new[] { new Vehicle("FFB Wache 1", "FFB 1/40/1", 9), new Vehicle("Aich", "Aich 42/1", 6) },
        UnitStatus = new[] { "Alarmiert", "Im Einsatz" },
        Personnel = new[] { new Person("Mustermann", "Max", "ZF", "Land 1", "01 71 / 1 23 45 67") },
    };

    private static IncidentWorkspaceViewModel BuildWorkspace(out LocalIncidentSession session)
    {
        session = TestSession.StartNew(
            new FakeStore(),
            new FixedClock(),
            new SessionOperator("Müller", "FFB 12/1"),
            "/x.lagebuch",
            new[] { ("Blaulicht aus?", false) },
            Array.Empty<(string, bool)>());
        return new IncidentWorkspaceViewModel(session, new FixedClock(), new NoopTicker(), Md(), new FakeDialogs(), new NoopAlarmService(), new NoopIncidentHostController());
    }

    // A read-only-opened workspace over a still-open (or optionally closed) incident.
    private static IncidentWorkspaceViewModel BuildReadOnlyWorkspace(bool closed = false)
    {
        var store = new FakeStore();
        var clock = new FixedClock();
        var seed = TestSession.StartNew(
            store,
            clock,
            new SessionOperator("Müller", "FFB 12/1"),
            "/x.lagebuch",
            new[] { ("Blaulicht aus?", false) },
            Array.Empty<(string, bool)>());
        if (closed)
        {
            seed.Close();
        }

        var ro = LocalIncidentSession.OpenReadOnly(store, clock, "/x.lagebuch");
        return new IncidentWorkspaceViewModel(ro, clock, new NoopTicker(), Md(), new FakeDialogs(), new NoopAlarmService(), new NoopIncidentHostController());
    }

    [AvaloniaFact]
    public void Workspace_renders_the_whole_rail()
    {
        var vm = BuildWorkspace(out _);
        var window = new Window { Content = new IncidentWorkspaceView { DataContext = vm }, Width = 1000, Height = 700 };
        window.Show();

        var tabs = window.GetVisualDescendants().OfType<TabControl>().Single(t => t.Name == "ModuleTabs");
        Assert.Equal(12, tabs.Items.Count);
    }

    [AvaloniaFact]
    public void Adding_etb_entry_via_ui_updates_the_grid()
    {
        var vm = BuildWorkspace(out var session);
        vm.Etb.HideSystemEntries = false; // asserts on the System "Einsatz begonnen" row (#223)
        var view = new EtbView { DataContext = vm.Etb };
        var window = new Window { Content = view, Width = 800, Height = 600 };
        window.Show();

        var textBox = view.GetControl<TextBox>("EtbTextBox");
        var addButton = view.GetControl<Button>("EtbAddButton");

        textBox.Focus();
        window.KeyTextInput("Lagemeldung erhalten");

        // Ensure the binding pushed the value:
        Assert.Equal("Lagemeldung erhalten", vm.Etb.NewText);

        addButton.Command!.Execute(null);

        // The grid already holds the automatic "Einsatz begonnen" entry; it is newest-first,
        // so the entry just typed appears above it.
        Assert.Equal(2, session.Incident.Journal.Count);
        Assert.Equal("Lagemeldung erhalten", vm.Etb.Entries[0].Text);
        Assert.Equal("Einsatz begonnen", vm.Etb.Entries[1].Text);
    }

    // VON and AN open pre-filled with the entry's own, so correcting one does not wipe the other.
    [AvaloniaFact]
    public void The_edit_panel_opens_with_the_entrys_von_and_an_and_saves_a_corrected_von()
    {
        using var vm = BuildWorkspace(out var session);
        session.AddJournalEntry(EtbDirection.Incoming, "Lagemeldung erhalten", from: "Florian 1/44", to: "ELW 1");
        var view = new EtbView { DataContext = vm.Etb };
        var window = new Window { Content = view, Width = 1000, Height = 700 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var row = Assert.Single(vm.Etb.Entries, e => e.Text == "Lagemeldung erhalten");
        row.BeginEditCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();

        var fromBox = view.GetControl<AutoCompleteBox>("EditFromBox");
        Assert.True(fromBox.IsEffectivelyVisible);
        Assert.Equal("Florian 1/44", fromBox.Text);
        Assert.Equal("ELW 1", view.GetControl<AutoCompleteBox>("EditToBox").Text);

        fromBox.Text = "Florian 1/46";
        Assert.IsAssignableFrom<System.Windows.Input.ICommand>(view.GetControl<Button>("SaveEditButton").Command).Execute(null);

        Assert.Equal("Florian 1/46", row.From);
        Assert.Equal("ELW 1", row.To);
        Assert.Equal("Florian 1/44", Assert.Single(row.Edits).PreviousFrom);
    }

    // #73: editing an existing manual ETB entry shows a "bearbeitet" tag on the row and the edit
    // panel below the grid. Doubles as the PR before/after screenshot capture.
    [AvaloniaFact]
    public void Editing_an_etb_entry_updates_the_row_and_shows_the_bearbeitet_tag()
    {
        var vm = BuildWorkspace(out var session);
        session.AddJournalEntry(EtbDirection.Incoming, "Lagemeldung erhalten", from: "Leitstelle");
        var view = new EtbView { DataContext = vm.Etb };
        var window = new Window { Content = view, Width = 1000, Height = 700 };
        window.Show();

        var dir = Path.Join(Path.GetTempPath(), "lagebuch-shots");
        Directory.CreateDirectory(dir);
        using (var before = window.CaptureRenderedFrame()!)
        {
            before.SavePng(Path.Join(dir, "etb-edit-before.png"));
        }

        var row = Assert.Single(vm.Etb.Entries, e => e.Text == "Lagemeldung erhalten");
        Assert.False(row.WasEdited);
        row.BeginEditCommand.Execute(null);
        Assert.True(vm.Etb.IsEditing);

        using (var editing = window.CaptureRenderedFrame()!)
        {
            editing.SavePng(Path.Join(dir, "etb-edit-panel.png"));
        }

        var editTextBox = view.GetControl<TextBox>("EditTextBox");
        editTextBox.Focus();

        // Replace the whole content: select-all then type, mirroring how a user would correct it.
        editTextBox.SelectAll();
        window.KeyTextInput("Lagemeldung korrigiert");
        Assert.Equal("Lagemeldung korrigiert", vm.Etb.EditText);

        var saveButton = view.GetControl<Button>("SaveEditButton");
        saveButton.Command!.Execute(null);

        Assert.False(vm.Etb.IsEditing);
        var edited = Assert.Single(vm.Etb.Entries, e => e.Text == "Lagemeldung korrigiert");
        Assert.True(edited.WasEdited);
        Assert.Equal("Lagemeldung erhalten", Assert.Single(edited.Edits).PreviousText);

        using (var after = window.CaptureRenderedFrame()!)
        {
            after.SavePng(Path.Join(dir, "etb-edit-after.png"));
        }

        // History viewing is decoupled from editing (security review, #73) -- capture it separately.
        edited.ShowHistoryCommand.Execute(null);
        Assert.NotNull(vm.Etb.HistoryEntry);
        using (var history = window.CaptureRenderedFrame()!)
        {
            history.SavePng(Path.Join(dir, "etb-edit-history.png"));
        }
    }

    // System-generated entries (the automatic "Einsatz begonnen" line) are never editable —
    // BeginEditCommand must refuse them regardless of what the UI shows.
    [AvaloniaFact]
    public void System_entries_have_no_working_edit_affordance()
    {
        var vm = BuildWorkspace(out _);
        vm.Etb.HideSystemEntries = false; // hidden by default (#223), but this asserts on it

        var systemRow = Assert.Single(vm.Etb.Entries, e => e.Text == "Einsatz begonnen");

        Assert.False(systemRow.IsEditable);
        Assert.False(systemRow.BeginEditCommand.CanExecute(null));
    }

    [AvaloniaFact]
    public void Files_tab_renders_an_already_attached_file()
    {
        _ = BuildWorkspace(out var session);
        session.Incident.AddFile(new FixedClock(), session.Operator!, "brand.jpg", "image/jpeg", 2048);
        var view = new FilesView { DataContext = new FilesViewModel(session, new FakeDialogs(), () => { }) };
        var window = new Window { Content = view, Width = 800, Height = 600 };
        window.Show();

        // The name is an editable TextBox now (display name), not a TextBlock.
        var names = view.GetVisualDescendants().OfType<TextBox>().Select(t => t.Text).ToList();
        Assert.Contains("brand.jpg", names);
    }

    [AvaloniaFact]
    public void Renaming_a_file_via_ui_writes_through_to_the_domain()
    {
        _ = BuildWorkspace(out var session);
        session.Incident.AddFile(new FixedClock(), session.Operator!, "brand.jpg", "image/jpeg", 2048);
        var filesVm = new FilesViewModel(session, new FakeDialogs(), () => { });
        var view = new FilesView { DataContext = filesVm };
        var window = new Window { Content = view, Width = 800, Height = 600 };
        window.Show();

        var nameBox = view.GetVisualDescendants().OfType<TextBox>().First(t => t.Text == "brand.jpg");
        nameBox.Focus();
        nameBox.SelectAll();
        window.KeyTextInput("Küchenbrand");

        // The rename commits on blur, not per keystroke (#33) — leave the field the way an
        // operator tabbing away would.
        view.GetControl<Button>("AddFileButton").Focus();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal("Küchenbrand", filesVm.Files[0].DisplayName);
        Assert.Equal("Küchenbrand", session.Incident.Files.Single().DisplayName);
        Assert.Equal("brand.jpg", session.Incident.Files.Single().FileName); // the original name is untouched
    }

    [AvaloniaFact]
    public async Task Adding_file_via_ui_updates_the_list_and_logs_to_the_etb()
    {
        _ = BuildWorkspace(out var session);
        var path = System.IO.Path.Join(System.IO.Path.GetTempPath(), $"brand-{Guid.NewGuid():N}.jpg");
        await File.WriteAllBytesAsync(path, new byte[] { 1, 2, 3 });
        try
        {
            var dialogs = new AttachmentDialogs(path);
            var filesVm = new FilesViewModel(session, dialogs, () => { });
            var view = new FilesView { DataContext = filesVm };
            var window = new Window { Content = view, Width = 800, Height = 600 };
            window.Show();

            // Awaited, not pumped: the add reads the file with real async I/O, which on Windows
            // completes on an I/O thread at its own pace, so a single RunJobs() raced it and
            // found the incident still empty on CI.
            var addButton = view.GetControl<Button>("AddFileButton");
            var add = Assert.IsAssignableFrom<IAsyncRelayCommand>(addButton.Command);
            await add.ExecuteAsync(null);

            Assert.Single(session.Incident.Files);
            Assert.Contains(session.Incident.Journal, e => e.Text.StartsWith("Datei hinzugefügt:", StringComparison.Ordinal));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [AvaloniaFact]
    public void Clicking_checklist_checkbox_persists_done_state()
    {
        var vm = BuildWorkspace(out var session);
        var view = new ChecklistView { DataContext = FirstChecklist(vm) };
        var window = new Window { Content = view, Width = 600, Height = 400 };
        window.Show();

        var checkBox = view.GetVisualDescendants().OfType<CheckBox>().First();

        // Simulate a real user click on the checkbox (drive the actual input pipeline,
        // not the command directly, so the IsChecked two-way binding participates too).
        var center = checkBox.TranslatePoint(
            new Avalonia.Point(checkBox.Bounds.Width / 2, checkBox.Bounds.Height / 2), window)!.Value;
        window.MouseDown(center, Avalonia.Input.MouseButton.Left);
        window.MouseUp(center, Avalonia.Input.MouseButton.Left);

        // The row toggles on a click outside the box; a click on the box must not toggle twice.
        Dispatcher.UIThread.RunJobs();
        Assert.True(checkBox.IsChecked);
        Assert.True(FirstChecklist(vm).Items[0].IsDone);
        Assert.True(session.Incident.Checklists[0].Items[0].IsDone);
    }

    // The box is a small target in an ELW, often on a touch screen; the whole row ticks the item.
    [AvaloniaFact]
    public void Clicking_the_checklist_item_text_ticks_it()
    {
        var vm = BuildWorkspace(out var session);
        var (window, text) = ShowChecklist(vm);

        ClickCentre(window, text, clicks: 1);

        Assert.True(FirstChecklist(vm).Items[0].IsDone);
        Assert.True(session.Incident.Checklists[0].Items[0].IsDone);

        ClickCentre(window, text, clicks: 1);

        Assert.False(FirstChecklist(vm).Items[0].IsDone);
    }

    // A fast second click arrives as DoubleTapped rather than Tapped; the row must still count it,
    // the way the CheckBox counts every click.
    [AvaloniaFact]
    public void Double_clicking_the_checklist_item_text_toggles_it_twice()
    {
        var vm = BuildWorkspace(out var session);
        var (window, text) = ShowChecklist(vm);

        ClickCentre(window, text, clicks: 2);

        Assert.False(FirstChecklist(vm).Items[0].IsDone);
        Assert.False(session.Incident.Checklists[0].Items[0].IsDone);
    }

    private static (Window Window, TextBlock Text) ShowChecklist(IncidentWorkspaceViewModel vm)
    {
        var view = new ChecklistView { DataContext = FirstChecklist(vm) };
        var window = new Window { Content = view, Width = 600, Height = 400 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var text = view.GetVisualDescendants().OfType<TextBlock>().First(t => t.Text == "Blaulicht aus?");
        return (window, text);
    }

    private static void ClickCentre(Window window, Visual target, int clicks)
    {
        var centre = target.TranslatePoint(new Point(target.Bounds.Width / 2, target.Bounds.Height / 2), window)!.Value;
        for (var click = 0; click < clicks; click++)
        {
            window.MouseDown(centre, Avalonia.Input.MouseButton.Left);
            window.MouseUp(centre, Avalonia.Input.MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
        }
    }

    // The AUFBAU/ABBAU tab headers carry a status dot: red while a mandatory item is still open,
    // green once every mandatory item in that list is checked (#72).
    [AvaloniaFact]
    public void Aufbau_tab_dot_turns_green_once_its_mandatory_item_is_checked()
    {
        var session = TestSession.StartNew(
            new FakeStore(),
            new FixedClock(),
            new SessionOperator("Müller", "FFB 12/1"),
            "/x.lagebuch",
            new[] { ("Blaulicht aus?", true) },
            Array.Empty<(string, bool)>());
        var vm = new IncidentWorkspaceViewModel(
            session,
            new FixedClock(),
            new NoopTicker(),
            Md(),
            new FakeDialogs(),
            new NoopAlarmService(),
            new NoopIncidentHostController());
        var view = new IncidentWorkspaceView { DataContext = vm };
        var window = new Window { Content = view, Width = 1000, Height = 700 };
        window.Show();

        var (completeDot, incompleteDot) = WorkspaceRenderHelper.RailStatusDots(window, "AUFBAU");
        Assert.False(completeDot.IsVisible);
        Assert.True(incompleteDot.IsVisible);

        // The neighboring ABBAU list has no items -- vacuously complete from the start.
        Assert.True(WorkspaceRenderHelper.RailStatusDots(window, "ABBAU").Complete.IsVisible);

        // Capture the PR before/after screenshots (real Skia backend rasterizes embedded fonts).
        var dir = Path.Join(Path.GetTempPath(), "lagebuch-shots");
        Directory.CreateDirectory(dir);
        using (var before = window.CaptureRenderedFrame()!)
        {
            before.SavePng(Path.Join(dir, "checkliste-aufbau-abbau-before.png"));
        }

        FirstChecklist(vm).Items[0].IsDone = true;

        Assert.True(completeDot.IsVisible);
        Assert.False(incompleteDot.IsVisible);

        using (var after = window.CaptureRenderedFrame()!)
        {
            after.SavePng(Path.Join(dir, "checkliste-aufbau-abbau-after.png"));
        }
    }

    [AvaloniaFact]
    public void Closing_incident_shows_readonly_banner_and_disables_add()
    {
        var vm = BuildWorkspace(out _);
        var window = new Window { Content = new IncidentWorkspaceView { DataContext = vm }, Width = 1000, Height = 700 };
        window.Show();

        vm.CloseIncidentCommand.Execute(null);
        vm.PendingConfirm!.ConfirmCommand.Execute(null); // confirm the close prompt

        var banner = window.GetVisualDescendants().OfType<Border>()
            .Single(b => b.Name == "ReadOnlyBanner");
        Assert.True(banner.IsVisible);
        Assert.True(vm.Etb.IsReadOnly);
        Assert.False(vm.Etb.AddEntryCommand.CanExecute(null));
    }

    [AvaloniaFact]
    public void Open_readonly_open_incident_shows_continue_editing_action()
    {
        var vm = BuildReadOnlyWorkspace();
        var window = new Window { Content = new IncidentWorkspaceView { DataContext = vm }, Width = 1000, Height = 700 };
        window.Show();

        var button = window.GetVisualDescendants().OfType<Button>()
            .Single(b => b.Name == "ContinueEditingButton");
        Assert.True(button.IsVisible);
        Assert.True(vm.Etb.IsReadOnly);
    }

    [AvaloniaFact]
    public void Continue_editing_prompts_for_operator_and_enables_editing()
    {
        var vm = BuildReadOnlyWorkspace();
        var window = new Window { Content = new IncidentWorkspaceView { DataContext = vm }, Width = 1000, Height = 700 };
        window.Show();

        // Open the prompt via the UI button.
        var button = window.GetVisualDescendants().OfType<Button>()
            .Single(b => b.Name == "ContinueEditingButton");
        button.Command!.Execute(null);
        Assert.NotNull(vm.PendingPrompt);

        // Fill and confirm the prompt; the view's code-behind auto-applies the result.
        vm.PendingPrompt!.OperatorName = "Schmidt";
        vm.PendingPrompt.ConfirmCommand.Execute(null);

        Assert.Null(vm.PendingPrompt);
        Assert.False(vm.IsReadOnly);
        Assert.False(vm.Etb.IsReadOnly);

        var banner = window.GetVisualDescendants().OfType<Border>()
            .Single(b => b.Name == "ReadOnlyBanner");
        Assert.False(banner.IsVisible);
    }

    // Issue #697: WEITER BEARBEITEN was a quiet outline button at the far right of an unlit row,
    // so a crew opening a file read-only did not see the way out. It is the primary action now:
    // signal-styled, and anchored left, straight after the NUR LESEN tile (#694), where the eye
    // lands first on an ELW monitor as on a phone.
    [AvaloniaTheory]
    [InlineData(1920, 1032)]
    [InlineData(412, 915)]
    public void Continue_editing_is_the_signal_action_right_after_the_readonly_tile(int width, int height)
    {
        var vm = BuildReadOnlyWorkspace();
        var window = new Window { Content = new IncidentWorkspaceView { DataContext = vm }, Width = width, Height = height };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var banner = window.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "ReadOnlyBanner");
        var button = banner.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "ContinueEditingButton");
        var reason = banner.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "ReadOnlyReasonText");

        Assert.Contains("signal", button.Classes);
        var buttonAt = button.TranslatePoint(default, banner) ?? throw new InvalidOperationException("button is not in the banner");
        var reasonAt = reason.TranslatePoint(default, banner) ?? throw new InvalidOperationException("reason is not in the banner");
        Assert.True(buttonAt.X < reasonAt.X, $"WEITER BEARBEITEN at x={buttonAt.X} sits behind the reason at x={reasonAt.X}");
        Assert.True(buttonAt.X + button.Bounds.Width < width / 2.0, $"WEITER BEARBEITEN ends at x={buttonAt.X + button.Bounds.Width}, past the middle of a {width}px window");
    }

    // #699: muting the alarm cues in ÜBER must not go unnoticed in an Einsatz, so the footer
    // says so, in every module and on a phone, and goes again when the alarms come back.
    [AvaloniaTheory]
    [InlineData(1280, 800)]
    [InlineData(412, 915)]
    public void Footer_says_when_the_alarm_cues_are_muted(int width, int height)
    {
        var mute = new AlarmMute();
        var session = TestSession.StartNew(
            new FakeStore(),
            new FixedClock(),
            new SessionOperator("Müller", "FFB 12/1"),
            "/x.lagebuch",
            new[] { ("Blaulicht aus?", false) },
            Array.Empty<(string, bool)>());
        var vm = new IncidentWorkspaceViewModel(
            session,
            new FixedClock(),
            new NoopTicker(),
            Md(),
            new FakeDialogs(),
            new NoopAlarmService(),
            new NoopIncidentHostController(),
            alarmMute: mute);
        var window = new Window { Content = new IncidentWorkspaceView { DataContext = vm }, Width = width, Height = height };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var status = window.GetVisualDescendants().OfType<StackPanel>().Single(p => p.Name == "AlarmsMutedStatus");
        Assert.False(status.IsEffectivelyVisible);

        mute.Set(true);
        Dispatcher.UIThread.RunJobs();
        Assert.True(status.IsEffectivelyVisible);
        Assert.True(status.Bounds.Width > 0, "the muted note takes no space -- nothing is drawn");

        mute.Set(false);
        Dispatcher.UIThread.RunJobs();
        Assert.False(status.IsEffectivelyVisible);
    }

    [AvaloniaFact]
    public void Closed_incident_has_no_continue_editing_action()
    {
        var vm = BuildReadOnlyWorkspace(closed: true);
        var window = new Window { Content = new IncidentWorkspaceView { DataContext = vm }, Width = 1000, Height = 700 };
        window.Show();

        var button = window.GetVisualDescendants().OfType<Button>()
            .Single(b => b.Name == "ContinueEditingButton");
        Assert.False(button.IsVisible);
        Assert.False(vm.CanContinueEditing);
    }

    [AvaloniaFact]
    public void Editable_workspace_shows_reminder_bar()
    {
        var vm = BuildWorkspace(out _);
        var window = new Window { Content = new IncidentWorkspaceView { DataContext = vm }, Width = 1000, Height = 700 };
        window.Show();

        var reminderBar = window.GetVisualDescendants().OfType<Border>()
            .Single(b => b.Name == "ReminderBar");
        Assert.True(reminderBar.IsVisible);
        Assert.True(vm.HasReminder);

        // The reminder is autonomous — it is already running (no manual start button).
        Assert.True(vm.Reminder!.IsRunning);
        var countdown = window.GetVisualDescendants().OfType<TextBlock>()
            .Single(t => t.Name == "ReminderCountdownText");
        Assert.True(countdown.IsVisible);
    }

    // Issue #197: the ⏱ / 🔒 banner glyphs used to be Unicode text on a TextBlock, which defaults
    // to Barlow -- a font that carries neither codepoint, so the affordance only ever appeared
    // where the OS happened to supply a fallback face. Now PathIcons like the ETB grid's row
    // actions, so the icons come from bundled vector data.
    [AvaloniaFact]
    public void Reminder_bar_and_readonly_banner_render_laid_out_icons()
    {
        var vm = BuildWorkspace(out _);
        var window = new Window { Content = new IncidentWorkspaceView { DataContext = vm }, Width = 1000, Height = 700 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var reminderBar = window.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "ReminderBar");
        var reminderIcon = Assert.Single(reminderBar.GetVisualDescendants().OfType<PathIcon>());
        Assert.True(reminderIcon.Bounds.Width > 0, "the reminder bar icon has zero width -- nothing is drawn");

        var readOnlyVm = BuildReadOnlyWorkspace();
        var readOnlyWindow = new Window { Content = new IncidentWorkspaceView { DataContext = readOnlyVm }, Width = 1000, Height = 700 };
        readOnlyWindow.Show();
        Dispatcher.UIThread.RunJobs();

        var readOnlyBanner = readOnlyWindow.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "ReadOnlyBanner");
        var lockIcon = Assert.Single(readOnlyBanner.GetVisualDescendants().OfType<PathIcon>());
        Assert.True(lockIcon.Bounds.Width > 0, "the read-only banner's lock icon has zero width -- nothing is drawn");
    }

    [AvaloniaFact]
    public void Readonly_workspace_does_not_show_reminder_bar()
    {
        var vm = BuildReadOnlyWorkspace();
        var window = new Window { Content = new IncidentWorkspaceView { DataContext = vm }, Width = 1000, Height = 700 };
        window.Show();

        var reminderBar = window.GetVisualDescendants().OfType<Border>()
            .FirstOrDefault(b => b.Name == "ReminderBar");
        Assert.NotNull(reminderBar);
        Assert.False(reminderBar.IsVisible);
        Assert.False(vm.HasReminder);
    }

    // A Trupp under air shows its next Druckabfrage as a quiet readout on the header strip; the
    // full row (ScbaControlBar) is kept for when the check is actually due.
    [AvaloniaFact]
    public void Scba_control_reminder_appears_in_global_header_when_a_trupp_is_under_air()
    {
        var vm = BuildWorkspace(out _);
        var window = new Window { Content = new IncidentWorkspaceView { DataContext = vm }, Width = 1000, Height = 700 };
        window.Show();

        var bar = window.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "ScbaControlReadout");
        var dueRow = window.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "ScbaControlBar");
        Assert.False(bar.IsVisible); // nothing under air yet

        vm.Scba.NewDesignation = "Angriffstrupp";
        vm.Scba.NewTruppfuehrer = "Müller";
        vm.Scba.NewTruppmann = "Schmidt";
        vm.Scba.AddTruppCommand.Execute(null);
        var row = vm.Scba.Trupps[^1];
        row.StartCommand.Execute(null);

        Assert.True(vm.Scba.HasControlReminder);
        Assert.True(bar.IsVisible);
        Assert.False(dueRow.IsVisible); // not due yet
    }

    // A real Einsatz showed nobody used the RICHTUNG picker, so it went from the dock, the grid
    // and the phone's cards alike. A ViewModel test cannot see a leftover column or field.
    [AvaloniaFact]
    public void Etb_asks_for_no_direction()
    {
        var vm = BuildWorkspace(out _);
        var view = new EtbView { DataContext = vm.Etb };
        var window = new Window { Content = view, Width = 1280, Height = 800 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        Assert.Null(view.FindControl<ComboBox>("DirectionBox"));
        Assert.DoesNotContain(
            view.GetControl<DataGrid>("EtbGrid").Columns,
            c => string.Equals(c.Header as string, "RICHTUNG", StringComparison.Ordinal));
        Assert.DoesNotContain(
            view.GetVisualDescendants().OfType<HeaderedContentControl>(),
            f => string.Equals(f.Header as string, "RICHTUNG", StringComparison.Ordinal));
    }

    // Typing into the ETB search narrows the rendered grid, and a search that finds nothing says
    // so instead of leaving an empty list. Doubles as the PR before/after screenshot capture.
    [AvaloniaFact]
    public void Typing_into_the_etb_search_narrows_the_grid_and_names_an_empty_result()
    {
        var vm = BuildWorkspace(out var session);
        session.AddJournalEntry(EtbDirection.Incoming, "Atemschutz Trupp Nord vor", from: "Abschnitt Nord");
        session.AddJournalEntry(EtbDirection.Incoming, "Wasserversorgung steht", from: "Wassertrupp");
        session.AddJournalEntry(EtbDirection.Incoming, "Atemschutz Trupp Nord zurück", from: "Abschnitt Nord");
        var view = new EtbView { DataContext = vm.Etb };
        var window = new Window { Content = view, Width = 1280, Height = 700 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var dir = Path.Join(Path.GetTempPath(), "lagebuch-shots");
        Directory.CreateDirectory(dir);
        SaveFrame(window, Path.Join(dir, "etb-search-before.png"));

        var search = view.GetControl<TextBox>("EtbSearchBox");
        var grid = view.GetControl<DataGrid>("EtbGrid");
        var noMatches = view.GetControl<TextBlock>("EtbNoMatchesText");
        Assert.False(noMatches.IsVisible);

        search.Focus();
        window.Type("trupp nord");

        Assert.Equal("trupp nord", vm.Etb.FilterText);
        Assert.Equal(2, Rows(grid).Count());
        Assert.True(view.GetControl<TextBlock>("EtbMatchCountText").IsEffectivelyVisible);
        Assert.Equal("Suche zurücksetzen", Avalonia.Automation.AutomationProperties.GetName(view.GetControl<Button>("ClearEtbSearchButton")));
        SaveFrame(window, Path.Join(dir, "etb-search-after.png"));

        window.Type(" drehleiter");

        Assert.Empty(Rows(grid));
        Assert.True(noMatches.IsVisible);
        SaveFrame(window, Path.Join(dir, "etb-search-none.png"));

        window.Press(Avalonia.Input.PhysicalKey.Escape);

        Assert.Equal(string.Empty, vm.Etb.FilterText);
        Assert.Equal(3, Rows(grid).Count());

        static void SaveFrame(Window window, string path)
        {
            var frame = window.CaptureRenderedFrame();
            Assert.NotNull(frame);
            using (frame)
            {
                frame.SavePng(path);
            }
        }

        static IEnumerable<EtbEntryRow> Rows(DataGrid grid) =>
            Assert.IsAssignableFrom<IEnumerable<EtbEntryRow>>(grid.ItemsSource);
    }

    // The Funktionen tab had no UI-level coverage at all before issue #17 widened it.
    [AvaloniaFact]
    public void Assigning_a_function_via_the_ui_fills_the_grid_and_stamps_von()
    {
        var vm = BuildWorkspace(out var session);
        var view = new RolesView { DataContext = vm.Roles };
        var window = new Window { Content = view, Width = 1200, Height = 600 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        // Typing a roster name must pull the number across without any extra keystrokes.
        view.GetControl<AutoCompleteBox>("PersonNameBox").Text = "Mustermann, Max";
        Assert.Equal("01 71 / 1 23 45 67", vm.Roles.NewPhone);

        vm.Roles.NewRole = "EL";
        view.GetControl<AutoCompleteBox>("SectionBox").Text = "Abschnitt Nord";
        Dispatcher.UIThread.RunJobs();
        vm.Roles.AddRoleCommand.Execute(null);

        var assignment = Assert.Single(session.Incident.Roles);
        Assert.Equal("Abschnitt Nord", assignment.Section);
        Assert.Equal("01 71 / 1 23 45 67", assignment.Phone);
        Assert.NotNull(assignment.From);

        var row = Assert.Single(vm.Roles.Roles);
        Assert.True(row.IsRunning);

        // Handynummer is a live cell bound two-way to the row, mirroring ForcesView's Bemerkung
        // column: setting it is exactly the edit the grid's TextBox performs on a keystroke.
        row.Phone = "01 71 / 9 99 99 99";
        Assert.Equal("01 71 / 9 99 99 99", Assert.Single(session.Incident.Roles).Phone);
    }

    // The Funktionen tab had no transfer/filter coverage at all before issue #75 replaced the
    // standalone "beenden" button with a handover flow and a nur-aktuell filter.
    [AvaloniaFact]
    public void Transferring_a_role_via_the_ui_ends_the_old_row_and_hides_it_behind_the_filter()
    {
        var vm = BuildWorkspace(out var session);

        // No explicit `from`: the session's own FixedClock is what TransferRole stamps the handover
        // with, and this test doesn't have a handle on it -- an unstamped Von avoids a spurious
        // "Bis vor Von" the wall clock would otherwise trigger.
        session.AssignRole("EL", "Müller", callSign: "FFB 12/1", section: "Abschnitt Nord");
        var view = new RolesView { DataContext = vm.Roles };
        var window = new Window { Content = view, Width = 1200, Height = 600 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var dir = Path.Join(Path.GetTempPath(), "lagebuch-shots");
        Directory.CreateDirectory(dir);
        using (var before = window.CaptureRenderedFrame()!)
        {
            before.SavePng(Path.Join(dir, "roles-transfer-before.png"));
        }

        var row = Assert.Single(vm.Roles.Roles);
        Assert.True(row.BeginTransferCommand.CanExecute(null));
        row.BeginTransferCommand.Execute(null);
        Assert.True(vm.Roles.IsTransferring);

        using (var panel = window.CaptureRenderedFrame()!)
        {
            panel.SavePng(Path.Join(dir, "roles-transfer-panel.png"));
        }

        view.GetControl<AutoCompleteBox>("TransferPersonNameBox").Text = "Schmidt";
        Assert.Equal("Schmidt", vm.Roles.TransferPersonName);

        var confirmButton = view.GetControl<Button>("ConfirmTransferButton");
        confirmButton.Command!.Execute(null);

        Assert.False(vm.Roles.IsTransferring);
        Assert.Equal(2, session.Incident.Roles.Count);

        // "Nur aktuell" is the default filter: the handed-over assignment drops out of the grid.
        var current = Assert.Single(vm.Roles.Roles);
        Assert.Equal("Schmidt", current.PersonName);
        Assert.True(current.IsRunning);

        vm.Roles.ShowAllRoles = true;
        Assert.Equal(2, vm.Roles.Roles.Count);
        Assert.Contains(vm.Roles.Roles, r => r.PersonName == "Müller" && !r.IsRunning);

        using (var after = window.CaptureRenderedFrame()!)
        {
            after.SavePng(Path.Join(dir, "roles-transfer-after.png"));
        }
    }

    // Issue #197: the → in the transfer panel's summary line used to be baked into a MultiBinding
    // StringFormat on a single TextBlock, which can't host a PathIcon -- and the text itself is
    // rendered in Barlow, which doesn't carry the codepoint anyway. Now a separate PathIcon beside
    // the (reworded) text, so the icon is drawn from bundled vector data.
    [AvaloniaFact]
    public void Transfer_panel_summary_renders_a_laid_out_arrow_icon_not_the_glyph()
    {
        var vm = BuildWorkspace(out var session);
        session.AssignRole("EL", "Müller", callSign: "FFB 12/1", section: "Abschnitt Nord");
        var view = new RolesView { DataContext = vm.Roles };
        var window = new Window { Content = view, Width = 1200, Height = 600 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var row = Assert.Single(vm.Roles.Roles);
        row.BeginTransferCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();

        var summary = view.GetControl<TextBlock>("TransferSummaryText");
        Assert.DoesNotContain("→", summary.Text, StringComparison.Ordinal);

        // Named rather than the panel's only PathIcon (#259 added a chevron overlay on the
        // transfer panel's own suggestion fields, so the arrow is no longer unique there).
        var icon = view.GetControl<PathIcon>("TransferArrowIcon");
        Assert.True(icon.Bounds.Width > 0, "the transfer summary's arrow icon has zero width -- nothing is drawn");
    }

    // Issue #413, straight from the field: "Farbe der Überschrift beim Übertragen der Funktion zu
    // dunkel." The summary line carried an inline Foreground="{StaticResource TextMutedBrush}"
    // that overrode the TextSecondary its own Classes="mono" already supplies. TextMuted is
    // the ink of example texts and side notes, and this is the one line that says which Funktion is being
    // handed to whom. The arrow beside it wore the same token and is pinned here with it.
    [AvaloniaFact]
    public void Transfer_panel_summary_and_arrow_are_not_painted_with_the_muted_token()
    {
        var vm = BuildWorkspace(out var session);
        session.AssignRole("EL", "Müller", callSign: "FFB 12/1", section: "Abschnitt Nord");
        var view = new RolesView { DataContext = vm.Roles };
        var window = new Window { Content = view, Width = 1200, Height = 600 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var row = Assert.Single(vm.Roles.Roles);
        row.BeginTransferCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();

        var expected = (Color)Application.Current!.FindResource(Application.Current!.ActualThemeVariant, "TextSecondaryColor")!;
        var summary = Assert.IsAssignableFrom<ISolidColorBrush>(
            view.GetControl<TextBlock>("TransferSummaryText").Foreground).Color;
        var arrow = Assert.IsAssignableFrom<ISolidColorBrush>(
            view.GetControl<PathIcon>("TransferArrowIcon").Foreground).Color;

        Assert.Equal(expected, summary);
        Assert.Equal(expected, arrow);

        // Pinned apart from the token's exact hex, so this keeps saying the right thing if
        // TextSecondary is ever retuned: what must not come back is see-through text here.
        Assert.Equal(255, summary.A);
        Assert.Equal(255, arrow.A);
    }

    // Issue #438, the half #413 deferred: the Verlauf rows carried an inline
    // Foreground="{StaticResource TextMutedBrush}" that overrode the TextSecondary their own
    // Classes="mono" already supplies. TextMuted is the ink of example texts and side
    // notes. These rows
    // are the audit trail the panel exists for ("a rewrite must stay auditable after the fact"):
    // the superseded wording, who rewrote it, and when.
    [AvaloniaFact]
    public void Etb_history_rows_are_not_painted_with_the_muted_token()
    {
        var vm = BuildWorkspace(out var session);
        session.AddJournalEntry(EtbDirection.Incoming, "Lagemeldung erhalten", from: "Leitstelle");
        var view = new EtbView { DataContext = vm.Etb };
        var window = new Window { Content = view, Width = 1000, Height = 700 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var row = Assert.Single(vm.Etb.Entries, e => e.Text == "Lagemeldung erhalten");
        row.BeginEditCommand.Execute(null);
        vm.Etb.EditText = "Lagemeldung korrigiert";
        vm.Etb.SaveEditCommand.Execute(null);

        var edited = Assert.Single(vm.Etb.Entries, e => e.Text == "Lagemeldung korrigiert");
        edited.ShowHistoryCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();

        // The row's TextBlock lives inside HistoryList's DataTemplate, so it has no x:Name of its
        // own to reach for -- the named ItemsControl around it is the anchor.
        var history = view.GetControl<ItemsControl>("HistoryList");
        var line = Assert.Single(history.GetVisualDescendants().OfType<TextBlock>());
        Assert.Contains("Lagemeldung erhalten", line.Text, StringComparison.Ordinal);

        var expected = (Color)Application.Current!.FindResource(Application.Current!.ActualThemeVariant, "TextSecondaryColor")!;
        var actual = Assert.IsAssignableFrom<ISolidColorBrush>(line.Foreground).Color;

        Assert.Equal(expected, actual);

        // Pinned apart from the token's exact hex, so this keeps saying the right thing if
        // TextSecondary is ever retuned: what must not come back is see-through audit text.
        Assert.Equal(255, actual.A);
    }

    // The Lagemeldung tab had the defect #438 fixed in the Verlauf: its hint texts were painted
    // with TextMuted, the ink of side notes. They tell the
    // Lagebuchführer what NEUE LAGEMELDUNG does and that no report exists yet.
    [AvaloniaFact]
    public void Lagemeldung_hint_texts_are_not_painted_with_the_muted_token()
    {
        var vm = BuildWorkspace(out _);
        var view = new SituationReportsView { DataContext = vm.EtbTabs.SituationReports };
        var window = new Window { Content = view, Width = 1400, Height = 800 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        AssertPaintedWithTextSecondary(view.GetControl<TextBlock>("NoSelectionText"));
        AssertPaintedWithTextSecondary(view.GetControl<TextBlock>("EmptyText"));
    }

    // The Buchstabier-Tafel's words are what gets read out over the radio, not decoration; at
    // TextMuted they were the hardest thing on the tab to read.
    [AvaloniaFact]
    public void Spelling_table_words_are_not_painted_with_the_muted_token()
    {
        var view = new SpellingHelperView { DataContext = new SpellingHelperViewModel() };
        var window = new Window { Content = view, Width = 400, Height = 800 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var table = view.GetControl<ItemsControl>("AlphabetTable");
        var word = table.GetVisualDescendants().OfType<TextBlock>()
            .First(t => string.Equals(t.Text, "Berta", StringComparison.Ordinal));

        AssertPaintedWithTextSecondary(word);
    }

    private static void AssertPaintedWithTextSecondary(TextBlock text)
    {
        var expected = (Color)Application.Current!.FindResource(Application.Current!.ActualThemeVariant, "TextSecondaryColor")!;
        var actual = Assert.IsAssignableFrom<ISolidColorBrush>(text.Foreground).Color;

        Assert.Equal(expected, actual);
        Assert.Equal(255, actual.A);
    }
}
