using LageBuch.AppLogic.Services.Map.Signs;
using LageBuch.AppLogic.ViewModels;

namespace LageBuch.AppLogic.Tests;

public class SignPickerViewModelTests
{
    [Fact]
    public void It_opens_on_all_signs_and_counts_every_group()
    {
        var (vm, _, _) = Open();

        Assert.Equal(SignCatalogue.All.Count, vm.Signs.Count);
        Assert.Equal("Alle", vm.Heading);
        Assert.Equal(
            [
                "Favoriten",
                "Alle",
                "Grundzeichen",
                "Maßnahmen",
                "Richtungen und Bewegungen",
                "Gefahren und Schäden",
                "Führung",
                "Sanität und Betreuung",
                "Versorgung",
                "Wasserrettung",
                "Bauwerksschäden",
                "Deichverteidigung",
                "Vegetationsbrand",
                "Sonstige",
            ],
            vm.Categories.Select(c => c.Label));
        Assert.Equal(SignCatalogue.All.Count, vm.Categories.Where(c => c.Category is not null).Sum(c => c.Count));
        Assert.Null(vm.EmptyHint);
    }

    [Fact]
    public void Every_sign_is_listed_under_its_group()
    {
        var (vm, _, _) = Open();
        var seen = new List<string>();
        foreach (var category in vm.Categories.Where(c => c.Category is not null).ToList())
        {
            vm.SelectedCategory = category;
            Assert.Equal(category.Count, vm.Signs.Count);
            seen.AddRange(vm.Signs.Select(s => s.Definition.Key));
        }

        Assert.Equal(SignCatalogue.All.Select(s => s.Key).Order(StringComparer.Ordinal), seen.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void A_search_looks_through_every_group_and_opening_one_ends_it()
    {
        var (vm, _, _) = Open();
        vm.SelectedCategory = vm.Categories.Single(c => c.Label == "Führung");

        vm.Query = "vollbrand";
        Assert.Equal("Suchergebnis", vm.Heading);
        Assert.Equal("Vollbrand", Assert.Single(vm.Signs).Name);

        vm.SelectedCategory = vm.Categories.Single(c => c.Label == "Grundzeichen");
        Assert.Equal(string.Empty, vm.Query);
        Assert.Equal(vm.SelectedCategory.Count, vm.Signs.Count);
    }

    [Fact]
    public void The_group_a_search_was_started_from_ends_it_too()
    {
        var (vm, _, _) = Open();
        var all = vm.SelectedCategory;

        vm.Query = "brand";
        Assert.Null(vm.SelectedCategory);
        vm.SelectedCategory = all;

        Assert.Equal((string.Empty, "Alle", SignCatalogue.All.Count), (vm.Query, vm.Heading, vm.Signs.Count));
    }

    [Fact]
    public void An_emptied_search_goes_back_to_the_group_it_was_started_from()
    {
        var (vm, _, _) = Open();
        vm.SelectedCategory = vm.Categories[0];

        vm.Query = "brand";
        vm.Query = "brandx";
        vm.ToggleFavouriteCommand.Execute(new SignTile(SignCatalogue.All.Single(s => s.Key == "gefahr"), isFavourite: true));
        vm.Query = string.Empty;

        Assert.Same(vm.Categories[0], vm.SelectedCategory);
        Assert.Equal(22, vm.Signs.Count);
    }

    [Fact]
    public void An_emptied_search_goes_back_to_a_group_other_than_the_favourites()
    {
        var (vm, _, _) = Open();
        var fuehrung = vm.Categories.Single(c => c.Label == "Führung");
        vm.SelectedCategory = fuehrung;

        vm.Query = "brand";
        vm.Query = string.Empty;

        Assert.Same(fuehrung, vm.SelectedCategory);
        Assert.Equal(fuehrung.Count, vm.Signs.Count);
    }

    [Fact]
    public void A_group_can_be_opened_after_a_star_was_set()
    {
        var (vm, _, _) = Open();
        vm.ToggleFavouriteCommand.Execute(vm.Signs[0]);

        vm.SelectedCategory = vm.Categories.Single(c => c.Label == "Führung");

        Assert.Equal(vm.SelectedCategory.Count, vm.Signs.Count);
    }

    [Fact]
    public void The_hint_for_no_hit_is_announced()
    {
        var (vm, _, _) = Open();
        var raised = new List<string?>();
        vm.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        vm.Query = "gibtesnicht";

        Assert.Contains(nameof(vm.EmptyHint), raised);
    }

    [Fact]
    public void A_search_without_a_hit_says_so()
    {
        var (vm, _, _) = Open();

        vm.Query = "gibtesnicht";

        Assert.Equal("Kein Zeichen gefunden.", vm.EmptyHint);
    }

    [Fact]
    public void The_star_takes_a_sign_out_of_the_favourites_and_puts_it_back()
    {
        var (vm, favourites, _) = Open();
        var tile = vm.Signs.Single(s => s.Definition.Key == "gefahr");
        Assert.Equal("Gefahr: Aus den Favoriten nehmen", tile.StarLabel);

        vm.ToggleFavouriteCommand.Execute(tile);
        Assert.False(tile.IsFavourite);
        Assert.Equal("Gefahr: Zu den Favoriten", tile.StarLabel);
        Assert.False(favourites.Contains("gefahr"));
        Assert.Equal(22, vm.Categories[0].Count);

        vm.ToggleFavouriteCommand.Execute(tile);
        Assert.True(favourites.Contains("gefahr"));
        Assert.Equal(23, vm.Categories[0].Count);
    }

    [Fact]
    public void A_star_taken_away_among_the_favourites_leaves_the_tile_for_a_second_thought()
    {
        var (vm, _, _) = Open();
        vm.SelectedCategory = vm.Categories[0];

        vm.ToggleFavouriteCommand.Execute(vm.Signs[0]);

        Assert.Equal(23, vm.Signs.Count);
        Assert.False(vm.Signs[0].IsFavourite);
        Assert.Same(vm.Categories[0], vm.SelectedCategory);
    }

    [Fact]
    public void Favourites_without_a_sign_say_how_to_add_one()
    {
        var (vm, favourites, _) = Open();
        foreach (var key in SignCatalogue.DefaultFavourites)
        {
            favourites.Toggle(key);
        }

        vm.SelectedCategory = vm.Categories[0];

        Assert.Equal("Noch keine Favoriten. Der Stern an einem Zeichen legt es hierher.", vm.EmptyHint);
    }

    [Fact]
    public void A_star_that_cannot_be_saved_says_so_and_stays()
    {
        var favourites = new SignFavourites(Path.Join(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "favourites.json"));
        var vm = new SignPickerViewModel(favourites, _ => { });

        var gefahr = vm.Signs.Single(s => s.Definition.Key == "gefahr");
        vm.ToggleFavouriteCommand.Execute(gefahr);

        Assert.StartsWith("Favorit nicht gespeichert: ", vm.Error, StringComparison.Ordinal);
        Assert.True(gefahr.IsFavourite);
    }

    [Fact]
    public void Choosing_a_sign_closes_the_picker_and_hands_the_sign_over()
    {
        var (vm, _, picked) = Open();
        var closed = 0;
        vm.Closed += (_, _) => closed++;

        vm.PickCommand.Execute(vm.Signs[0]);

        Assert.Equal(1, closed);
        Assert.Equal([vm.Signs[0].Definition], picked);
    }

    private static (SignPickerViewModel Vm, SignFavourites Favourites, List<SignDefinition> Picked) Open()
    {
        var favourites = new SignFavourites();
        var picked = new List<SignDefinition>();
        return (new SignPickerViewModel(favourites, picked.Add), favourites, picked);
    }
}
