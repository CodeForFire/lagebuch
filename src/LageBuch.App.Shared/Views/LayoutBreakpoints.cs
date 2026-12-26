using Avalonia;
using LageBuch.App.Shared.Theme;

namespace LageBuch.App.Shared.Views;

/// <summary>
/// The one width at which this app stops being a desktop layout and becomes a phone one.
/// </summary>
/// <remarks>
/// The number is repeated as a literal in the views' <c>ContainerQuery</c> strings, because a
/// query is parsed from text and cannot read a constant. This class is what the code-behind
/// forwarders use, so the two halves of the same decision at least share one declared value to
/// point at; changing the breakpoint means changing this and grepping for <c>max-width:640</c>.
/// <para>
/// 640 is not a device width. It is the width the workspace header already chose when it started
/// dropping its tile labels (#485). A phone at 411dp in portrait sits below it, but the same phone
/// in landscape is 870–915dp wide and sits above it, alongside a tablet in portrait. Deliberately
/// not <c>OnFormFactor</c>: that resolves by device type at startup, so an Android
/// <em>tablet</em> — the form factor this app is actually built for — would get the phone layout.
/// </para>
/// <para>
/// The command bar in <c>MainView</c> does not fold here. Its contents need about 1017dp, so it
/// sheds in two stages, at widths of its own taken from what it measures: the brand descriptor
/// at 1040, the actions into MEHR at 880 (#648). <c>CommandBarReachabilityTests</c> sweeps every
/// width, so a button that outgrows those numbers fails the build instead of a tablet.
/// </para>
/// </remarks>
internal static class LayoutBreakpoints
{
    /// <summary>At or below this width, lay out for a phone.</summary>
    internal const double Narrow = 640;

    /// <summary>
    /// The same decision when the device's font size is turned up (#1060). The rows, grids and forms
    /// of the wide layout are budgeted for the brand's sizes and have nothing to give, so larger
    /// text takes the phone's cards and stacked forms up to here, measured in widths of its text.
    /// </summary>
    internal const double NarrowForLargeText = 1000;

    /// <summary>Above this scale the text counts as large.</summary>
    internal const double LargeTextScale = 1.1;

    /// <summary>Whether the device's font size is turned up.</summary>
    internal static bool IsLargeText => FontScale > LargeTextScale;

    private static double FontScale =>
        Application.Current?.Resources.TryGetValue(TypeScale.ScaleKey, out var scale) == true && scale is double value ? value : 1.0;

    /// <summary>Whether a view this wide lays out for a phone, at the device's font size.</summary>
    internal static bool IsNarrow(double width) =>
        width <= Narrow || (IsLargeText && width / FontScale <= NarrowForLargeText);
}
