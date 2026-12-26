using LageBuch.AppLogic.Services;

namespace LageBuch.AppLogic.Tests;

// DARSTELLUNG in ÜBER: a device-local choice, kept like the alarm mute.
public class ThemeSettingTests : IDisposable
{
    private readonly string _path = Path.Join(Path.GetTempPath(), $"theme-{Guid.NewGuid():N}.json");

    public void Dispose()
    {
        File.Delete(_path);
        File.Delete(_path + ".tmp");
        GC.SuppressFinalize(this);
    }

    [Fact]
    public void A_device_without_a_choice_is_dark()
    {
        Assert.Equal(AppTheme.Dark, new ThemeSetting().Theme);
        Assert.Equal(AppTheme.Dark, new ThemeSetting(_path).Theme);
    }

    [Theory]
    [InlineData(AppTheme.Light)]
    [InlineData(AppTheme.System)]
    public void The_choice_is_read_back_on_the_next_start(AppTheme theme)
    {
        new ThemeSetting(_path).Set(theme);

        Assert.Equal(theme, new ThemeSetting(_path).Theme);
    }

    // A colour choice must never keep the app from starting.
    [Fact]
    public void A_file_that_cannot_be_read_is_dark()
    {
        new ThemeSetting(_path).Set(AppTheme.Light);
        using var held = new FileStream(_path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        Assert.Equal(AppTheme.Dark, new ThemeSetting(_path).Theme);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("\"Sepia\"")]
    [InlineData("7")]
    public void A_file_that_makes_no_sense_reads_as_dark(string content)
    {
        File.WriteAllText(_path, content);

        Assert.Equal(AppTheme.Dark, new ThemeSetting(_path).Theme);
    }

    [Fact]
    public void Only_a_new_choice_is_announced()
    {
        var setting = new ThemeSetting();
        var changes = 0;
        setting.Changed += (_, _) => changes++;

        setting.Set(AppTheme.Dark);
        setting.Set(AppTheme.Light);
        setting.Set(AppTheme.Light);

        Assert.Equal(1, changes);
    }
}
