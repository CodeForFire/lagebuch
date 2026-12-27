using LageBuch.AppLogic.Services.Map.Signs;
using LageBuch.Domain;
using LageBuch.Domain.Map;

namespace LageBuch.AppLogic.ViewModels;

/// <summary>What the Lagekarte says about a placed taktisches Zeichen: its tooltip, and its card after a tap.</summary>
public sealed class SignCard
{
    private readonly MapSign _sign;

    public SignCard(MapSign sign)
    {
        ArgumentNullException.ThrowIfNull(sign);
        _sign = sign;
        Definition = SignCatalogue.Find(sign.Key);
    }

    /// <summary>The card as it reads once a change of the marks has arrived.</summary>
    internal SignCard Marked(bool? isSuspected, bool? isAcute) => new(_sign.With(isSuspected, isAcute, null));

    public Guid SignId => _sign.Id;

    /// <summary>How the sign is drawn; null when only another release knows it.</summary>
    public SignDefinition? Definition { get; }

    /// <summary>The name it was placed under, whatever this release calls the sign.</summary>
    public string Name => _sign.Name;

    public bool IsSuspected => _sign.IsSuspected;

    public bool IsAcute => _sign.IsAcute;

    public int Rotation => _sign.Rotation;

    public bool IsRotatable => Definition is { IsRotatable: true };

    public bool TakesHints => Definition is not { TakesHints: false };

    /// <summary>"Für Einsatzkräfte befahrbar · Vermutung · gesetzt 27.12. 14:32".</summary>
    public string Detail => string.Join(
        " · ",
        new[]
        {
            Definition is null ? "Zeichen in dieser Version nicht bekannt" : Definition.Meaning,
            IsSuspected ? "Vermutung" : null,
            IsAcute ? "akute Situation" : null,
            $"gesetzt {Formatting.DayAndTime(_sign.PlacedAt)}",
        }.OfType<string>());

    public string AutomationName => $"{Name}: {Detail}";
}
