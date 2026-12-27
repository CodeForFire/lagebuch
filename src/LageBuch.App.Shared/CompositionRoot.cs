using System.Diagnostics.CodeAnalysis;
using LageBuch.App.Shared.Theme;
using LageBuch.AppLogic.Services;
using LageBuch.AppLogic.Services.Dispatch;
using LageBuch.AppLogic.Services.Map;
using LageBuch.AppLogic.Services.Map.Signs;
using LageBuch.AppLogic.Services.Weather;
using LageBuch.AppLogic.ViewModels;
using LageBuch.Domain.Time;
using LageBuch.Sync;

namespace LageBuch.App.Shared;

/// <summary>
/// Builds the shared view-model graph from platform-supplied services. Each platform head
/// (desktop <c>Program.cs</c>, Android <c>MainActivity</c>) constructs its own
/// <see cref="IFileDialogService"/>/<see cref="IAlarmService"/>/path implementations and calls
/// this once, instead of duplicating the view-model wiring per platform.
/// </summary>
public static class CompositionRoot
{
    [SuppressMessage("Reliability", "CA2000", Justification = "The alarm inbox lives as long as the Home screen it is handed to, which is the app's lifetime; its only resource is a ticker subscription that ends with the process.")]
    public static MainWindowViewModel CreateMainWindowViewModel(
        IIncidentStore store,
        IMasterDataProvider masterData,
        IRecentFilesStore recent,
        IFileDialogService dialogs,
        IClock clock,
        ITicker ticker,
        IAlarmService alarm,
        IMasterDataFileService masterDataFileService,
        IIncidentHostController hostController,
        IUiDispatcher uiDispatcher,
        string appVersion,
        ILastSaveFolderStore? lastSaveFolder = null,
        string? attachmentCacheRoot = null,
        ITrustStore? trustStore = null,
        IIncidentPdfExporter? pdfExporter = null,
        ILastPdfExportStore? lastPdfExport = null,
        ILastConnectionStore? lastConnection = null,
        IMailComposer? mailComposer = null,
        string? lastCrashReport = null,
        AlarmMute? alarmMute = null,
        IRegionPackLibrary? mapPacks = null,
        MapNightMode? mapNightMode = null,
        IWeatherSource? weather = null,
        IDispatchInboxStore? dispatchInbox = null,
        LdbvImageryClient? luftbild = null,
        ThemeSetting? theme = null,
        double fontScale = 1.0,
        bool isTouch = false,
        SignFavourites? signFavourites = null)
    {
        // Every cue goes through the device's mute switch (#699); without a file to keep it in,
        // the switch still works for this run.
        alarmMute ??= new AlarmMute();
        alarm = new MutedAlarmService(alarm, alarmMute);

        // Before the first window, so that it never flashes in the other theme.
        theme ??= new ThemeSetting();
        if (Avalonia.Application.Current is { } app)
        {
            ThemeChoice.Follow(app, theme);
            TypeScale.Apply(app, fontScale);
        }

        var dispatch = dispatchInbox is null
            ? null
            : new DispatchInboxViewModel(dispatchInbox, masterData, dialogs, clock, ticker, uiDispatcher, work => _ = Task.Run(work));
        var home = new HomeViewModel(store, masterData, recent, dialogs, clock, ticker, alarm, hostController, appVersion, uiDispatcher, lastSaveFolder, attachmentCacheRoot, trustStore: trustStore, pdfExporter: pdfExporter, lastPdfExport: lastPdfExport, lastConnection: lastConnection, mailComposer: mailComposer, runInBackground: work => _ = Task.Run(work), lastCrashReport: lastCrashReport, alarmMute: alarmMute, mapPacks: mapPacks, mapNightMode: mapNightMode, weather: weather, dispatch: dispatch, luftbild: luftbild, signFavourites: signFavourites);
        var editor = new MasterDataEditorViewModel(masterData, dialogs, masterDataFileService, mapPacks);
        return new MainWindowViewModel(home, editor, dialogs, appVersion, alarm, alarmMute, uiDispatcher, theme) { IsTouch = isTouch };
    }
}
