namespace LageBuch.AppLogic.Services.Map.Signs;

/// <summary>
/// The groups of the picker, in its order. They follow the chapters of the Empfehlungen; a chapter
/// joins them with its first sign.
/// </summary>
public enum SignCategory
{
    Grundzeichen,
    Massnahmen,
    Richtungen,
    GefahrenUndSchaeden,
    Fuehrung,
    SanitaetUndBetreuung,
    Versorgung,
    Wasserrettung,
    Bauwerksschaeden,
    Deichverteidigung,
    Vegetationsbrand,
    Sonstige,
}
