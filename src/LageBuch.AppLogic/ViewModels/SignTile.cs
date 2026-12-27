using CommunityToolkit.Mvvm.ComponentModel;
using LageBuch.AppLogic.Services.Map.Signs;

namespace LageBuch.AppLogic.ViewModels;

/// <summary>A taktisches Zeichen to choose, among the favourites beside the map or in the picker.</summary>
public sealed partial class SignTile : ObservableObject
{
    public SignTile(SignDefinition definition, bool isFavourite)
    {
        ArgumentNullException.ThrowIfNull(definition);
        Definition = definition;
        _isFavourite = isFavourite;
    }

    public SignDefinition Definition { get; }

    public string Name => Definition.Name;

    public string? Meaning => Definition.Meaning;

    public bool HasMeaning => Meaning is not null;

    public string PlaceLabel => $"{Definition.Description}, auf Karte setzen";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StarLabel))]
    [NotifyPropertyChangedFor(nameof(StarTip))]
    private bool _isFavourite;

    public string StarTip => IsFavourite ? "Aus den Favoriten nehmen" : "Zu den Favoriten";

    public string StarLabel => $"{Name}: {StarTip}";
}
