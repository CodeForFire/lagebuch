using LageBuch.Domain.Map;

namespace LageBuch.Domain.Files;

public sealed record IncidentFile
{
    // Uploads stream straight to disk on the host (issue #167 P1 #2) without ever holding a
    // whole-file byte[] there, but the client still reads the picked file fully into memory
    // before sending it (FilesViewModel.AddFileAsync) and fully buffers a downloaded file too
    // (RemoteIncidentSession.GetFileBytesAsync) — so this cap bounds that client-side allocation,
    // not wire-transfer size. 25 MB keeps that a one-shot, few-second transfer on the app's
    // LAN sync path while comfortably covering a phone photo or a scanned PDF.
    public const long MaxSizeMegabytes = 25;

    public const long MaxSizeBytes = MaxSizeMegabytes * 1024 * 1024;

    /// <summary>The generic fallback used where "unknown" should still mean a concrete, valid MIME
    /// type rather than Android's wildcard intent type — see <see cref="GetMimeType"/>.</summary>
    public const string DefaultMimeType = "application/octet-stream";

    /// <summary>A GPX file: a recorded track, such as a Schlauchstrecke.</summary>
    public const string GpxContentType = "application/gpx+xml";

    /// <summary>
    /// The one wording for a file over <see cref="MaxSizeBytes"/> — shared by the domain guard, the
    /// view model's pre-read size check and the joined client's upload guard, so the user reads the
    /// same number whether the file came from disk or over the sync connection.
    /// </summary>
    public static readonly string TooLargeMessage = $"Datei ist größer als das Limit von {MaxSizeMegabytes} MB.";

    /// <summary>
    /// The single extension→MIME table every allowlist and every path-to-content-type mapping in
    /// the app derives from (picker filters, upload validation, Android share intents) — see
    /// <see cref="GetMimeType"/>. Keying and lookup are case-insensitive.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string> MimeTypesByExtension =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [".jpg"] = "image/jpeg",
            [".jpeg"] = "image/jpeg",
            [".png"] = "image/png",
            [".gif"] = "image/gif",
            [".webp"] = "image/webp",
            [".pdf"] = "application/pdf",
        };

    public static readonly IReadOnlySet<string> AllowedContentTypes =
        new HashSet<string>(MimeTypesByExtension.Values, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The file types a Kartenebene may be imported from. Kept apart from
    /// <see cref="MimeTypesByExtension"/> on purpose: that table is also what ÖFFNEN may hand to the
    /// OS, and an archive is not something a peer's file should be able to launch. A Kartenebene
    /// is only ever read by the Lagekarte, so only <see cref="CreateMapOverlay"/> accepts these.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string> MapOverlayMimeTypesByExtension =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [".geojson"] = "application/geo+json",
            [".json"] = "application/geo+json",
            [".zip"] = "application/zip",
            [".gpx"] = GpxContentType,
        };

    /// <summary>
    /// The file types a raster Kartenebene, a Luftbild or Flurstücksgrenzen, may be stored as. Its
    /// own table, so a GeoJSON Ebene can never be handed an image and an image never a GeoJSON.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string> MapOverlayRasterMimeTypesByExtension =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [".jpg"] = "image/jpeg",
            [".jpeg"] = "image/jpeg",
            [".png"] = "image/png",
        };

    /// <summary>
    /// Maps a local file path's extension to the MIME type <see cref="MimeTypesByExtension"/>
    /// knows, or <paramref name="fallback"/> when the extension is unrecognized. Callers pass their
    /// own fallback because "unknown" means different things to different consumers — a concrete
    /// generic type (<see cref="DefaultMimeType"/>) versus an Android intent wildcard (<c>*/*</c>).
    /// </summary>
    public static string GetMimeType(string path, string fallback) =>
        MimeTypesByExtension.TryGetValue(Path.GetExtension(path), out var mimeType) ? mimeType : fallback;

    private IncidentFile()
    {
    }

    public Guid Id { get; private init; }

    public string FileName { get; private init; } = string.Empty;

    public string DisplayName { get; private init; } = string.Empty;

    public string ContentType { get; private init; } = string.Empty;

    public long SizeBytes { get; private init; }

    public DateTimeOffset AddedAt { get; private init; }

    public string AddedBy { get; private init; } = string.Empty;

    public static IncidentFile Create(
        string fileName, string contentType, long sizeBytes, DateTimeOffset addedAt, string addedBy) =>
        Create(Guid.NewGuid(), fileName, contentType, sizeBytes, addedAt, addedBy);

    /// <summary>
    /// Overload taking an externally-supplied id (issue #167 P1 #2): the client generates the file id
    /// up front so it can correlate the metadata command it sends with the raw-byte upload that
    /// follows, before the domain has ever seen this file.
    /// </summary>
    public static IncidentFile Create(
        Guid id, string fileName, string contentType, long sizeBytes, DateTimeOffset addedAt, string addedBy) =>
        Create(id, fileName, contentType, sizeBytes, addedAt, addedBy, MimeTypesByExtension);

    /// <summary>
    /// The file behind a Kartenebene: the same rules as <see cref="Create(Guid, string, string, long, DateTimeOffset, string)"/>,
    /// checked against <see cref="MapOverlayMimeTypesByExtension"/> instead, or for a raster Ebene
    /// against <see cref="MapOverlayRasterMimeTypesByExtension"/>.
    /// </summary>
    public static IncidentFile CreateMapOverlay(
        Guid id, string fileName, string contentType, long sizeBytes, DateTimeOffset addedAt, string addedBy, MapOverlayKind kind = MapOverlayKind.Vector) =>
        Create(
            id,
            fileName,
            contentType,
            sizeBytes,
            addedAt,
            addedBy,
            kind == MapOverlayKind.Raster ? MapOverlayRasterMimeTypesByExtension : MapOverlayMimeTypesByExtension);

    private static IncidentFile Create(
        Guid id,
        string fileName,
        string contentType,
        long sizeBytes,
        DateTimeOffset addedAt,
        string addedBy,
        IReadOnlyDictionary<string, string> mimeTypesByExtension)
    {
        if (string.IsNullOrWhiteSpace(fileName))
        {
            throw new ArgumentException("Dateiname darf nicht leer sein.", nameof(fileName));
        }

        if (!mimeTypesByExtension.Values.Contains(contentType, StringComparer.OrdinalIgnoreCase))
        {
            throw new ArgumentException($"Dateityp '{contentType}' wird nicht unterstützt.", nameof(contentType));
        }

        if (sizeBytes <= 0)
        {
            throw new ArgumentException("Dateigröße muss positiv sein.", nameof(sizeBytes));
        }

        if (sizeBytes > MaxSizeBytes)
        {
            throw new ArgumentException(TooLargeMessage, nameof(sizeBytes));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(addedBy);

        var safeName = SanitizeFileName(fileName)
            ?? throw new ArgumentException($"Dateiname '{fileName}' ist ungültig.", nameof(fileName));

        // The extension — not the declared content type — is what the OS launches when a peer
        // presses ÖFFNEN, so the two must agree and the extension must be one we allow. Otherwise a
        // client could declare "Lageplan.hta" as image/png and have every peer feed the bytes to
        // mshta (.js/.wsf/.lnk/.vbs likewise, .desktop on Linux).
        if (!mimeTypesByExtension.TryGetValue(Path.GetExtension(safeName), out var mappedType)
            || !string.Equals(mappedType, contentType, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException(
                $"Dateiendung von '{safeName}' passt nicht zum Dateityp '{contentType}'.", nameof(fileName));
        }

        return new IncidentFile
        {
            Id = id,
            FileName = safeName,
            DisplayName = safeName,
            ContentType = contentType,
            SizeBytes = sizeBytes,
            AddedAt = addedAt,
            AddedBy = addedBy,
        };
    }

    /// <summary>
    /// The load path (SQLite, and a host's snapshot via <c>SnapshotMapper.FromSnapshot</c>), so it
    /// sanitises exactly like <c>Create</c> — a hostile name written by an older or patched
    /// peer is neutralised on the way in — but never throws: an existing attachment must still
    /// open, so a name with nothing usable left falls back to the storage-style
    /// <c>{id}{extension}</c>. <paramref name="displayName"/> is a free-form label that never
    /// reaches the filesystem and is kept verbatim.
    /// </summary>
    public static IncidentFile Rehydrate(
        Guid id, string fileName, string displayName, string contentType, long sizeBytes, DateTimeOffset addedAt, string addedBy)
        => new()
        {
            Id = id,
            FileName = RehydratedFileName(id, fileName),
            DisplayName = displayName,
            ContentType = contentType,
            SizeBytes = sizeBytes,
            AddedAt = addedAt,
            AddedBy = addedBy,
        };

    /// <summary>
    /// A freely-editable label shown in the Dateien list and the PDF export, independent of
    /// <see cref="FileName"/> (which stays fixed — it drives the storage extension and the
    /// temp-file name "Öffnen" hands to the OS). Clearing the field resets to <see cref="FileName"/>
    /// rather than persisting a blank label.
    /// </summary>
    public IncidentFile WithDisplayName(string? displayName) => this with
    {
        DisplayName = string.IsNullOrWhiteSpace(displayName) ? FileName : displayName.Trim(),
    };

    /// <summary>
    /// The name this file's bytes are stored under (the key in the incident file's
    /// attachment table, or the host's <c>GET /files/{id}</c> cache key on a joined client) — always derived from
    /// <see cref="Id"/> and the original extension, never persisted separately.
    /// </summary>
    public static string StorageFileName(Guid id, string fileName) => $"{id}{Path.GetExtension(fileName)}";

    /// <summary>
    /// The <see cref="FileName"/> <see cref="Rehydrate"/> derives from a stored, untrusted
    /// <paramref name="fileName"/>. Public so code that sees only the raw row -- the import of an
    /// older build's attachment folder -- keys the bytes exactly as every reader will.
    /// </summary>
    public static string RehydratedFileName(Guid id, string fileName) =>
        SanitizeFileName(fileName)
            ?? SanitizeFileName(StorageFileName(id, fileName))
            ?? FileNameSanitizer.DefaultFallback;

    /// <summary>
    /// Sanitising is shared with the Android picked-name path via
    /// <see cref="FileNameSanitizer"/>; what differs is only what happens when nothing usable is
    /// left. <see cref="Create(Guid, string, string, long, DateTimeOffset, string)"/> rejects the
    /// name outright, while <see cref="Rehydrate"/> must not — see each for the reasoning.
    /// </summary>
    private static string? SanitizeFileName(string? fileName) => FileNameSanitizer.TrySanitize(fileName);
}
