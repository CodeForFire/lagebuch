using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using LageBuch.App.Shared.Views;
using LageBuch.AppLogic.Services;
using LageBuch.AppLogic.ViewModels;
using LageBuch.Domain.Leadership;
using LageBuch.Persistence.MasterData;

namespace LageBuch.Acceptance.Tests;

public class MasterDataEditorRenderTests
{
    private sealed class SampleProvider : IMasterDataProvider
    {
        public MasterDataSet Get() => MasterDataSet.Empty with
        {
            // Two of the four carry a non-default mode (#470), so the render proves the mode
            // reaches the picker rather than only that a ComboBox exists.
            Roles = new[]
            {
                new Role("EL", RoleUniqueness.UniquePerIncident, RoleSlot.Leiter),
                new Role("EAL", RoleUniqueness.UniquePerSection, RoleSlot.Leiter),
                new Role("Melder", RoleUniqueness.Multiple, RoleSlot.Melder),
                new Role("ZF"),
                new Role("GF"),
            },
            DispatchPlaceNames = new[] { new DispatchPlaceName("Musterstadt", "MST") },
            VehicleTypeCodes = new[] { new VehicleTypeCode("10", "KdoW"), new VehicleTypeCode("11", "ELW 1"), new VehicleTypeCode("12", "MZF") },
            TalkGroups = new[]
            {
                new TalkGroup("FW_MUSTER", "1000", TalkGroupKind.Tmo, "Einsatzstelle", IsFavorite: true),
                new TalkGroup("RD_MUSTER", "1001", TalkGroupKind.Tmo),
                new TalkGroup("301_F", null, TalkGroupKind.Dmo, "Atemschutzüberwachung"),
                new TalkGroup("302_F", null, TalkGroupKind.Dmo),
            },
            UnitStatus = new[] { "Alarmiert", "Auf Anfahrt", "Im Einsatz" },
            Keywords = new[] { "B3 Person", "THL 1" },
            Devices = new[] { new Device("Mobilteil 1", 1), new Device("Weste EL", 2), new Device("Sonstiges (siehe Bemerkung)", 0) },
            Districts = new[] { "Aich", "Puch" },
            Streets = new[]
            {
                new Street("Hauptstraße", "Puch", "82256", "Fürstenfeldbruck"),
                new Street("Lindacher Straße", "Lindach", "82256", "Fürstenfeldbruck"),
                new Street("Pucher Straße", string.Empty, "82256", "Fürstenfeldbruck"),
            },
            TruppTypes = new[]
            {
                new TruppType("Angriffstrupp"),
                new TruppType("Wassertrupp"),
                new TruppType("CSA-Trupp", 3, 20, NamedByNumber: true),

                // Three people like the CSA-Trupp but the full 30 minutes (#418) -- the pair no
                // rule keyed off a designation could ever have expressed.
                new TruppType("Strahlenschutztrupp", 3, 30),
            },

            // Wachen and Funkrufnamen derive from these rows (plus the roster's "Land 1").
            Vehicles = new[]
            {
                new Vehicle("FFB Wache 1", "FFB 1/10/1", 9),
                new Vehicle("Aich", "Aich 42/1", 6),
                new Vehicle("Puch", "Puch 40/1", 9),
            },
            ChecklistTemplates = ChecklistTemplate.AufbauAbbau(
                new[]
                {
                    new ChecklistTemplateItem("Aufstellort ELW frei?", true),
                    new ChecklistTemplateItem("Kennleuchte ein, Blaulicht aus?", false),
                },
                new[] { new ChecklistTemplateItem("Fahrzeug abgerüstet?", true) }),
            Links = new[]
            {
                new Link("Wetterdienst", "https://dwd.de"),
                new Link("Kartendienst", "https://example.org/karte", "Karten"),
            },
            TextSnippets = new[]
            {
                new TextSnippet("stl", "Stromleitung beschädigt, Bereich abgesperrt, EVU alarmiert", "Sonderfall", ForTasks: false),
                new TextSnippet("lgb", "Lage bestätigt: [X]", "Erkundung", ForTasks: false),
                new TextSnippet("lga", "Abweichende Lage zur Meldung: [X]", "Erkundung", ForTasks: false),
                new TextSnippet("evu", "Energieversorger informieren", "Versorger", ForEtb: false),
                new TextSnippet("kon", "[X] kontrollieren", "Erkundung", ForEtb: false),
                new TextSnippet("pol", "Polizei verständigen", "Nachforderung"),
            },
            Premises = AnonymizedExampleData.Premises,
            Personnel = new[]
            {
                new Person("Mustermann", "Max", "ZF", "Land 1", "01 71 / 1 23 45 67"),
                new Person("Musterfrau", "Erika", "GF", null, "01 71 / 7 65 43 21"),
            },
        };

        public void Save(MasterDataSet set)
        {
        }
    }

    private sealed class NoFiles : IMasterDataFileService
    {
        public MasterDataImportResult Read(string path) => new(MasterDataSet.Empty, Array.Empty<string>());

        public void Write(string path, MasterDataSet set)
        {
        }
    }

    [AvaloniaFact]
    public void The_editor_renders_with_every_category()
    {
        var vm = new MasterDataEditorViewModel(new SampleProvider(), new FakeDialogs(), new NoFiles());
        var view = new MasterDataEditorView { DataContext = vm };
        var window = new Window { Content = view, Width = 1080, Height = 680 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        // Two rails: the app's own categories, then the brigade's own Checklisten under their
        // own heading. Einstellungen + Navigation + 16 data categories, and this fixture's 2.
        Assert.Equal(18, view.GetControl<ListBox>("CategoryList").ItemCount);
        Assert.Equal(2, view.GetControl<ListBox>("ChecklistList").ItemCount);
        Assert.False(view.GetControl<TextBlock>("NoChecklistsText").IsVisible);
        Assert.True(view.GetControl<Button>("SaveButton").IsVisible);

        // Capture the PR screenshot (real Skia backend rasterizes the embedded fonts).
        var dir = Path.Join(Path.GetTempPath(), "lagebuch-shots");
        Directory.CreateDirectory(dir);
        var path = Path.Join(dir, "master-data-editor.png");
        using var frame = window.CaptureRenderedFrame()!;
        frame.SavePng(path);
        Assert.True(new FileInfo(path).Length > 0);
    }

    // The desktop half of PhoneLayoutTests' Stammdaten checks: on an ELW screen the rail keeps
    // its 220px beside the detail, there is no way "back", and a Personal row is the wide grid
    // under its column header.
    [AvaloniaFact]
    public void A_wide_editor_keeps_the_rail_and_the_wide_personnel_rows()
    {
        var vm = new MasterDataEditorViewModel(new SampleProvider(), new FakeDialogs(), new NoFiles());
        vm.SelectedSection = vm.Sections.Single(s => s.Title == "Personal");
        var view = new MasterDataEditorView { DataContext = vm };
        var window = new Window { Content = view, Width = 1080, Height = 680 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        Assert.False(vm.IsNarrow);
        Assert.Equal(220, view.GetControl<Border>("CategoryRail").Bounds.Width, precision: 0);
        Assert.False(view.GetControl<Button>("BackToCategoriesButton").IsEffectivelyVisible);

        var grids = view.GetVisualDescendants().OfType<Grid>().ToList();
        Assert.All(grids.Where(g => g.Classes.Contains("person-wide")), g => Assert.True(g.IsEffectivelyVisible));
        Assert.All(grids.Where(g => g.Classes.Contains("person-narrow")), g => Assert.False(g.IsEffectivelyVisible));
        Assert.True(grids.Single(g => g.Name == "PersonnelHeader").IsEffectivelyVisible);
    }

    // The Fahrzeuge half of the same promise: on an ELW screen a vehicle is one row under the
    // column header, Fahrzeugtelefon and E-Mail included, and the stacked phone card stays out of
    // sight.
    [AvaloniaFact]
    public void A_wide_editor_keeps_the_wide_vehicle_rows_with_the_phone_and_email_columns()
    {
        var vm = new MasterDataEditorViewModel(new SampleProvider(), new FakeDialogs(), new NoFiles());
        vm.SelectedSection = vm.Sections.Single(s => s.Title == "Fahrzeuge");
        var view = new MasterDataEditorView { DataContext = vm };
        var window = new Window { Content = view, Width = 1080, Height = 680 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var descendants = view.GetVisualDescendants().ToList();
        var wide = descendants.OfType<Grid>().Where(g => g.Classes.Contains("vehicle-wide")).ToList();
        Assert.NotEmpty(wide);
        Assert.All(wide, g => Assert.True(g.IsEffectivelyVisible));
        Assert.All(descendants.OfType<Border>().Where(b => b.Classes.Contains("vehicle-narrow")), b => Assert.False(b.IsEffectivelyVisible));
        Assert.True(descendants.OfType<Grid>().Single(g => g.Name == "VehiclesHeader").IsEffectivelyVisible);
        Assert.Contains(
            wide[0].GetVisualDescendants().OfType<TextBox>(),
            t => t.IsEffectivelyVisible && AutomationProperties.GetName(t) == "Telefon");
        Assert.Contains(
            wide[0].GetVisualDescendants().OfType<TextBox>(),
            t => t.IsEffectivelyVisible && AutomationProperties.GetName(t) == "E-Mail");
        Assert.Contains(
            wide[0].GetVisualDescendants().OfType<AutoCompleteBox>(),
            t => t.IsEffectivelyVisible && AutomationProperties.GetName(t) == "Fahrzeugtyp");

        // The PR screenshot.
        var dir = Path.Join(Path.GetTempPath(), "lagebuch-shots");
        Directory.CreateDirectory(dir);
        using var frame = window.CaptureRenderedFrame()!;
        frame.SavePng(Path.Join(dir, "master-data-editor-fahrzeuge.png"));
    }

    // The ETB's checkbox being disabled is a promise the UI makes, not just a view-model flag:
    // it is the legally relevant record and every Systemmeldung lands there. The resolver ignores
    // a hidden ETB anyway, but this is where an operator is told why they cannot switch it off.
    [AvaloniaFact]
    public void Navigation_section_lists_every_entry_and_locks_the_etb_checkbox()
    {
        var vm = new MasterDataEditorViewModel(new SampleProvider(), new FakeDialogs(), new NoFiles());
        vm.SelectedSection = vm.Sections.Single(s => s.Title == "Navigation");
        var view = new MasterDataEditorView { DataContext = vm };
        var window = new Window { Content = view, Width = 1080, Height = 680 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var labels = view.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();
        Assert.Contains("ETB", labels);
        Assert.Contains("Atemschutz", labels);
        Assert.Contains("Aufbau", labels);
        Assert.Contains("Abbau", labels);

        // One checkbox per row; exactly one of them -- the ETB's -- is disabled.
        var checkBoxes = view.GetVisualDescendants().OfType<CheckBox>().ToList();
        Assert.Equal(NavModules.All.Count + 2, checkBoxes.Count);
        var locked = Assert.Single(checkBoxes, c => !c.IsEnabled);
        Assert.True(locked.IsChecked);
    }

    // A Checkliste's editor gives each row a mandatory checkbox alongside the text (#72) --
    // distinct from the single-string-per-row EditableListSection the other categories use.
    [AvaloniaFact]
    public void Checkliste_aufbau_section_renders_text_and_mandatory_checkbox_per_row()
    {
        var vm = new MasterDataEditorViewModel(new SampleProvider(), new FakeDialogs(), new NoFiles());
        vm.SelectedSection = vm.Checklists.Single(c => c.Title == "Aufbau");
        var view = new MasterDataEditorView { DataContext = vm };
        var window = new Window { Content = view, Width = 1080, Height = 680 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var textBoxes = view.GetVisualDescendants().OfType<TextBox>()
            .Where(t => t.Text is "Aufstellort ELW frei?" or "Kennleuchte ein, Blaulicht aus?").ToList();
        Assert.Equal(2, textBoxes.Count);
        var checkBoxes = view.GetVisualDescendants().OfType<CheckBox>().Where(c => c.Content as string == "Pflicht").ToList();
        Assert.Equal(2, checkBoxes.Count);
        Assert.Contains(checkBoxes, c => c.IsChecked == true);
        Assert.Contains(checkBoxes, c => c.IsChecked == false);

        var dir = Path.Join(Path.GetTempPath(), "lagebuch-shots");
        Directory.CreateDirectory(dir);
        using var frame = window.CaptureRenderedFrame()!;
        frame.SavePng(Path.Join(dir, "master-data-editor-checkliste-aufbau.png"));
    }

    // #714: the PFLICHT header sat off its checkbox column, because the header and each row
    // sized their Auto columns on their own content, so the widths diverged.
    [AvaloniaFact]
    public void Checkliste_pflicht_header_lines_up_with_the_checkbox_column()
    {
        var vm = new MasterDataEditorViewModel(new SampleProvider(), new FakeDialogs(), new NoFiles());
        vm.SelectedSection = vm.Checklists.Single(c => c.Title == "Aufbau");
        var view = new MasterDataEditorView { DataContext = vm };
        var window = new Window { Content = view, Width = 1080, Height = 680 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var header = view.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == "PFLICHT");
        var checkBox = view.GetVisualDescendants().OfType<CheckBox>().First(c => c.Content as string == "Pflicht");
        var headerOrigin = header.TranslatePoint(new Point(0, 0), view);
        Assert.NotNull(headerOrigin);
        var checkBoxOrigin = checkBox.TranslatePoint(new Point(0, 0), view);
        Assert.NotNull(checkBoxOrigin);
        Assert.Equal(checkBoxOrigin.Value.X, headerOrigin.Value.X, precision: 0);
    }

    // The Trupp-Typen editor gained a Staerke and an Einsatzzeit per row (#398), so it is no
    // longer the single-string-per-row EditableListSection the simple categories use.
    [AvaloniaFact]
    public void Settings_section_labels_the_intervals_with_the_configured_leitstelle()
    {
        var vm = new MasterDataEditorViewModel(new SampleProvider(), new FakeDialogs(), new NoFiles());
        var settings = vm.Sections.OfType<SettingsSection>().Single();
        vm.SelectedSection = settings;
        var view = new MasterDataEditorView { DataContext = vm };
        var window = new Window { Content = view, Width = 1080, Height = 680 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var box = view.GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "DispatchCentreNameBox");
        Assert.Equal("ILS", box.Text);

        // #400: the interval labels follow the name as it is typed.
        settings.DispatchCentreName = "Kreisleitstelle";
        Dispatcher.UIThread.RunJobs();
        Assert.Contains(
            view.GetVisualDescendants().OfType<TextBlock>(),
            t => t.Text == "Rückmeldung an Kreisleitstelle – Erstmeldung nach");

        // The name box has no unit beside it; the shared unit column keeps it in line with the spinners.
        var boxLeft = box.TranslatePoint(new Point(0, 0), view)!.Value.X;
        Assert.All(
            view.GetVisualDescendants().OfType<NumericUpDown>(),
            n => Assert.Equal(boxLeft, n.TranslatePoint(new Point(0, 0), view)!.Value.X, precision: 0));

        var dir = Path.Join(Path.GetTempPath(), "lagebuch-shots");
        Directory.CreateDirectory(dir);
        using var frame = window.CaptureRenderedFrame()!;
        frame.SavePng(Path.Join(dir, "master-data-editor-einstellungen.png"));
    }

    // #462 field report: "{LLMMTT}" was saved without a word and the dialog pre-filled nothing.
    // The error shows under the field while the template is unreadable and goes once it is fixed.
    [AvaloniaFact]
    public void An_unreadable_einsatznummer_format_shows_an_error_under_the_field()
    {
        var vm = new MasterDataEditorViewModel(new SampleProvider(), new FakeDialogs(), new NoFiles());
        var settings = vm.Sections.OfType<SettingsSection>().Single();
        vm.SelectedSection = settings;
        var view = new MasterDataEditorView { DataContext = vm };
        var window = new Window { Content = view, Width = 1080, Height = 680 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var error = view.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "IncidentNumberFormatError");
        var field = view.GetVisualDescendants().OfType<HeaderedContentControl>().Single(h => h.Name == "IncidentNumberFormatField");
        Assert.False(error.IsEffectivelyVisible);
        Assert.DoesNotContain("invalid", field.Classes);

        settings.IncidentNumberFormat = "{A} 1.2 {LLMMTT} {NNNN}";
        Dispatcher.UIThread.RunJobs();
        Assert.True(error.IsEffectivelyVisible);
        Assert.Contains("invalid", field.Classes);
        Assert.StartsWith("Format nicht lesbar", error.Text, StringComparison.Ordinal);

        var dir = Path.Join(Path.GetTempPath(), "lagebuch-shots");
        Directory.CreateDirectory(dir);
        using (var frame = window.CaptureRenderedFrame()!)
        {
            frame.SavePng(Path.Join(dir, "master-data-editor-einsatznummer-format-error.png"));
        }

        settings.IncidentNumberFormat = "{A} 1.2 {JJMMTT} {NNNN}";
        Dispatcher.UIThread.RunJobs();
        Assert.False(error.IsEffectivelyVisible);
    }

    // #462: the field suggests the known formats, Bayern's first; picking one fills the template.
    [AvaloniaFact]
    public void The_einsatznummer_format_field_suggests_the_known_formats()
    {
        var vm = new MasterDataEditorViewModel(new SampleProvider(), new FakeDialogs(), new NoFiles());
        var settings = vm.Sections.OfType<SettingsSection>().Single();
        vm.SelectedSection = settings;
        var view = new MasterDataEditorView { DataContext = vm };
        var window = new Window { Content = view, Width = 1080, Height = 680 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var box = view.GetVisualDescendants().OfType<AutoCompleteBox>().Single(b => b.Name == "IncidentNumberFormatBox");
        Assert.Equal(SettingsSection.IncidentNumberFormatSuggestions, box.ItemsSource);

        box.Focus();
        box.IsDropDownOpen = true;
        Dispatcher.UIThread.RunJobs();
        var popup = box.GetVisualDescendants().OfType<Popup>().Single();
        Assert.True(popup.IsOpen);

        // Each row names where the format is from beside the template itself.
        var rowTexts = popup.Child!.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();
        Assert.All(
            SettingsSection.IncidentNumberFormatSuggestions,
            s =>
            {
                Assert.Contains(s.Template, rowTexts);
                Assert.Contains(s.Label, rowTexts);
            });

        window.Press(PhysicalKey.ArrowDown);
        window.Press(PhysicalKey.Enter);
        Dispatcher.UIThread.RunJobs();

        // Picking a row fills in the template alone, never its label.
        Assert.Equal("{A} 1.2 {JJMMTT} {NNNN}", settings.IncidentNumberFormat);
        Assert.Equal("{A} 1.2 {JJMMTT} {NNNN}", box.Text);
        window.Close();
    }

    [AvaloniaFact]
    public void Trupp_typen_section_renders_staerke_and_einsatzzeit_per_row()
    {
        var vm = new MasterDataEditorViewModel(new SampleProvider(), new FakeDialogs(), new NoFiles());
        vm.SelectedSection = vm.Sections.Single(s => s.Title == "Trupp-Typen");
        var view = new MasterDataEditorView { DataContext = vm };
        var window = new Window { Content = view, Width = 1080, Height = 680 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var names = view.GetVisualDescendants().OfType<TextBox>()
            .Where(t => t.Text is "Angriffstrupp" or "Wassertrupp" or "CSA-Trupp" or "Strahlenschutztrupp")
            .ToList();
        Assert.Equal(4, names.Count);

        // One Staerke and one Einsatzzeit spinner per row, carrying the row's own values. Two
        // types are three people, and they carry *different* Einsatzzeiten (20 and 30) -- which
        // is exactly what a rule keyed off the designation could not express.
        var numbers = view.GetVisualDescendants().OfType<NumericUpDown>().ToList();
        Assert.Equal(8, numbers.Count);
        Assert.Equal(2, numbers.Count(n => n.Value == 3));
        Assert.Contains(numbers, n => n.Value == 20);
        Assert.Contains(numbers, n => n.Value == 30);

        // #995: one "Funkrufname aus Nummer" box per row, ticked for the CSA-Trupp alone.
        var numbered = view.GetVisualDescendants().OfType<CheckBox>()
            .Where(c => AutomationProperties.GetName(c) == "Funkrufname aus Nummer")
            .ToList();
        Assert.Equal(4, numbered.Count);
        Assert.Equal(1, numbered.Count(c => c.IsChecked == true));

        var dir = Path.Join(Path.GetTempPath(), "lagebuch-shots");
        Directory.CreateDirectory(dir);
        using var frame = window.CaptureRenderedFrame()!;
        frame.SavePng(Path.Join(dir, "master-data-editor-trupp-typen.png"));
    }

    // The Geräte carry an Anzahl the Ausgabeliste checks, so each row has a spinner beside its name.
    [AvaloniaFact]
    public void Geraete_section_renders_an_anzahl_per_row()
    {
        var vm = new MasterDataEditorViewModel(new SampleProvider(), new FakeDialogs(), new NoFiles());
        vm.SelectedSection = vm.Sections.Single(s => s.Title == "Geräte");
        var view = new MasterDataEditorView { DataContext = vm };
        var window = new Window { Content = view, Width = 1080, Height = 680 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var names = view.GetVisualDescendants().OfType<TextBox>().Select(t => t.Text).ToList();
        Assert.Contains("Mobilteil 1", names);
        Assert.Contains("Weste EL", names);

        // Alphabetical (#830): Mobilteil 1, Sonstiges (siehe Bemerkung), Weste EL.
        var counts = view.GetVisualDescendants().OfType<NumericUpDown>().Select(n => n.Value).ToList();
        Assert.Equal(new decimal?[] { 1, 0, 2 }, counts);

        var dir = Environment.GetEnvironmentVariable("RENDER_OUT");
        if (!string.IsNullOrWhiteSpace(dir))
        {
            Directory.CreateDirectory(dir);
            using var frame = window.CaptureRenderedFrame()!;
            frame.SavePng(Path.Join(dir, "master-data-editor-geraete.png"));
        }
    }

    // #704: the Stichwörter are a plain list like Einheiten-Status, so they reuse its section and
    // template; this pins that the rows reach the screen.
    [AvaloniaFact]
    public void Stichwoerter_section_lists_the_keywords_as_editable_rows()
    {
        var vm = new MasterDataEditorViewModel(new SampleProvider(), new FakeDialogs(), new NoFiles());
        vm.SelectedSection = vm.Sections.Single(s => s.Title == "Stichwörter");
        var view = new MasterDataEditorView { DataContext = vm };
        var window = new Window { Content = view, Width = 1080, Height = 680 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var dir = Environment.GetEnvironmentVariable("LAGEBUCH_SHOT_DIR") ?? Path.Join(Path.GetTempPath(), "lagebuch-shots");
        Directory.CreateDirectory(dir);
        using (var frame = window.CaptureRenderedFrame()!)
        {
            frame.SavePng(Path.Join(dir, "master-data-editor-stichwoerter.png"));
        }

        var texts = view.GetVisualDescendants().OfType<TextBox>().Select(t => t.Text).ToList();
        Assert.Contains("B3 Person", texts);
        Assert.Contains("THL 1", texts);
    }

    // #461: a Straße carries its Ortsteil, PLZ and Ort, so the Straßen editor is a typed section,
    // built like Fahrzeuge; this pins that the rows and their fields reach the screen.
    [AvaloniaFact]
    public void Strassen_section_lists_each_street_with_ortsteil_plz_and_ort()
    {
        var vm = new MasterDataEditorViewModel(new SampleProvider(), new FakeDialogs(), new NoFiles());
        vm.SelectedSection = vm.Sections.Single(s => s.Title == "Straßen");
        var view = new MasterDataEditorView { DataContext = vm };
        var window = new Window { Content = view, Width = 1080, Height = 680 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var dir = Environment.GetEnvironmentVariable("LAGEBUCH_SHOT_DIR") ?? Path.Join(Path.GetTempPath(), "lagebuch-shots");
        Directory.CreateDirectory(dir);
        using (var frame = window.CaptureRenderedFrame()!)
        {
            frame.SavePng(Path.Join(dir, "master-data-editor-strassen.png"));
        }

        var texts = view.GetVisualDescendants().OfType<TextBox>().Select(t => t.Text).ToList();
        Assert.Contains("Lindacher Straße", texts);
        Assert.Contains("Lindach", texts);
        Assert.Contains("82256", texts);
        Assert.Contains("Fürstenfeldbruck", texts);
    }

    [AvaloniaFact]
    public void Objekte_section_renders_a_card_per_objekt_and_opens_its_label_grid()
    {
        var vm = new MasterDataEditorViewModel(new SampleProvider(), new FakeDialogs(), new NoFiles());
        var section = Assert.IsType<PremisesSection>(vm.Sections.Single(s => s.Title == "Objekte"));
        vm.SelectedSection = section;
        var view = new MasterDataEditorView { DataContext = vm };
        var window = new Window { Content = view, Width = 1080, Height = 680 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var toggles = view.GetVisualDescendants().OfType<Button>().Where(b => b.Name == "PremisesLabelToggle").ToList();
        Assert.Equal(new object?[] { "WOHNUNGEN BENENNEN (4)", "WOHNUNGEN BENENNEN" }, toggles.Select(b => b.Content));
        List<TextBox> Cells() =>
            view.GetVisualDescendants().OfType<TextBox>().Where(t => t.PlaceholderText is "Links" or "Mitte" or "Rechts").ToList();
        Assert.Empty(Cells());

        section.Rows[0].ToggleLabelGridCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();

        // Six floors of three Wohnungen; a cell that carries a label shows it, the others the
        // name the CO matrix would give them.
        var cells = Cells();
        Assert.Equal(18, cells.Count);
        Assert.Equal(new[] { "Hausmeister", "Kinderwagen", "Heizung", "Waschküche" }, cells.Select(c => c.Text).Where(t => !string.IsNullOrEmpty(t)));

        var dir = Environment.GetEnvironmentVariable("LAGEBUCH_SHOT_DIR") ?? Path.Join(Path.GetTempPath(), "lagebuch-shots");
        Directory.CreateDirectory(dir);
        using var frame = window.CaptureRenderedFrame()!;
        frame.SavePng(Path.Join(dir, "master-data-editor-objekte.png"));
    }

    [AvaloniaFact]
    public void Textbausteine_section_renders_its_areas_and_names_a_duplicate_kuerzel()
    {
        var vm = new MasterDataEditorViewModel(new SampleProvider(), new FakeDialogs(), new NoFiles());
        var section = Assert.IsType<TextSnippetsSection>(vm.Sections.Single(s => s.Title == "Textbausteine"));
        vm.SelectedSection = section;
        var view = new MasterDataEditorView { DataContext = vm };
        var window = new Window { Content = view, Width = 1080, Height = 680 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var conflicts = view.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "TextSnippetConflicts");
        Assert.False(conflicts.IsVisible);

        // One checkbox per area and row, ticked as the Stammdaten say: stl ETB only, evu Aufgaben
        // only, pol both.
        bool?[] Ticked(string area) => view.GetVisualDescendants().OfType<CheckBox>()
            .Where(c => AutomationProperties.GetName(c) == area)
            .Select(c => c.IsChecked)
            .ToArray();
        Assert.Equal(new bool?[] { true, true, true, false, false, true }, Ticked("Im ETB anbieten"));
        Assert.Equal(new bool?[] { false, false, false, true, true, true }, Ticked("In Aufgaben anbieten"));

        // A second row typed with a Kürzel already in use: named on screen, not dropped silently.
        section.Rows[2].Shortcut = "LGB";
        Dispatcher.UIThread.RunJobs();

        var dir = Environment.GetEnvironmentVariable("LAGEBUCH_SHOT_DIR") ?? Path.Join(Path.GetTempPath(), "lagebuch-shots");
        Directory.CreateDirectory(dir);
        using (var frame = window.CaptureRenderedFrame()!)
        {
            frame.SavePng(Path.Join(dir, "master-data-editor-textbausteine.png"));
        }

        Assert.True(conflicts.IsVisible);
        Assert.Equal("Doppelte Kürzel: lgb", conflicts.Text);
    }

    // #470: a Funktion carries how often it may be held, so the Rollen editor is a typed section
    // with a picker per row rather than the single-string EditableListSection the simple
    // categories use -- the same move #398 made for Trupp-Typen.
    [AvaloniaFact]
    public void Funktionen_section_renders_a_uniqueness_picker_per_row()
    {
        var vm = new MasterDataEditorViewModel(new SampleProvider(), new FakeDialogs(), new NoFiles());
        vm.SelectedSection = vm.Sections.Single(s => s.Title == "Rollen");
        var view = new MasterDataEditorView { DataContext = vm };
        var window = new Window { Content = view, Width = 1080, Height = 680 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        // Captured before the assertions: the picker assertion below is the one that fails on a
        // build without the template, and a PNG from a run that never got there proves nothing.
        var dir = Environment.GetEnvironmentVariable("LAGEBUCH_SHOT_DIR") ?? Path.Join(Path.GetTempPath(), "lagebuch-shots");
        Directory.CreateDirectory(dir);
        using (var frame = window.CaptureRenderedFrame()!)
        {
            frame.SavePng(Path.Join(dir, "master-data-editor-funktionen.png"));
        }

        // Pinned row order, so pairing the pickers with the names by index below is a claim the
        // test makes and not an accident of traversal. A ComboBox carries a TextBox of its own in
        // its template, so the name fields are the ones no picker is an ancestor of.
        var rowNames = view.GetVisualDescendants()
            .OfType<TextBox>()
            .Where(t => t.GetVisualAncestors().All(a => a is not ComboBox))
            .Select(t => t.Text);
        Assert.Equal(new[] { "EL", "EAL", "Melder", "ZF", "GF" }, rowNames);

        // One picker per row, each carrying that row's own mode. Asserted as a value, not as
        // presence: the mode used to be dropped on load and defaulted on save, so a ComboBox that
        // merely exists would have passed.
        var pickers = UniquenessPickers(view);
        Assert.Equal(5, pickers.Count);
        Assert.Equal(
            new object?[]
            {
                RoleUniqueness.UniquePerIncident,
                RoleUniqueness.UniquePerSection,
                RoleUniqueness.Multiple,
                RoleUniqueness.Multiple,
                RoleUniqueness.Multiple,
            },
            pickers.Select(c => c.SelectedValue));

        // The Führungs-Organisation slot picker carries each row's own post, "—" for none.
        Assert.Equal(
            new object?[] { RoleSlot.Leiter, RoleSlot.Leiter, RoleSlot.Melder, RoleSlot.None, RoleSlot.None },
            view.GetVisualDescendants().OfType<ComboBox>()
                .Where(c => AutomationProperties.GetName(c) == "Führungs-Organisation")
                .Select(c => c.SelectedValue));
        Assert.Contains("FÜHRUNGS-ORGANISATION", view.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text));

        // The item template renders the German label, so the selection is readable and not a bare
        // enum.
        var labels = view.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();
        Assert.Contains("einmal je Einsatz", labels);
        Assert.Contains("einmal je Abschnitt", labels);
        Assert.Contains("mehrfach", labels);
    }

    // Phone width (the app's narrow breakpoint is 640): the name field of a Funktion, a
    // Funkgruppe or a Trupp-Typ must stay wide enough to read and type in.
    [AvaloniaTheory]
    [InlineData("Rollen", "stammdaten-rollen-narrow.png")]
    [InlineData("Funkgruppen", "stammdaten-funkgruppen-narrow.png")]
    [InlineData("Trupp-Typen", "stammdaten-trupp-typen-narrow.png")]
    public void Picker_rows_keep_a_usable_name_field_at_phone_width(string title, string file)
    {
        var vm = new MasterDataEditorViewModel(new SampleProvider(), new FakeDialogs(), new NoFiles());
        vm.SelectedSection = vm.Sections.Single(s => s.Title == title);
        var view = new MasterDataEditorView { DataContext = vm };
        var window = new Window { Content = view, Width = 400, Height = 680 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        // On a phone picking a category steps into it; the selection above ran before the view
        // measured itself as narrow, so step in explicitly.
        Assert.True(vm.IsNarrow);
        vm.IsDetailOpen = true;
        Dispatcher.UIThread.RunJobs();

        var dir = Environment.GetEnvironmentVariable("LAGEBUCH_SHOT_DIR") ?? Path.Join(Path.GetTempPath(), "lagebuch-shots");
        Directory.CreateDirectory(dir);
        using (var frame = window.CaptureRenderedFrame()!)
        {
            frame.SavePng(Path.Join(dir, file));
        }

        var name = view.GetVisualDescendants().OfType<TextBox>()
            .First(t => t.GetVisualAncestors().All(a => a is not ComboBox));
        Assert.True(name.Bounds.Width >= 90, $"{title}: the name field is only {name.Bounds.Width:F0}px wide at 400px");

        if (title == "Rollen")
        {
            // Both picker pairs of a block start on the same left edge on a phone.
            var first = view.GetVisualDescendants().OfType<ComboBox>()
                .First(c => AutomationProperties.GetName(c) == "Eindeutigkeit");
            var second = view.GetVisualDescendants().OfType<ComboBox>()
                .First(c => AutomationProperties.GetName(c) == "Führungs-Organisation");
            var left1 = first.TranslatePoint(default, view)!.Value.X;
            var left2 = second.TranslatePoint(default, view)!.Value.X;
            Assert.True(Math.Abs(left1 - left2) <= 1.0, $"Eindeutigkeit starts at {left1:F0}, Führungs-Organisation at {left2:F0}");
        }
    }

    private static List<ComboBox> UniquenessPickers(Control view) =>
        view.GetVisualDescendants().OfType<ComboBox>()
            .Where(c => AutomationProperties.GetName(c) == "Eindeutigkeit")
            .ToList();

    [AvaloniaFact]
    public void Funkgruppen_section_renders_name_number_kind_and_note_per_row()
    {
        var vm = new MasterDataEditorViewModel(new SampleProvider(), new FakeDialogs(), new NoFiles());
        vm.SelectedSection = vm.Sections.Single(s => s.Title == "Funkgruppen");
        var view = new MasterDataEditorView { DataContext = vm };
        var window = new Window { Content = view, Width = 1080, Height = 680 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var dir = Environment.GetEnvironmentVariable("LAGEBUCH_SHOT_DIR") ?? Path.Join(Path.GetTempPath(), "lagebuch-shots");
        Directory.CreateDirectory(dir);
        using (var frame = window.CaptureRenderedFrame()!)
        {
            frame.SavePng(Path.Join(dir, "master-data-editor-funkgruppen.png"));
        }

        var texts = view.GetVisualDescendants().OfType<TextBox>()
            .Where(t => t.GetVisualAncestors().All(a => a is not ComboBox))
            .Select(t => t.Text)
            .ToList();
        Assert.Contains("FW_MUSTER", texts);
        Assert.Contains("301_F", texts);
        Assert.Contains("Atemschutzüberwachung", texts);

        var kinds = view.GetVisualDescendants().OfType<ComboBox>()
            .Where(c => AutomationProperties.GetName(c) == "Betriebsart der Funkgruppe")
            .Select(c => c.SelectedValue);

        // The favourite FW_MUSTER leads, the rest follow alphabetically (#833).
        Assert.Equal(
            new object?[] { TalkGroupKind.Tmo, TalkGroupKind.Dmo, TalkGroupKind.Dmo, TalkGroupKind.Tmo },
            kinds);
        var favourites = view.GetVisualDescendants().OfType<CheckBox>()
            .Where(c => AutomationProperties.GetName(c) == "Favorit")
            .Select(c => c.IsChecked);
        Assert.Equal(new bool?[] { true, false, false, false }, favourites);
        var labels = view.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();
        Assert.Contains("KURZWAHL", labels);
        Assert.DoesNotContain("NUMMER", labels);
        Assert.Contains("BETRIEBSART", labels);
        Assert.DoesNotContain("ART", labels);
        Assert.Contains("FAVORIT", labels);
    }

    // The other half of the same binding: choosing a mode in the view has to reach the row the
    // save reads. A one-way SelectedValue would render every mode correctly and drop the
    // operator's choice, which is the bug this section exists to fix.
    [AvaloniaFact]
    public void Choosing_a_uniqueness_in_the_view_reaches_the_row()
    {
        var vm = new MasterDataEditorViewModel(new SampleProvider(), new FakeDialogs(), new NoFiles());
        var section = (RolesSection)vm.Sections.Single(s => s.Title == "Rollen");
        vm.SelectedSection = section;
        var view = new MasterDataEditorView { DataContext = vm };
        var window = new Window { Content = view, Width = 1080, Height = 680 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var pickers = UniquenessPickers(view);
        Assert.Equal(5, pickers.Count);

        pickers[0].SelectedValue = RoleUniqueness.UniquePerSection;
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(RoleUniqueness.UniquePerSection, section.Rows[0].Uniqueness);
    }

    // The Fahrzeugkennungen: the middle number of a Funkrufname and the Fahrzeugtyp it stands for.
    // The type is picked from the same sorted catalogue a Fahrzeug row offers.
    [AvaloniaFact]
    public void Fahrzeugkennungen_section_renders_kennung_and_a_sorted_type_picker_per_row()
    {
        var vm = new MasterDataEditorViewModel(new SampleProvider(), new FakeDialogs(), new NoFiles());
        var section = (VehicleTypeCodesSection)vm.Sections.Single(s => s.Title == "Fahrzeugkennungen");
        vm.SelectedSection = section;
        var view = new MasterDataEditorView { DataContext = vm };
        var window = new Window { Content = view, Width = 1080, Height = 680 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        Assert.True(view.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "VehicleTypeCodesHint").IsEffectivelyVisible);
        var kennungen = view.GetVisualDescendants().OfType<TextBox>().Where(t => t.Name == "KennungBox").ToList();
        Assert.Equal(["10", "11", "12"], kennungen.Select(t => t.Text));
        var types = view.GetVisualDescendants().OfType<AutoCompleteBox>().Where(b => b.Name == "VehicleTypeCodeTypeBox").ToList();
        Assert.Equal(["KdoW", "ELW 1", "MZF"], types.Select(b => b.Text));

        kennungen[0].Text = "13";
        Dispatcher.UIThread.RunJobs();

        Assert.Equal("13", section.ToValues()[0].Kennung);
        Assert.True(vm.IsDirty);

        // A new row's type box offers the whole catalogue, alphabetically, the MZF among it.
        section.AddCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        var box = view.GetVisualDescendants().OfType<AutoCompleteBox>().Last(b => b.Name == "VehicleTypeCodeTypeBox");
        box.Focus(NavigationMethod.Tab);
        Dispatcher.UIThread.RunJobs();
        window.Press(PhysicalKey.ArrowDown);
        Dispatcher.UIThread.RunJobs();

        Assert.True(box.IsDropDownOpen);
        var popup = box.GetVisualDescendants().OfType<Popup>().Single();
        Assert.NotNull(popup.Child);
        var offered = popup.Child.GetVisualDescendants().OfType<ListBoxItem>().Select(i => i.Content as string).ToList();
        Assert.Equal(["DLK", "ELW 1", "ELW 2"], offered.Take(3));
        Assert.Contains("MZF", Assert.IsAssignableFrom<IEnumerable<string>>(box.ItemsSource));
    }

    // The alarm's place names: the place as the Leitstelle writes it and the Funkrufnamen's short form.
    [AvaloniaFact]
    public void Alarmierung_section_renders_place_and_abbreviation_per_row()
    {
        var vm = new MasterDataEditorViewModel(new SampleProvider(), new FakeDialogs(), new NoFiles());
        var section = (DispatchPlaceNamesSection)vm.Sections.Single(s => s.Title == "Alarmierung");
        vm.SelectedSection = section;
        var view = new MasterDataEditorView { DataContext = vm };
        var window = new Window { Content = view, Width = 1080, Height = 680 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        Assert.True(view.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "DispatchPlaceNamesHint").IsEffectivelyVisible);
        var boxes = view.GetVisualDescendants().OfType<TextBox>().Where(t => t.Text is "Musterstadt" or "MST").ToList();
        Assert.Equal(2, boxes.Count);

        var dir = Environment.GetEnvironmentVariable("RENDER_OUT");
        if (!string.IsNullOrWhiteSpace(dir))
        {
            Directory.CreateDirectory(dir);
            using var frame = window.CaptureRenderedFrame()!;
            frame.SavePng(Path.Join(dir, "master-data-editor-alarmierung.png"));
        }

        boxes.Single(t => t.Text == "MST").Text = "MSTD";
        Dispatcher.UIThread.RunJobs();

        Assert.Equal("MSTD", section.ToValues().Single().Abbreviation);
        Assert.True(vm.IsDirty);
    }

    [AvaloniaFact]
    public void Links_section_renders_name_and_url_per_row()
    {
        var vm = new MasterDataEditorViewModel(new SampleProvider(), new FakeDialogs(), new NoFiles());
        vm.SelectedSection = vm.Sections.Single(s => s.Title == "Links");
        var view = new MasterDataEditorView { DataContext = vm };
        var window = new Window { Content = view, Width = 1080, Height = 680 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var textBoxes = view.GetVisualDescendants().OfType<TextBox>()
            .Where(t => t.Text is "Wetterdienst" or "https://dwd.de" or "Kartendienst" or "https://example.org/karte")
            .ToList();
        Assert.Equal(4, textBoxes.Count);

        // #518: each row carries its group, blank for an ungrouped link.
        var groups = view.GetVisualDescendants().OfType<AutoCompleteBox>()
            .Where(b => b.Name == "LinkGroupBox")
            .Select(b => b.Text ?? string.Empty)
            .ToList();
        Assert.Equal(new[] { string.Empty, "Karten" }, groups);

        var dir = Path.Join(Path.GetTempPath(), "lagebuch-shots");
        Directory.CreateDirectory(dir);
        using var frame = window.CaptureRenderedFrame()!;
        frame.SavePng(Path.Join(dir, "master-data-editor-links.png"));
    }

    // #76: the Fahrzeuge section — Wache + Funkrufname + Sitzplätze per row, Wache and
    // Funkrufname as AutoCompleteBoxes fed from the master data (free text still allowed).
    // Issue #698: manual sorting was rarely needed and awkward to use, so only Navigation, whose
    // order IS the Einsatz sidebar's, the Checklisten, whose order is the sequence of steps, and
    // the Links, whose order is the Einsatz's link list, keep their up/down buttons -- and, since
    // #715, the Einheiten-Status, whose order is the STATUS picker's in the Kräfte, and the
    // Textbausteine, whose order is the one :: offers them in. Every other category keeps the
    // order its entries already have, and a new entry goes to the end.
    [AvaloniaFact]
    public void Only_ordered_categories_offer_moving_rows_up_and_down()
    {
        var vm = new MasterDataEditorViewModel(new SampleProvider(), new FakeDialogs(), new NoFiles());
        var view = new MasterDataEditorView { DataContext = vm };
        var window = new Window { Content = view, Width = 1080, Height = 680 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        int Buttons(params string[] names) => view.GetVisualDescendants().OfType<Button>()
            .Count(b => names.Contains(AutomationProperties.GetName(b), StringComparer.Ordinal));

        foreach (var section in vm.Sections.Concat<EditorSection>(vm.Checklists))
        {
            vm.SelectedSection = section;
            Dispatcher.UIThread.RunJobs();
            var moveButtons = Buttons("Nach oben", "Nach unten");
            var removeButtons = Buttons("Entfernen");

            if (section is NavigationSection or EditableListSection or ChecklistTemplateSection or LinksSection or TextSnippetsSection)
            {
                Assert.True(moveButtons > 0, $"{section.Title} lost its up/down buttons");
            }
            else
            {
                Assert.True(moveButtons == 0, $"{section.Title} still offers moving rows up and down");
            }

            if (section.Title is "Rollen" or "Einheiten-Status" or "Trupp-Typen" or "Links" or "Fahrzeuge" or "Funkgruppen" or "Aufbau")
            {
                // The sample has rows here, so the check above is not vacuous.
                Assert.True(removeButtons > 0, $"{section.Title} shows no rows to check");
            }
        }
    }

    // Issue #197: the ▲/▼/✕ row-action buttons used to be Unicode text on a Button, which
    // defaults to Oswald -- a font that carries none of the three codepoints, so the affordance
    // only ever appeared where the OS happened to supply a fallback face. Now PathIcons like the
    // ETB grid's row actions, so the icons come from bundled vector data.
    [AvaloniaFact]
    public void Links_section_row_actions_render_laid_out_icons()
    {
        var vm = new MasterDataEditorViewModel(new SampleProvider(), new FakeDialogs(), new NoFiles());
        vm.SelectedSection = vm.Sections.Single(s => s.Title == "Links");
        var view = new MasterDataEditorView { DataContext = vm };
        var window = new Window { Content = view, Width = 1080, Height = 680 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var rowButtons = view.GetVisualDescendants().OfType<Button>()
            .Where(b => b.Classes.Contains("icon-btn"))
            .ToList();

        // Two Links rows, each with up/down/remove.
        Assert.Equal(6, rowButtons.Count);
        foreach (var button in rowButtons)
        {
            var icon = Assert.Single(button.GetVisualDescendants().OfType<PathIcon>());
            Assert.True(
                icon.Bounds.Width > 0,
                $"the icon in the {button.GetValue(ToolTip.TipProperty)} button has zero width -- nothing is drawn");
        }
    }

    [AvaloniaFact]
    public void Fahrzeuge_section_renders_wache_callsign_and_seats_per_row()
    {
        var vm = new MasterDataEditorViewModel(new SampleProvider(), new FakeDialogs(), new NoFiles());
        var section = (VehiclesSection)vm.Sections.Single(s => s.Title == "Fahrzeuge");
        section.Rows[0].Wache = "FFB Wache 1";
        section.Rows[0].CallSign = "FFB 1/44/1";
        section.Rows[0].Seats = 9;
        section.Rows[0].HasZugfuehrer = true;
        vm.SelectedSection = section;

        var view = new MasterDataEditorView { DataContext = vm };
        var window = new Window { Content = view, Width = 1080, Height = 680 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var boxes = view.GetVisualDescendants().OfType<AutoCompleteBox>().ToList();

        // PlaceholderText: Watermark is obsolete in C# under Avalonia 12 (XAML keeps the old name).
        // #137: placeholders now show anonymized examples instead of restating the label.
        Assert.Contains(boxes, b => b.Text == "FFB Wache 1" && b.PlaceholderText == AnonymizedExampleData.BrigadePlaceholder);
        Assert.Contains(boxes, b => b.Text == "FFB 1/44/1" && b.PlaceholderText == AnonymizedExampleData.CallSignPlaceholder);

        // The suggestions are derived from the vehicles and roster as loaded; free text stays possible.
        var wacheBox = boxes.First(b => b.PlaceholderText == AnonymizedExampleData.BrigadePlaceholder);
        Assert.Equal(new[] { "FFB Wache 1", "Aich", "Puch" }, wacheBox.ItemsSource);
        Assert.Equal(
            new[] { "FFB 1/10/1", "Aich 42/1", "Puch 40/1", "Land 1" },
            boxes.First(b => b.PlaceholderText == AnonymizedExampleData.CallSignPlaceholder).ItemsSource);
        Assert.Contains(view.GetVisualDescendants().OfType<NumericUpDown>(), n => n.Value == 9);

        // The ZF checkbox (#missing-stammdaten-field) marks a command vehicle carrying the Zugführer.
        var zfCheckBox = Assert.Single(
            view.GetVisualDescendants().OfType<CheckBox>(),
            c => ToolTip.GetTip(c) as string == "Zugführerfahrzeug" && c.IsChecked == true);
        Assert.Equal(new Vehicle("FFB Wache 1", "FFB 1/44/1", 9, HasZugfuehrer: true), section.ToValues()[0]);
        Assert.Equal(3, section.ToValues().Count);

        // The header Grid and the row template's Grid are separate layout passes; the header's
        // trailing columns used to size to "Auto" against its own (empty) content instead of the
        // row template's buttons, so the header's star columns came out wider and dragged ZF (and
        // SITZPLÄTZE) to the right of their actual data columns. Both Grids now share fixed pixel
        // widths for those columns, so the header and its column line up exactly.
        var zfHeader = Assert.Single(view.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "ZF");
        Assert.Equal(zfHeader.Bounds.X, zfCheckBox.Bounds.X, 1);

        // Own or a neighbouring brigade's vehicle (#458): one checkbox per row, all ticked by
        // default, under its own header.
        var ownCheckBoxes = view.GetVisualDescendants().OfType<CheckBox>()
            .Where(c => AutomationProperties.GetName(c) == "Eigenes Fahrzeug").ToList();
        Assert.Equal(3, ownCheckBoxes.Count);
        Assert.All(ownCheckBoxes, c => Assert.True(c.IsChecked));
        var ownHeader = Assert.Single(view.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "EIGEN");
        Assert.Equal(ownHeader.Bounds.X, ownCheckBoxes[0].Bounds.X, 1);

        var dir = Path.Join(Path.GetTempPath(), "lagebuch-shots");
        Directory.CreateDirectory(dir);
        using var frame = window.CaptureRenderedFrame()!;
        frame.SavePng(Path.Join(dir, "master-data-editor-fahrzeuge-after.png"));
    }

    // SPEICHERN stays grey while Funkrufnamen collide, so the banner naming them must show every
    // one (#657). It used to run on in a single line and lose the tail off the edge of the header.
    [AvaloniaFact]
    public void A_long_funkrufname_conflict_list_wraps_inside_the_banner()
    {
        var vm = new MasterDataEditorViewModel(new SampleProvider(), new FakeDialogs(), new NoFiles());
        var section = (VehiclesSection)vm.Sections.Single(s => s.Title == "Fahrzeuge");

        // Twelve doubled Funkrufnamen: far more than one 520px line holds.
        for (var n = 1; n <= 12; n++)
        {
            for (var i = 0; i < 2; i++)
            {
                section.AddCommand.Execute(null);
                section.Rows[^1].Wache = "Musterwache Nord";
                section.Rows[^1].CallSign = $"Musterstadt {n}/44/1";
            }
        }

        vm.SelectedSection = section;
        var view = new MasterDataEditorView { DataContext = vm };
        var window = new Window { Content = view, Width = 1080, Height = 680 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        Assert.NotNull(vm.VehicleConflicts);
        Assert.False(vm.SaveCommand.CanExecute(null));
        var text = view.GetControl<TextBlock>("VehicleConflictsText");
        Assert.True(text.IsEffectivelyVisible);
        Assert.True(text.Bounds.Width <= 521, $"banner text is {text.Bounds.Width}px wide");
        Assert.True(text.Bounds.Height > 2 * text.FontSize, $"banner text is {text.Bounds.Height}px high: not wrapped");

        var dir = Path.Join(Path.GetTempPath(), "lagebuch-shots");
        Directory.CreateDirectory(dir);
        using var frame = window.CaptureRenderedFrame()!;
        frame.SavePng(Path.Join(dir, "master-data-editor-conflicts.png"));
    }

    // IMPORTIEREN used to go grey while edits were unsaved, with nothing saying why (#657).
    [AvaloniaFact]
    public async Task Pressing_import_with_unsaved_edits_names_what_to_do_first()
    {
        var vm = new MasterDataEditorViewModel(new SampleProvider(), new FakeDialogs(), new NoFiles());
        var view = new MasterDataEditorView { DataContext = vm };
        var window = new Window { Content = view, Width = 1080, Height = 680 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        vm.Sections.OfType<RolesSection>().Single().AddCommand.Execute(null);
        Assert.True(view.GetControl<Button>("ImportButton").IsEffectivelyEnabled);
        await vm.ImportCommand.ExecuteAsync(null);
        Dispatcher.UIThread.RunJobs();

        Assert.True(view.GetControl<Border>("FileErrorBanner").IsVisible);
        Assert.Equal("Erst SPEICHERN oder VERWERFEN, dann importieren.", vm.FileError);

        var dir = Path.Join(Path.GetTempPath(), "lagebuch-shots");
        Directory.CreateDirectory(dir);
        using var frame = window.CaptureRenderedFrame()!;
        frame.SavePng(Path.Join(dir, "master-data-editor-import-dirty.png"));
    }

    [AvaloniaFact]
    public void Personal_section_marks_each_person_as_own_under_its_own_header()
    {
        var vm = new MasterDataEditorViewModel(new SampleProvider(), new FakeDialogs(), new NoFiles());
        var section = (PersonnelSection)vm.Sections.Single(s => s.Title == "Personal");
        vm.SelectedSection = section;

        var view = new MasterDataEditorView { DataContext = vm };
        var window = new Window { Content = view, Width = 1080, Height = 680 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var ownCheckBoxes = view.GetVisualDescendants().OfType<CheckBox>()
            .Where(c => AutomationProperties.GetName(c) == "Eigenes Personal").ToList();
        Assert.Equal(2, ownCheckBoxes.Count);

        // Unticking the box is what takes a neighbouring brigade's person out of the
        // Lagebuchführer suggestions (#458), so it has to reach the saved record.
        ownCheckBoxes[1].IsChecked = false;
        Assert.False(section.ToPeople().Single(p => p.LastName == "Musterfrau").IsOwn);

        // The header's trailing column used to be "Auto", which sized to the header's own empty
        // cell and pushed every header after NACHNAME right of its field.
        var headers = view.GetVisualDescendants().OfType<TextBlock>().ToList();
        var ownHeader = Assert.Single(headers, t => t.Text == "EIGEN");
        Assert.Equal(ownHeader.Bounds.X, ownCheckBoxes[0].Bounds.X, 1);
        var phoneHeader = Assert.Single(headers, t => t.Text == "TELEFON");
        var phoneBox = Assert.Single(
            view.GetVisualDescendants().OfType<TextBox>(),
            b => b.Text == "01 71 / 1 23 45 67");
        Assert.Equal(phoneHeader.Bounds.X, phoneBox.Bounds.X, 1);

        var dir = Path.Join(Path.GetTempPath(), "lagebuch-shots");
        Directory.CreateDirectory(dir);
        using var frame = window.CaptureRenderedFrame()!;
        frame.SavePng(Path.Join(dir, "master-data-editor-personal-after.png"));
    }

    // The rail is two ListBoxes over one SelectedSection, which only works because that property
    // refuses a null write. This has to be driven through the controls: Avalonia's SelectedItem is
    // a two-way direct property with no re-entrancy guard, so picking in one list makes the other
    // clear itself and write null back. A view-model-only test passes even when the XAML is wrong.
    [AvaloniaFact]
    public void Picking_a_checklist_does_not_let_the_category_rail_clear_the_selection()
    {
        var vm = new MasterDataEditorViewModel(new SampleProvider(), new FakeDialogs(), new NoFiles());
        var view = new MasterDataEditorView { DataContext = vm };
        var window = new Window { Content = view, Width = 1080, Height = 680 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var categories = view.GetControl<ListBox>("CategoryList");
        var checklists = view.GetControl<ListBox>("ChecklistList");

        checklists.SelectedIndex = 0;
        Dispatcher.UIThread.RunJobs();

        Assert.Same(vm.Checklists[0], vm.SelectedSection);
        Assert.Null(categories.SelectedItem);

        // ...and back again, so neither direction leaves both rails blank.
        categories.SelectedIndex = 0;
        Dispatcher.UIThread.RunJobs();

        Assert.Same(vm.Sections[0], vm.SelectedSection);
        Assert.Null(checklists.SelectedItem);
    }

    // A brigade may keep no Checklisten at all. The group then shows a line saying so rather than
    // an empty box, and the list is collapsed so it is not a dead tab stop.
    [AvaloniaFact]
    public void An_editor_without_checklisten_shows_the_empty_state()
    {
        var vm = new MasterDataEditorViewModel(new EmptyProvider(), new FakeDialogs(), new NoFiles());
        var view = new MasterDataEditorView { DataContext = vm };
        var window = new Window { Content = view, Width = 1080, Height = 680 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        Assert.True(view.GetControl<TextBlock>("NoChecklistsText").IsVisible);
        Assert.False(view.GetControl<ListBox>("ChecklistList").IsVisible);
        Assert.Equal(18, view.GetControl<ListBox>("CategoryList").ItemCount);

        // Laid out, not merely IsVisible -- that property stays true for a button clipped to
        // nothing, which is exactly the failure a docked action is supposed to rule out.
        Assert.True(view.GetControl<Button>("AddChecklistButton").Bounds.Height > 0);
    }

    // The rail used to be two ListBoxes each scrolling itself. Eight fixed categories ate the
    // height, so the Checklisten got a ~90px viewport, grew their own scrollbar for a single
    // entry, and clipped a row mid-card. One ScrollViewer owns the rail now; these pin that it
    // stays that way, because the symptom only appears once the rail is too short.
    [AvaloniaFact]
    public void The_rail_has_exactly_one_scroll_region_when_it_overflows()
    {
        var vm = new MasterDataEditorViewModel(new SampleProvider(), new FakeDialogs(), new NoFiles());
        var view = new MasterDataEditorView { DataContext = vm };
        var window = new Window { Content = view, Width = 1080, Height = 480 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        // Captured before the assertions: on a build with the old nested scrollers this frame is
        // the "before" screenshot, showing the inner scrollbar and the half-row.
        var dir = Environment.GetEnvironmentVariable("RENDER_OUT");
        if (!string.IsNullOrWhiteSpace(dir))
        {
            Directory.CreateDirectory(dir);
            using var frame = window.CaptureRenderedFrame()!;
            frame.SavePng(Path.Join(dir, "stammdaten-rail-scrolling.png"));
        }

        var rail = view.GetControl<ScrollViewer>("RailScroll");
        var railMessage = $"the rail is {rail.Extent.Height:F0}px in a {rail.Viewport.Height:F0}px "
            + "viewport -- it does not overflow at 480px, so this fixture proves nothing.";
        Assert.True(rail.Extent.Height > rail.Viewport.Height, railMessage);

        // Each list is as tall as its own rows. This is the assertion that matters: because the
        // lists are set to Disabled they clip rather than scroll, so a squeezed list shows no
        // scrollbar and an Extent-vs-Viewport check would pass while rows quietly vanished.
        foreach (var name in new[] { "CategoryList", "ChecklistList" })
        {
            var list = view.GetControl<ListBox>(name);
            var listRows = list.GetVisualDescendants().OfType<ListBoxItem>().ToArray();
            Assert.NotEmpty(listRows);

            var last = listRows[^1];
            var needed = last.TranslatePoint(new Point(0, last.Bounds.Height), list)!.Value.Y;
            var squeezedMessage = $"{name} is {list.Bounds.Height:F0}px tall but its rows need "
                + $"{needed:F0}px -- it is squeezed inside the rail, which is how the Checklisten "
                + "ended up with a viewport too small to show one entry.";
            Assert.True(needed <= list.Bounds.Height + 0.5, squeezedMessage);

            var inner = Assert.Single(list.GetVisualDescendants().OfType<ScrollViewer>());
            var innerMessage = $"{name} is {inner.Extent.Height:F0}px in a "
                + $"{inner.Viewport.Height:F0}px viewport -- it scrolls itself, so the rail has "
                + "two scroll regions again.";
            Assert.True(inner.Extent.Height <= inner.Viewport.Height + 0.5, innerMessage);
        }

        // No row cut in half: the last category's bottom edge lies inside the scrolled extent.
        var rows = view.GetControl<ListBox>("CategoryList").GetVisualDescendants().OfType<ListBoxItem>().ToArray();
        Assert.Equal(18, rows.Length);
        var lastBottom = rows[^1].TranslatePoint(new Point(0, rows[^1].Bounds.Height), rail)!.Value.Y;
        var clipMessage = $"the last category ends {lastBottom:F0}px into a "
            + $"{rail.Extent.Height:F0}px extent -- it is clipped.";
        Assert.True(lastBottom <= rail.Extent.Height + 0.5, clipMessage);

        // The docked action survives a rail too short for its content.
        var button = view.GetControl<Button>("AddChecklistButton");
        Assert.True(button.Bounds.Height > 0);
        Assert.True(
            button.TranslatePoint(new Point(0, button.Bounds.Height), window)!.Value.Y <= window.Height,
            "«+ NEUE CHECKLISTE» is pushed off the bottom of a short rail.");
    }

    [AvaloniaFact]
    public void A_rail_that_fits_shows_no_scrollbar_at_all()
    {
        var vm = new MasterDataEditorViewModel(new SampleProvider(), new FakeDialogs(), new NoFiles());
        var view = new MasterDataEditorView { DataContext = vm };

        // Tall enough for every category and this fixture's two Checklisten; grows with the rail.
        var window = new Window { Content = view, Width = 1080, Height = 1370 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var rail = view.GetControl<ScrollViewer>("RailScroll");
        var message = $"the rail wants {rail.Extent.Height:F0}px in a "
            + $"{rail.Viewport.Height:F0}px viewport -- it scrolls even though there is room "
            + "for every entry.";
        Assert.True(rail.Extent.Height <= rail.Viewport.Height + 0.5, message);
    }

    private sealed class EmptyProvider : IMasterDataProvider
    {
        public MasterDataSet Get() => MasterDataSet.Empty;

        public void Save(MasterDataSet set)
        {
        }
    }
}
