using LageBuch.AppLogic.Services.Map.Signs;

namespace LageBuch.AppLogic.Tests;

public sealed class SignFavouritesTests : IDisposable
{
    private readonly string _path = Path.Join(Path.GetTempPath(), $"sign-favourites-{Guid.NewGuid():N}.json");

    public void Dispose()
    {
        File.Delete(_path);
        File.Delete(_path + ".tmp");
    }

    [Fact]
    public void A_device_without_the_file_starts_with_the_default_favourites()
    {
        Assert.Equal(SignCatalogue.DefaultFavourites, new SignFavourites(_path).Signs.Select(s => s.Key));
    }

    [Fact]
    public void An_added_and_a_removed_favourite_are_kept_for_the_next_start()
    {
        var favourites = new SignFavourites(_path);
        favourites.Toggle("gefahr");
        favourites.Toggle("vollbrand");
        favourites.Toggle("gefahr");

        var restarted = new SignFavourites(_path);

        Assert.False(restarted.Contains("vollbrand"));
        Assert.Equal("gefahr", restarted.Signs[^1].Key);
        Assert.Equal(22, restarted.Signs.Count);
    }

    [Fact]
    public void Favourites_all_taken_out_stay_out()
    {
        var favourites = new SignFavourites(_path);
        foreach (var key in SignCatalogue.DefaultFavourites)
        {
            favourites.Toggle(key);
        }

        Assert.Empty(new SignFavourites(_path).Signs);
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("null")]
    public void A_corrupt_file_reads_as_the_defaults(string content)
    {
        File.WriteAllText(_path, content);

        Assert.Equal(23, new SignFavourites(_path).Signs.Count);
    }

    [Fact]
    public void A_key_of_a_later_release_is_not_shown_but_kept()
    {
        File.WriteAllText(_path, """["gefahr", "gibt-es-noch-nicht", null, "gefahr"]""");
        var favourites = new SignFavourites(_path);
        Assert.Equal("gefahr", Assert.Single(favourites.Signs).Key);

        favourites.Toggle("vollbrand");

        Assert.Equal("""["gefahr","gibt-es-noch-nicht","vollbrand"]""", File.ReadAllText(_path));
    }

    [Fact]
    public void A_favourite_that_cannot_be_saved_changes_nothing()
    {
        var favourites = new SignFavourites(Path.Join(_path, "no-such-folder", "favourites.json"));
        var raised = 0;
        favourites.Changed += (_, _) => raised++;

        Assert.ThrowsAny<IOException>(() => favourites.Toggle("gefahr"));

        Assert.True(favourites.Contains("gefahr"));
        Assert.Equal(0, raised);
    }
}
