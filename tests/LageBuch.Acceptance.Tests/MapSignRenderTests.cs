using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using LageBuch.App.Shared.Controls;
using LageBuch.App.Shared.Views;
using LageBuch.AppLogic;
using LageBuch.AppLogic.Services.Map;
using LageBuch.AppLogic.Services.Map.Signs;
using LageBuch.AppLogic.ViewModels;
using LageBuch.Domain;
using LageBuch.Domain.Leadership;
using LageBuch.Domain.ValueObjects;
using LageBuch.Persistence.MasterData;

namespace LageBuch.Acceptance.Tests;

/// <summary>Taktische Zeichen drawn, on the Lagekarte and in the picker (#1079).</summary>
public sealed class MapSignRenderTests : IDisposable
{
    private static readonly GeoPoint Marktplatz = new(48.1785, 11.2555);

    private readonly string _dir = Directory.CreateTempSubdirectory("lagebuch-test-").FullName;
    private readonly HttpClient _http = new();

    public void Dispose()
    {
        _http.Dispose();
        Directory.Delete(_dir, recursive: true);
    }

    // The sheets a reviewer holds beside the Empfehlungen, as many as the headless screen needs.
    // Dark as well: on the night map only its white rim and ground make a black sign readable.
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Every_sign_of_the_catalogue_draws(bool dark)
    {
        const int signsPerSheet = 40;
        var number = 0;
        foreach (var signs in SignCatalogue.All.Chunk(signsPerSheet))
        {
            number++;
            var sheet = new WrapPanel { Width = 1280, Background = dark ? Brushes.Black : Brushes.White };
            foreach (var sign in signs)
            {
                var tile = new StackPanel { Width = 156, Margin = new Thickness(2, 8) };
                tile.Children.Add(new MapSignControl { Definition = sign, SymbolSize = 110, HorizontalAlignment = HorizontalAlignment.Center });
                tile.Children.Add(new TextBlock
                {
                    Text = $"{sign.Reference}\n{sign.Name}",
                    TextAlignment = TextAlignment.Center,
                    TextWrapping = TextWrapping.Wrap,
                    Foreground = dark ? Brushes.White : Brushes.Black,
                });
                sheet.Children.Add(tile);
            }

            var window = new Window { Content = sheet, SizeToContent = SizeToContent.WidthAndHeight };
            window.Show();
            Dispatcher.UIThread.RunJobs();

            using var frame = window.CaptureRenderedFrame() ?? throw new InvalidOperationException("No frame.");
            frame.SavePng(Path.Join(Shots(), $"taktische-zeichen-blatt-{number}{(dark ? "-dunkel" : string.Empty)}.png"));
            Assert.All(sheet.GetVisualDescendants().OfType<MapSignControl>(), s => Assert.True(s.Bounds.Width > 0));
            window.Close();
        }
    }

    [AvaloniaFact]
    public void A_letter_beside_a_sign_has_a_white_rim_to_be_read_on_the_night_map()
    {
        const int size = 256;
        var sign = new MapSignControl { Definition = SignCatalogue.Find("person-betroffen"), SymbolSize = size };
        var window = new Window { Content = sign, Background = Brushes.Black, Width = size, Height = size };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        using var frame = window.CaptureRenderedFrame() ?? throw new InvalidOperationException("No frame.");
        using var buffer = frame.Lock();

        // The corner that holds the "B" and nothing of the diamond: without a rim it is black on black.
        var corner = Enumerable.Range(200, 50).SelectMany(x => Enumerable.Range(6, 56).Select(y => (x, y)));
        var brightest = corner.Max(p => Marshal.ReadByte(buffer.Address, (p.y * buffer.RowBytes) + (p.x * 4)));
        Assert.True(brightest > 200, $"No white rim around the letter (brightest {brightest}).");
        window.Close();
    }

    [AvaloniaFact]
    public void A_mark_in_front_does_not_move_a_sign_off_its_spot()
    {
        var (window, view, vm, session) = Show();
        using var map = vm;
        session.AddMapSign("gefahr", "Gefahr", Marktplatz);
        Dispatcher.UIThread.RunJobs();
        var before = Middle(view, Placed(view).Single());

        session.ChangeMapSign(session.Incident.MapSigns[0].Id, isSuspected: true, isAcute: true);
        Dispatcher.UIThread.RunJobs();
        var sign = Placed(view).Single();
        var after = Middle(view, sign);

        Assert.True(sign.Bounds.Width > sign.Bounds.Height);
        Assert.InRange(Math.Abs(after.X - before.X), 0, 1.0);
        Assert.InRange(Math.Abs(after.Y - before.Y), 0, 1.0);
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_Lage_is_marked_with_signs_on_the_map(bool night)
    {
        var (window, view, vm, session) = Show();
        using var map = vm;
        vm.IsNightMap = night;
        session.SetIncidentLocation(Marktplatz);
        PlaceTheLage(session);
        vm.Map.ChangeViewCommand.Execute(new MapViewChange(Marktplatz, 17));
        Dispatcher.UIThread.RunJobs();

        var signs = Placed(view);
        Assert.Equal(session.Incident.MapSigns.Count, signs.Count);
        Assert.Contains(signs, s => s.Definition is null && s.SignName == "Neues Zeichen");
        Assert.Equal(23, view.GetVisualDescendants().OfType<ItemsControl>().Single(i => i.Name == "FavouriteList").ItemCount);

        // A tap opens the card, with everything a road sign offers.
        var road = signs.Single(s => s.Definition?.Key == "gesperrt");
        var at = road.TranslatePoint(new Point(road.Bounds.Width / 2, road.Bounds.Height / 2), window) ?? default;
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Gesperrt", vm.SelectedSign?.Name);
        Assert.True(Named<StackPanel>(view, "SignTurn").IsEffectivelyVisible);
        Assert.True(Named<StackPanel>(view, "SignHints").IsEffectivelyVisible);

        using var frame = window.CaptureRenderedFrame() ?? throw new InvalidOperationException("No frame.");
        frame.SavePng(Path.Join(Shots(), night ? "karte-zeichen-nacht.png" : "karte-zeichen.png"));
        window.Close();
    }

    [AvaloniaFact]
    public void A_sign_with_a_direction_turns_with_the_map_and_the_others_stay_upright()
    {
        var (window, view, vm, session) = Show();
        using var map = vm;
        PlaceTheLage(session);
        session.AddMapSign("wetter-windig", "Windig", new GeoPoint(48.1788, 11.2548));
        session.ChangeMapSign(session.Incident.MapSigns[^1].Id, turnBy: 90);
        session.AddMapSign("einsatztaktik-angreifen", "Einsatztaktik: Angreifen", new GeoPoint(48.1781, 11.2566));
        vm.Map.ChangeViewCommand.Execute(new MapViewChange(Marktplatz, 17, 45));
        Dispatcher.UIThread.RunJobs();

        Assert.All(Placed(view), s => Assert.Equal(45, s.MapRotation, precision: 0));
        using var frame = window.CaptureRenderedFrame() ?? throw new InvalidOperationException("No frame.");
        frame.SavePng(Path.Join(Shots(), "karte-zeichen-gedreht.png"));
        window.Close();
    }

    [AvaloniaFact]
    public void A_road_sign_is_drawn_turned_with_the_map_and_a_danger_sign_upright()
    {
        Assert.NotEqual(Pixels("einbahnstrasse", 0, 0), Pixels("einbahnstrasse", 0, 45));
        Assert.Equal(Pixels("einbahnstrasse", 45, 0), Pixels("einbahnstrasse", 0, 45));
        Assert.Equal(Pixels("gefahr", 0, 0), Pixels("gefahr", 0, 45));
    }

    [AvaloniaFact]
    public void The_sign_for_a_Bereitstellungsraum_asks_which_one()
    {
        var (window, view, vm, session) = Show();
        using var map = vm;
        session.AddCommandNode(CommandNodeKind.Bereitstellung, "BR Nord");
        session.AddCommandNode(CommandNodeKind.Bereitstellung, "BR Süd");
        vm.PlaceSignCommand.Execute(vm.Favourites[0]);
        Dispatcher.UIThread.RunJobs();

        Assert.True(Named<Border>(view, "BereitstellungChoice").IsEffectivelyVisible);
        using var frame = window.CaptureRenderedFrame() ?? throw new InvalidOperationException("No frame.");
        frame.SavePng(Path.Join(Shots(), "karte-zeichen-bereitstellung.png"));
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void On_a_phone_the_favourites_start_folded_and_leave_the_units_their_room(bool unfolded)
    {
        var (window, view, vm, session) = Show(narrow: true);
        using var map = vm;
        session.AddForceUnit("FF Musterstadt", 9, "Florian Musterstadt 40/1", "Im Einsatz", officerCount: 1, vehicleType: "HLF");
        vm.IsNarrow = true;
        Assert.False(vm.IsSignsExpanded);
        if (unfolded)
        {
            vm.ToggleSignsCommand.Execute(null);
        }

        Dispatcher.UIThread.RunJobs();

        var units = view.GetVisualDescendants().OfType<ItemsControl>().Single(i => i.Name == "UnitList").FindAncestorOfType<ScrollViewer>();
        Assert.NotNull(units);
        using var frame = window.CaptureRenderedFrame() ?? throw new InvalidOperationException("No frame.");
        frame.SavePng(Path.Join(Shots(), unfolded ? "karte-zeichen-telefon-offen.png" : "karte-zeichen-telefon.png"));

        // The list keeps its full height; the panel around it scrolls.
        Assert.True(units.Bounds.Height >= 24 && units.Bounds.Height >= units.Extent.Height - 1, $"unit list {units.Bounds.Height} px tall");
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_picker_shows_the_signs_with_name_and_star_and_builds_only_the_rows_near_the_view(bool phone)
    {
        var (window, root, picker) = ShowPicker(phone);

        // Building all of them froze a tablet for 14 seconds.
        Assert.InRange(Tiles(root).Count, 4, SignCatalogue.All.Count / 2);
        Assert.Equal(SignCatalogue.All.Take(Tiles(root).Count), Tiles(root));
        Assert.NotEqual(phone, Named<ListBox>(root, "CategoryList").IsVisible);
        Assert.Equal(phone, Named<ComboBox>(root, "CategoryPicker").IsVisible);

        // Without a pointer to hover with, the meaning is written under the name.
        picker.Query = "befahrbar";
        Dispatcher.UIThread.RunJobs();
        var meaning = root.GetVisualDescendants().OfType<TextBlock>()
            .First(t => t.Classes.Contains("sign-meaning") && t.Text == "Für Einsatzkräfte befahrbar");
        Assert.Equal(phone, meaning.IsVisible);
        picker.Query = string.Empty;
        Dispatcher.UIThread.RunJobs();

        using var frame = window.CaptureRenderedFrame() ?? throw new InvalidOperationException("No frame.");
        frame.SavePng(Path.Join(Shots(), phone ? "zeichen-auswahl-telefon.png" : "zeichen-auswahl.png"));
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Scrolling_the_picker_to_the_end_shows_the_last_sign_and_a_group_shows_its_own(bool phone)
    {
        var (window, root, picker) = ShowPicker(phone);
        var scroll = Named<ScrollViewer>(root, "SignTilesScroll");

        // The rows not built yet have an estimated height, so the end moves until it is reached.
        for (var i = 0; i < 20 && !Tiles(root).Contains(SignCatalogue.All[^1]); i++)
        {
            scroll.ScrollToEnd();
            Dispatcher.UIThread.RunJobs();
        }

        Assert.Contains(SignCatalogue.All[^1], Tiles(root));

        picker.SelectedCategory = picker.Categories.Single(c => c.Category == SignCategory.Wasserrettung);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(SignCatalogue.All.Where(s => s.Category == SignCategory.Wasserrettung), Tiles(root));
        window.Close();
    }

    [AvaloniaFact]
    public void No_row_of_the_picker_is_wider_than_the_picker_at_any_narrow_width()
    {
        var (window, root, _) = ShowPicker(phone: true);
        var scroll = Named<ScrollViewer>(root, "SignTilesScroll");

        // The widths around the one where a third tile starts to fit.
        for (var width = 460; width <= 620; width += 10)
        {
            window.Width = width;
            Dispatcher.UIThread.RunJobs();
            var right = root.GetVisualDescendants().OfType<Panel>()
                .Where(p => p.Classes.Contains("sign-tile") && p.IsEffectivelyVisible)
                .Max(p => p.TranslatePoint(new Point(p.Bounds.Width, 0), scroll)?.X ?? 0);
            Assert.True(right <= scroll.Bounds.Width + 0.5, $"Window {width}: tiles end at {right} of {scroll.Bounds.Width}.");
        }

        window.Close();
    }

    [AvaloniaFact]
    public void Tab_walks_through_the_signs_in_order_also_into_rows_not_built_yet()
    {
        var (window, root, _) = ShowPicker(phone: false);
        root.GetVisualDescendants().OfType<Button>().First(b => b.Classes.Contains("sign-choice")).Focus();
        const int signs = 40;
        Assert.True(Tiles(root).Count < SignCatalogue.All.Count);

        var walked = new List<string>();
        for (var i = 0; i < signs * 2; i++)
        {
            var focused = Assert.IsAssignableFrom<Button>(window.FocusManager?.GetFocusedElement());
            if (focused.Classes.Contains("sign-choice"))
            {
                walked.Add(Assert.IsType<SignTile>(focused.DataContext).Definition.Key);
            }

            window.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
        }

        Assert.Equal(SignCatalogue.All.Take(signs).Select(s => s.Key), walked);
        window.Close();
    }

    private static (Window Window, Panel Root, SignPickerViewModel Picker) ShowPicker(bool phone)
    {
        var picker = new SignPickerViewModel(new SignFavourites(), _ => { });
        var root = new Panel { Name = "WorkspaceRoot", Children = { new SignPickerView { DataContext = picker } } };
        root.Classes.Set("narrow", phone);
        root.Classes.Set("touch", phone);
        var window = new Window { Content = root, Width = phone ? 412 : 1280, Height = phone ? 900 : 800 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (window, root, picker);
    }

    // The signs built in the picker, in the order of the catalogue: the panel does not keep its rows in theirs.
    private static List<SignDefinition> Tiles(Visual root) =>
        root.GetVisualDescendants().OfType<MapSignControl>().Where(s => s.IsEffectivelyVisible).Select(s => s.Definition)
            .OfType<SignDefinition>().OrderBy(s => SignCatalogue.All.ToList().IndexOf(s)).ToList();

    private static void PlaceTheLage(LocalIncidentSession session)
    {
        session.AddMapSign("ueberschwemmtes-gebiet", "Überschwemmtes Gebiet", new GeoPoint(48.1770, 11.2530));
        session.AddMapSign("hubschrauberlandezone", "Hubschrauberlandezone", new GeoPoint(48.1797, 11.2585));
        session.AddMapSign("gefahr-elektrische-energie", "Gefahr durch elektrische Energie", new GeoPoint(48.1790, 11.2572));
        session.ChangeMapSign(session.Incident.MapSigns[^1].Id, isAcute: true);
        session.AddMapSign("gefaehrliche-stoffe", "Gefährliche Stoffe", new GeoPoint(48.1777, 11.2578));
        session.ChangeMapSign(session.Incident.MapSigns[^1].Id, isSuspected: true, isAcute: true);
        session.AddMapSign("vollbrand", "Vollbrand", new GeoPoint(48.1777, 11.2562));
        session.AddMapSign("teilzerstoert", "Teilzerstört", new GeoPoint(48.1779, 11.2538));
        session.AddMapSign("gesperrt", "Gesperrt", new GeoPoint(48.1771, 11.2555));
        session.AddMapSign("einbahnstrasse", "Einbahnstraßenregelung", new GeoPoint(48.1785, 11.2570));
        session.ChangeMapSign(session.Incident.MapSigns[^1].Id, turnBy: 90);
        session.AddMapSign("gibt-es-noch-nicht", "Neues Zeichen", new GeoPoint(48.1793, 11.2540));
    }

    private static List<MapSignControl> Placed(LagekarteView view) =>
        Named<ItemsControl>(view, "PlacedSigns").GetVisualDescendants().OfType<MapSignControl>().ToList();

    private static T Named<T>(Visual root, string name)
        where T : Control => root.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

    private static Point Middle(LagekarteView view, MapSignControl sign) =>
        sign.TranslatePoint(new Point(sign.Bounds.Width / 2, sign.Bounds.Height / 2), view) ?? default;

    private static byte[] Pixels(string key, double rotation, double mapRotation)
    {
        const int size = 128;
        var sign = new MapSignControl { Definition = SignCatalogue.Find(key), SymbolSize = size, Rotation = rotation, MapRotation = mapRotation };
        var window = new Window { Content = sign, Background = Brushes.Gray, Width = size, Height = size };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        using var frame = window.CaptureRenderedFrame() ?? throw new InvalidOperationException("No frame.");
        using var buffer = frame.Lock();
        var pixels = new byte[buffer.RowBytes * buffer.Size.Height];
        Marshal.Copy(buffer.Address, pixels, 0, pixels.Length);
        window.Close();
        return pixels;
    }

    private static string Shots()
    {
        var dir = Path.Join(AppContext.BaseDirectory, "screenshots");
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static LocalIncidentSession NewSession() => TestSession.StartNew(
        new FakeStore(),
        new FixedClock(),
        new SessionOperator(AnonymizedExampleData.OperatorSurname, "FFB 12/1"),
        "/x.lagebuch",
        Array.Empty<(string, bool)>(),
        Array.Empty<(string, bool)>());

    private (Window Window, LagekarteView View, LagekarteViewModel Vm, LocalIncidentSession Session) Show(bool narrow = false)
    {
        var root = Path.Join(_dir, "regions");
        FictionalRegionPack.Install(root);
        var session = NewSession();
        var vm = new LagekarteViewModel(session, () => { }, new RegionPackLibrary(_http, root), clock: new FixedClock());
        vm.Map.ChangeViewCommand.Execute(new MapViewChange(Marktplatz, 16));
        var view = new LagekarteView { DataContext = vm };
        var workspace = new Panel { Name = "WorkspaceRoot", Children = { view } };
        workspace.Classes.Set("narrow", narrow);
        var window = new Window { Content = workspace, Width = narrow ? 412 : 1280, Height = narrow ? 900 : 800 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (window, view, vm, session);
    }
}
