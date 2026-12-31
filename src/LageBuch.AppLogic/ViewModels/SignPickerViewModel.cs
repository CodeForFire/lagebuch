using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LageBuch.AppLogic.Services.Map.Signs;

namespace LageBuch.AppLogic.ViewModels;

/// <summary>
/// ALLE ZEICHEN (#1079): the whole set by group and search, over the Lagekarte. Choosing a sign
/// closes it and the next tap on the map places the sign; the star keeps one beside the map.
/// </summary>
public sealed partial class SignPickerViewModel : ObservableObject
{
    private readonly SignFavourites _favourites;
    private readonly Action<SignDefinition> _pick;
    private bool _updating;

    // The group a search was started from, which an emptied search goes back to.
    private SignPickerCategory? _searchedFrom;

    public SignPickerViewModel(SignFavourites favourites, Action<SignDefinition> pick)
    {
        ArgumentNullException.ThrowIfNull(favourites);
        ArgumentNullException.ThrowIfNull(pick);
        _favourites = favourites;
        _pick = pick;
        Categories = new ObservableCollection<SignPickerCategory>(BuildCategories());
        _selectedCategory = Categories.First(c => c is { Category: null, IsFavourites: false });
        ShowSigns();
    }

    public event EventHandler? Closed;

    public ObservableCollection<SignPickerCategory> Categories { get; }

    /// <summary>The signs of the open group or the search, replaced as a whole.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EmptyHint))]
    private IReadOnlyList<SignTile> _signs = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Heading))]
    private SignPickerCategory? _selectedCategory;

    /// <summary>Searches the whole set, whatever group is open: who types a word wants the sign, not the group.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Heading))]
    private string _query = string.Empty;

    /// <summary>Why a star could not be kept, in German.</summary>
    [ObservableProperty]
    private string? _error;

    public string Heading => IsSearching ? "Suchergebnis" : SelectedCategory?.Label ?? string.Empty;

    /// <summary>Said in place of the signs when there are none.</summary>
    public string? EmptyHint =>
        Signs.Count > 0 ? null
        : IsSearching ? "Kein Zeichen gefunden."
        : "Noch keine Favoriten. Der Stern an einem Zeichen legt es hierher.";

    private bool IsSearching => !string.IsNullOrWhiteSpace(Query);

    partial void OnQueryChanged(string value)
    {
        // No group is selected during a search, so that a tap on any of them, also the last one, ends it.
        _updating = true;
        if (IsSearching)
        {
            _searchedFrom = SelectedCategory ?? _searchedFrom;
            SelectedCategory = null;
        }
        else
        {
            SelectedCategory ??= _searchedFrom is { IsFavourites: true } ? Categories[0] : _searchedFrom;
        }

        _updating = false;
        ShowSigns();
    }

    partial void OnSelectedCategoryChanged(SignPickerCategory? value)
    {
        // The list box reports no selection while its items are replaced; that is not a choice.
        if (_updating || value is null)
        {
            return;
        }

        // Opening a group ends a search, or tapping one would seem to do nothing.
        Query = string.Empty;
        ShowSigns();
    }

    [RelayCommand]
    private void Pick(SignTile? tile)
    {
        if (tile is not null)
        {
            Close();
            _pick(tile.Definition);
        }
    }

    [RelayCommand]
    private void ToggleFavourite(SignTile? tile)
    {
        if (tile is null)
        {
            return;
        }

        Error = null;
        try
        {
            _favourites.Toggle(tile.Definition.Key);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Error = $"Favorit nicht gespeichert: {ex.Message}";
            return;
        }

        // The tile stays where it is, also among the Favoriten: a slip is undone by a second tap.
        tile.IsFavourite = _favourites.Contains(tile.Definition.Key);
        UpdateFavouriteCount();
    }

    [RelayCommand]
    private void Close() => Closed?.Invoke(this, EventArgs.Empty);

    private void ShowSigns()
    {
        IReadOnlyList<SignDefinition> signs = IsSearching ? SignCatalogue.Search(Query)
            : SelectedCategory is { IsFavourites: true } ? _favourites.Signs
            : SelectedCategory?.Category is { } category ? SignCatalogue.All.Where(s => s.Category == category).ToList()
            : SignCatalogue.All;
        Signs = signs.Select(s => new SignTile(s, _favourites.Contains(s.Key))).ToList();
    }

    private void UpdateFavouriteCount()
    {
        var wasSelected = SelectedCategory is { IsFavourites: true };
        _updating = true;
        Categories[0] = Favourites();
        if (wasSelected)
        {
            SelectedCategory = Categories[0];
        }

        _updating = false;
    }

    private SignPickerCategory Favourites() => new("Favoriten", _favourites.Signs.Count, IsFavourites: true);

    private IEnumerable<SignPickerCategory> BuildCategories() =>
    [
        Favourites(),
        new("Alle", SignCatalogue.All.Count),
        .. SignCatalogue.All
            .GroupBy(s => s.Category)
            .OrderBy(g => g.Key)
            .Select(g => new SignPickerCategory(SignCatalogue.Label(g.Key), g.Count(), g.Key)),
    ];
}
