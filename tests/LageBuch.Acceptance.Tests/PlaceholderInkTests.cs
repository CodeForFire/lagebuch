using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace LageBuch.Acceptance.Tests;

// An example text ("z. B. HLF") was styled through a template part Avalonia 12 no longer has, so it
// kept Fluent's half-transparent ink and nobody noticed.
public class PlaceholderInkTests
{
    // The composite fields hand their own colour down to the TextBox inside them.
    public static TheoryData<string> Fields => [nameof(TextBox), nameof(AutoCompleteBox), nameof(NumericUpDown), nameof(ComboBox)];

    [AvaloniaTheory]
    [MemberData(nameof(Fields))]
    public void An_example_text_is_drawn_in_the_full_muted_ink(string field)
    {
        const string text = "z. B. HLF";
        Control box = field switch
        {
            nameof(TextBox) => new TextBox { PlaceholderText = text },
            nameof(AutoCompleteBox) => new AutoCompleteBox { PlaceholderText = text },
            nameof(NumericUpDown) => new NumericUpDown { PlaceholderText = text },
            _ => new ComboBox { PlaceholderText = text },
        };
        var window = new Window { Content = box, Width = 300, Height = 100 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var example = box.GetVisualDescendants().OfType<TextBlock>().First(t => t.Text == text);
        var muted = Assert.IsAssignableFrom<ISolidColorBrush>(box.FindResource(box.ActualThemeVariant, "TextMutedBrush"));

        Assert.Equal(1, example.Opacity, precision: 2);
        Assert.Equal(muted.Color, Assert.IsAssignableFrom<ISolidColorBrush>(example.Foreground).Color);
        Assert.Equal(byte.MaxValue, muted.Color.A);
    }
}
