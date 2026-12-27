using LageBuch.AppLogic.Services.Map.Signs;

namespace LageBuch.AppLogic.ViewModels;

/// <summary>A group in the picker's list: the Favoriten, all signs, or one <see cref="SignCategory"/>.</summary>
public sealed record SignPickerCategory(string Label, int Count, SignCategory? Category = null, bool IsFavourites = false)
{
    public string AutomationName => $"{Label}, {Count} Zeichen";
}
