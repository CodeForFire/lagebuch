namespace LageBuch.App;

internal static class AppPaths
{
    public static string Root =>
        GetAppDataDir(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData));

    public static string MasterDataDbPath => Path.Join(Root, "masterdata.db");

    public static string RecentFilesJsonPath => Path.Join(Root, "recent.json");

    public static string LastSaveFolderJsonPath => Path.Join(Root, "last-save-folder.json");

    public static string LastPdfExportJsonPath => Path.Join(Root, "last-pdf-export.json");

    public static string LastConnectionJsonPath => Path.Join(Root, "last-connection.json");

    public static string AlarmMuteJsonPath => Path.Join(Root, "alarm-mute.json");

    public static string ThemeJsonPath => Path.Join(Root, "theme.json");

    public static string MapNightJsonPath => Path.Join(Root, "map-night.json");

    public static string SignFavouritesJsonPath => Path.Join(Root, "sign-favourites.json");

    public static string DispatchInboxJsonPath => Path.Join(Root, "dispatch-inbox.json");

    public static string AttachmentCacheDir => Path.Join(Root, "attachment-cache");

    public static string RegionPacksDir => Path.Join(Root, "regions");

    public static string TrustJsonPath => Path.Join(Root, "trust.json");

    public static string HostKeyPath => Path.Join(Root, "host-key.pem");

    public static string GetAppDataDir(string baseDir)
    {
        var dir = Path.Join(baseDir, "Lagebuch");
        Directory.CreateDirectory(dir);
        return dir;
    }
}
