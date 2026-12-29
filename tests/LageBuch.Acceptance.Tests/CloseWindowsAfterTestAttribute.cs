using System.Reflection;
using Avalonia.Controls;
using Xunit.v3;

[assembly: LageBuch.Acceptance.Tests.CloseWindowsAfterTest]

namespace LageBuch.Acceptance.Tests;

/// <summary>
/// Closes the windows a test left open. Every test gets an <see cref="Avalonia.Application"/> of its
/// own, and Avalonia's text input keeps the last focused control reachable from a static event for as
/// long as the process lives. A window left open therefore kept its whole app in memory, and the run
/// grew to 14 GB on a CI runner with 16.
/// </summary>
[AttributeUsage(AttributeTargets.Assembly)]
internal sealed class CloseWindowsAfterTestAttribute : BeforeAfterTestAttribute
{
    // Per thread: a plain [Fact] runs beside the UI tests and must not touch their windows.
    [ThreadStatic]
    private static List<Window>? _open;

    static CloseWindowsAfterTestAttribute() =>
        Window.WindowOpenedEvent.AddClassHandler<Window>((window, _) => (_open ??= []).Add(window));

    public override void After(MethodInfo methodUnderTest, IXunitTest test) => CloseOpenWindows();

    private static void CloseOpenWindows()
    {
        if (_open is not { } windows)
        {
            return;
        }

        _open = null;
        foreach (var window in windows)
        {
            window.Close();
        }
    }
}
