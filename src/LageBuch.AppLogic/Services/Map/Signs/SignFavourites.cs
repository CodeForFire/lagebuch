namespace LageBuch.AppLogic.Services.Map.Signs;

/// <summary>
/// The taktische Zeichen kept at hand beside the Lagekarte (#1079). They belong to this device, not
/// to an Einsatz, the way <see cref="MapNightMode"/> does: a small JSON file with the keys, never in
/// the incident file and never on the wire.
/// <para>
/// A missing or corrupt file reads as <see cref="SignCatalogue.DefaultFavourites"/>. A key this build
/// does not know is kept, so going back to an older release does not lose it.
/// </para>
/// </summary>
public sealed class SignFavourites
{
    private readonly JsonFileStore<List<string?>>? _file;
    private List<string> _keys = [.. SignCatalogue.DefaultFavourites];

    /// <param name="path">The file to keep the favourites in, or <see langword="null"/> to keep them
    /// in memory only, for a host without app storage.</param>
    public SignFavourites(string? path = null)
    {
        if (path is not null)
        {
            _file = new JsonFileStore<List<string?>>(path);
            if (_file.TryRead(out var stored))
            {
                _keys = stored.OfType<string>().Distinct(StringComparer.Ordinal).ToList();
            }
        }
    }

    /// <summary>Raised after a favourite was added or removed, so the panel and the picker follow.</summary>
    public event EventHandler? Changed;

    /// <summary>The favourites this build can draw, in the order they were added.</summary>
    public IReadOnlyList<SignDefinition> Signs => _keys.Select(SignCatalogue.Find).OfType<SignDefinition>().ToList();

    public bool Contains(string key) => _keys.Contains(key, StringComparer.Ordinal);

    /// <summary>Adds the sign at the end, or takes it out, and keeps that for the next start.</summary>
    /// <exception cref="IOException">The file could not be written; the favourites stay as they were.</exception>
    /// <exception cref="UnauthorizedAccessException">The file may not be written; the favourites stay as they were.</exception>
    public void Toggle(string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        List<string> keys = Contains(key) ? _keys.Where(k => k != key).ToList() : [.. _keys, key];
        _file?.Write([.. keys]);
        _keys = keys;
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
