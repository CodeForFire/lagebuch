using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using LageBuch.AppLogic.Services;

namespace LageBuch.App.Services;

internal sealed class StorageProviderFileDialogService : IFileDialogService
{
    // Opening takes both extensions, so an Einsatz saved before the rename still opens; saving offers
    // only the current one, so a new file never comes out under the old name.
    private static readonly FilePickerFileType Incident =
        new("Einsatzdokumentation")
        {
            Patterns = new[] { "*" + IncidentFileExtension.Current, "*" + IncidentFileExtension.Legacy },
        };

    private static readonly FilePickerFileType NewIncident =
        new("Einsatzdokumentation") { Patterns = new[] { "*" + IncidentFileExtension.Current } };

    private static readonly FilePickerFileType Pdf =
        new("PDF-Dokument") { Patterns = new[] { "*.pdf" } };

    private static readonly FilePickerFileType Json =
        new("Stammdaten (JSON)") { Patterns = new[] { "*.json" } };

    private static readonly FilePickerFileType Attachment =
        new("Bild oder PDF") { Patterns = new[] { "*.jpg", "*.jpeg", "*.png", "*.gif", "*.webp", "*.pdf" } };

    private static readonly FilePickerFileType MapOverlay =
        new("GeoJSON, GPX oder ZIP") { Patterns = new[] { "*.geojson", "*.json", "*.gpx", "*.zip" } };

    private static readonly FilePickerFileType AlarmMail =
        new("Alarm-Mail") { Patterns = new[] { "*.eml", "*.html", "*.htm", "*.xml" } };

    private readonly Func<TopLevel?> _topLevel;

    public StorageProviderFileDialogService(Func<TopLevel?> topLevel) => _topLevel = topLevel;

    public async Task<string?> PickSaveAsync(string suggestedFileName, string? initialFolder = null)
    {
        var top = _topLevel();
        if (top is null)
        {
            return null;
        }

        var file = await top.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Einsatz speichern",
            SuggestedFileName = suggestedFileName,
            DefaultExtension = IncidentFileExtension.Current.TrimStart('.'),
            FileTypeChoices = new[] { NewIncident },
            SuggestedStartLocation = await ResolveStartLocation(top, initialFolder),
        });
        return file?.TryGetLocalPath();
    }

    // A missing/moved/inaccessible folder just means no start-location hint — the OS picker falls
    // back to wherever it last remembered, exactly like today's behavior with no hint at all.
    [SuppressMessage(
        "Design",
        "CA1031",
        Justification = "Missing/moved/inaccessible folder means no start hint, by design (see comment).")]
    private static async Task<IStorageFolder?> ResolveStartLocation(TopLevel top, string? folder)
    {
        if (string.IsNullOrWhiteSpace(folder))
        {
            return null;
        }

        try
        {
            return await top.StorageProvider.TryGetFolderFromPathAsync(folder);
        }
        catch
        {
            return null;
        }
    }

    public async Task<string?> PickOpenAsync()
    {
        var top = _topLevel();
        if (top is null)
        {
            return null;
        }

        var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Einsatz öffnen",
            AllowMultiple = false,
            FileTypeFilter = new[] { Incident },
        });
        return files.Count > 0 ? files[0].TryGetLocalPath() : null;
    }

    public async Task<string?> PickExportPdfAsync(string suggestedFileName)
    {
        var top = _topLevel();
        if (top is null)
        {
            return null;
        }

        var file = await top.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "PDF exportieren",
            SuggestedFileName = suggestedFileName,
            DefaultExtension = "pdf",
            FileTypeChoices = new[] { Pdf },
        });
        return file?.TryGetLocalPath();
    }

    public async Task<string?> PickImportJsonAsync()
    {
        var top = _topLevel();
        if (top is null)
        {
            return null;
        }

        var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Stammdaten importieren",
            AllowMultiple = false,
            FileTypeFilter = new[] { Json },
        });
        return files.Count > 0 ? files[0].TryGetLocalPath() : null;
    }

    public async Task<string?> PickExportJsonAsync(string suggestedFileName)
    {
        var top = _topLevel();
        if (top is null)
        {
            return null;
        }

        var file = await top.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Stammdaten exportieren",
            SuggestedFileName = suggestedFileName,
            DefaultExtension = "json",
            FileTypeChoices = new[] { Json },
        });
        return file?.TryGetLocalPath();
    }

    public async Task<string?> PickAttachmentAsync()
    {
        var top = _topLevel();
        if (top is null)
        {
            return null;
        }

        var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Datei anhängen",
            AllowMultiple = false,
            FileTypeFilter = new[] { Attachment },
        });
        return files.Count > 0 ? files[0].TryGetLocalPath() : null;
    }

    public async Task<string?> PickMapOverlayAsync()
    {
        var top = _topLevel();
        if (top is null)
        {
            return null;
        }

        var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Kartenebene importieren",
            AllowMultiple = false,
            FileTypeFilter = new[] { MapOverlay },
        });
        return files.Count > 0 ? files[0].TryGetLocalPath() : null;
    }

    public async Task<string?> PickFolderAsync(string? initialFolder = null)
    {
        var top = _topLevel();
        if (top is null)
        {
            return null;
        }

        var folders = await top.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Alarm-Ordner wählen",
            AllowMultiple = false,
            SuggestedStartLocation = await ResolveStartLocation(top, initialFolder),
        });
        return folders.Count > 0 ? folders[0].TryGetLocalPath() : null;
    }

    public async Task<string?> PickAlarmFileAsync()
    {
        var top = _topLevel();
        if (top is null)
        {
            return null;
        }

        var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Alarm-Mail öffnen",
            AllowMultiple = false,
            FileTypeFilter = new[] { AlarmMail },
        });
        return files.Count > 0 ? files[0].TryGetLocalPath() : null;
    }

    public Task OpenFileAsync(string path)
    {
        // Belt-and-suspenders, like OpenUrlAsync below: LaunchWithOsDefault runs the OS's registered
        // handler for whatever it is given, so the only paths that may reach it are the attachment
        // copies the app itself just wrote — an existing regular file under the private temp root.
        // Attachment names come from whichever device added the file, so nothing here trusts them.
        if (!AttachmentTempPaths.IsOpenableAttachment(path))
        {
            return Task.CompletedTask;
        }

        LaunchWithOsDefault(path);
        return Task.CompletedTask;
    }

    public Task OpenUrlAsync(string url)
    {
        // Belt-and-suspenders: LaunchWithOsDefault below is Process.Start with UseShellExecute=true,
        // which resolves arbitrary URI handlers and even local executable paths, so this refuses
        // anything but http(s) regardless of what a caller passes in.
        if (!HttpUrlValidator.TryGetHttpUri(url, out var uri))
        {
            return Task.CompletedTask;
        }

        LaunchWithOsDefault(uri.AbsoluteUri);
        return Task.CompletedTask;
    }

    public Task OpenMailAsync(string address)
    {
        // Enforced here independently of ContactLauncher, exactly as OpenUrlAsync is: this method's
        // contract ("a plain e-mail address") has to hold regardless of what a future caller
        // passes, and LaunchWithOsDefault is Process.Start with UseShellExecute=true. The allowlist
        // is also what makes the Linux branch's naive quoting safe -- a validated address holds no
        // quote, space or shell metacharacter to break out with.
        if (!MailAddressValidator.TryGetMailtoUri(address, out var uri))
        {
            return Task.CompletedTask;
        }

        LaunchWithOsDefault(uri.AbsoluteUri);
        return Task.CompletedTask;
    }

    public Task OpenPhoneAsync(string number)
    {
        // A desktop with no tel: handler makes xdg-open exit non-zero rather than throw, so nothing
        // visible happens -- the same pre-existing gap OpenUrlAsync has with a browser-less install.
        if (!PhoneNumberValidator.TryGetTelUri(number, out var uri))
        {
            return Task.CompletedTask;
        }

        LaunchWithOsDefault(uri.AbsoluteUri);
        return Task.CompletedTask;
    }

    // UseShellExecute launches the OS's registered default handler on Windows/macOS, for a local
    // path or a URL alike; Linux has no such shell-execute concept in .NET, so xdg-open is the
    // desktop-agnostic equivalent, and it resolves URLs the same way it resolves file paths.
    private static void LaunchWithOsDefault(string target)
    {
        if (OperatingSystem.IsWindows() || OperatingSystem.IsMacOS())
        {
            Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
        }
        else
        {
            Process.Start(new ProcessStartInfo("xdg-open", $"\"{target}\"") { UseShellExecute = false });
        }
    }

    // Every file the app writes sits where the user can reach it, so there is nothing to hand out.
    public bool CanShareFiles => false;

    // The user already chose the exact destination via the native save dialog above — there is
    // nothing further to hand off on desktop.
    public Task ShareFileAsync(string path, string mimeType) => Task.CompletedTask;
}
