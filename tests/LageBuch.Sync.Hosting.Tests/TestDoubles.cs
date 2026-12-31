using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using LageBuch.AppLogic;
using LageBuch.AppLogic.Services;
using LageBuch.Domain;
using LageBuch.Domain.Time;
using LageBuch.Persistence;
using LageBuch.Persistence.MasterData;

// SA1649 (file name must match first type name) doesn't fit here: this is a deliberate grab-bag
// of small unrelated test doubles (no single type is "the" TestDoubles type), the same grouping
// convention SA1402 is already disabled repo-wide for.
#pragma warning disable SA1649

namespace LageBuch.Sync.Hosting.Tests;

internal sealed class InMemoryStore : IIncidentStore
{
    private readonly Dictionary<string, Incident> _byPath = new();

    public void Save(string path, Incident incident) => _byPath[path] = incident;

    public Task FlushAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task<string> KeepDamagedCopyAsync(string path) => throw new NotSupportedException();

    public LoadedIncident Load(string path) => new(_byPath[path], LoadDamage.None);

    public IncidentState? TryReadState(string path) => _byPath.TryGetValue(path, out var i) ? i.State : null;

    private readonly Dictionary<string, byte[]> _files = new();

    public Task SaveFileBytesAsync(string path, string storageFileName, byte[] bytes, CancellationToken cancellationToken = default)
    {
        _files[$"{path}/{storageFileName}"] = bytes;
        return Task.CompletedTask;
    }

    /// <summary>When set, the streamed save throws it once the body is read, like a store that
    /// refuses bytes whose attachment was removed meanwhile.</summary>
    public Exception? SaveFailure { get; set; }

    public async Task SaveFileStreamAsync(string path, string storageFileName, Stream source, CancellationToken cancellationToken = default)
    {
        using var ms = new MemoryStream();
        await source.CopyToAsync(ms, cancellationToken);
        if (SaveFailure is not null)
        {
            throw SaveFailure;
        }

        await SaveFileBytesAsync(path, storageFileName, ms.ToArray(), cancellationToken);
    }

    public Task<byte[]?> TryReadFileBytesAsync(string path, string storageFileName, CancellationToken cancellationToken = default) =>
        Task.FromResult(_files.TryGetValue($"{path}/{storageFileName}", out var b) ? b : null);

    /// <summary>When set, the byte delete throws it, like a store whose wipe failed.</summary>
    public Exception? DeleteFailure { get; set; }

    public Task DeleteFileBytesAsync(string path, string storageFileName, CancellationToken cancellationToken = default)
    {
        if (DeleteFailure is not null)
        {
            return Task.FromException(DeleteFailure);
        }

        _files.Remove($"{path}/{storageFileName}");
        return Task.CompletedTask;
    }

    public event Action<Exception>? SaveFailed
    {
        add { }
        remove { }
    }

    public event Action? SaveSucceeded
    {
        add { }
        remove { }
    }
}

internal sealed class FakeTimeProvider : TimeProvider
{
    private readonly object _gate = new();
    private readonly List<FakeTimer> _timers = new();

    public DateTimeOffset UtcNow { get; set; } = new(2026, 8, 12, 9, 0, 0, TimeSpan.Zero);

    public override DateTimeOffset GetUtcNow() => UtcNow;

    // The elapsed-time clock moves with UtcNow, so a round trip measured across an Advance lasts as
    // long as the Advance said, not as long as the test happened to take.
    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    public override long GetTimestamp() => UtcNow.UtcTicks;

    /// <summary>Moves the clock on and fires every timer that came due, once each, on the caller's thread.</summary>
    public void Advance(TimeSpan by)
    {
        FakeTimer[] timers;
        lock (_gate)
        {
            UtcNow += by;
            timers = _timers.ToArray();
        }

        foreach (var timer in timers)
        {
            timer.FireIfDue(UtcNow);
        }
    }

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = new FakeTimer(this, callback, state);
        lock (_gate)
        {
            _timers.Add(timer);
        }

        timer.Change(dueTime, period);
        return timer;
    }

    private void Remove(FakeTimer timer)
    {
        lock (_gate)
        {
            _timers.Remove(timer);
        }
    }

    private sealed class FakeTimer(FakeTimeProvider owner, TimerCallback callback, object? state) : ITimer
    {
        private readonly object _gate = new();
        private DateTimeOffset? _next;
        private TimeSpan _period;

        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            lock (_gate)
            {
                _next = dueTime == Timeout.InfiniteTimeSpan ? null : owner.UtcNow + dueTime;
                _period = period;
            }

            return true;
        }

        public void FireIfDue(DateTimeOffset now)
        {
            lock (_gate)
            {
                if (_next is not { } next || next > now)
                {
                    return;
                }

                _next = _period == Timeout.InfiniteTimeSpan || _period == TimeSpan.Zero ? null : now + _period;
            }

            callback(state);
        }

        public void Dispose() => owner.Remove(this);

        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }
    }
}

internal sealed class FixedClock : IClock
{
    public DateTimeOffset Now { get; set; } = new(2026, 8, 12, 9, 0, 0, TimeSpan.Zero);
}

/// <summary>In-memory <see cref="ITrustStore"/> recording thumbprints keyed by host address.</summary>
internal sealed class InMemoryTrustStore : ITrustStore
{
    private readonly Dictionary<string, string> _map = new(StringComparer.Ordinal);

    public IReadOnlyDictionary<string, string> Thumbprints => _map;

    public string? GetThumbprint(string hostAddress) => _map.TryGetValue(hostAddress, out var t) ? t : null;

    public void SaveThumbprint(string hostAddress, string thumbprint) => _map[hostAddress] = thumbprint;

    public void RemoveThumbprint(string hostAddress) => _map.Remove(hostAddress);
}

/// <summary>In-memory <see cref="ILastConnectionStore"/> for asserting whether/what a join persisted.</summary>
internal sealed class InMemoryLastConnectionStore : ILastConnectionStore
{
    private LastConnection? _last;

    public LastConnection? GetLast() => _last;

    public void SetLast(LastConnection connection) => _last = connection;

    public void Clear() => _last = null;
}

/// <summary>An <see cref="ILastConnectionStore"/> whose disk is full.</summary>
internal sealed class FailingLastConnectionStore : ILastConnectionStore
{
    public LastConnection? GetLast() => null;

    public void SetLast(LastConnection connection) => throw new IOException("Kein Speicherplatz.");

    public void Clear()
    {
    }
}

// Minimal service doubles for constructing ViewModels (IncidentWorkspaceViewModel/HomeViewModel).
internal sealed class NoTicker : ITicker
{
    public IDisposable Subscribe(Action onTick) => new Sub();

    private sealed class Sub : IDisposable
    {
        public void Dispose()
        {
        }
    }
}

internal sealed class NoAlarm : IAlarmService
{
    [SuppressMessage("Performance", "CA1822", Justification = "Implements IAlarmService; interface members cannot be static.")]
    public void Start()
    {
    }

    [SuppressMessage("Performance", "CA1822", Justification = "Implements IAlarmService; interface members cannot be static.")]
    public void Stop()
    {
    }

    public void Play(AlarmSound sound)
    {
    }

    public Task<bool> PlayTestAsync(CancellationToken cancellationToken = default) => Task.FromResult(false);
}

internal sealed class NoDialogs : IFileDialogService
{
    public Task<string?> PickSaveAsync(string suggestedFileName, string? initialFolder = null) => Task.FromResult<string?>(null);

    public Task<string?> PickOpenAsync() => Task.FromResult<string?>(null);

    public Task<string?> PickExportPdfAsync(string suggestedFileName) => Task.FromResult<string?>(null);

    public Task<string?> PickImportJsonAsync() => Task.FromResult<string?>(null);

    public Task<string?> PickExportJsonAsync(string suggestedFileName) => Task.FromResult<string?>(null);

    public Task<string?> PickAttachmentAsync() => Task.FromResult<string?>(null);

    public Task OpenFileAsync(string path) => Task.CompletedTask;

    public Task OpenUrlAsync(string url) => Task.CompletedTask;

    public Task OpenMailAsync(string address) => Task.CompletedTask;

    public Task OpenPhoneAsync(string number) => Task.CompletedTask;

    public bool CanShareFiles => false;

    public Task ShareFileAsync(string path, string mimeType) => Task.CompletedTask;
}

internal sealed class EmptyMasterData : IMasterDataProvider
{
    public MasterDataSet Get() => MasterDataSet.Empty;

    public void Save(MasterDataSet set)
    {
    }
}

/// <summary>
/// Serves a fixed set and records whether anything ever wrote back. Used to prove a joined client
/// runs on the host's Stammdaten and never touches its own store (#183).
/// </summary>
internal sealed class FixedMasterData : IMasterDataProvider
{
    private MasterDataSet _set;

    public FixedMasterData(MasterDataSet set) => _set = set;

    public bool SaveCalled { get; private set; }

    public MasterDataSet Get() => _set;

    public void Save(MasterDataSet set)
    {
        SaveCalled = true;
        _set = set;
    }
}

internal sealed class NoRecentFiles : IRecentFilesStore
{
    public IReadOnlyList<string> GetRecent() => Array.Empty<string>();

    public void Add(string path)
    {
    }

    public void Remove(string path)
    {
    }
}

internal static class TestHost
{
    /// <summary>The share PIN the test host runs with; clients pass this to ConnectAsync to be let in.</summary>
    public const string DefaultPin = "1234";

    public static HttpClientHandler InsecureTrustAllHandler() =>
        new()
        {
            CheckCertificateRevocationList = true,
            ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator,
        };

    /// <summary>The certificate the host on <paramref name="port"/> presents, read without pinning it.</summary>
    public static async Task<X509Certificate2> PresentedCertificateAsync(int port)
    {
        // The callback runs once per handshake; the first certificate it sees completes the task.
        var presented = new TaskCompletionSource<X509Certificate2>();
        using var handler = new HttpClientHandler
        {
            CheckCertificateRevocationList = true,
            ServerCertificateCustomValidationCallback = (_, cert, _, _) =>
            {
                if (cert is not null && !presented.Task.IsCompleted)
                {
                    presented.TrySetResult(X509CertificateLoader.LoadCertificate(cert.RawData));
                }

                return true;
            },
        };
        using var http = new HttpClient(handler) { BaseAddress = new Uri($"https://127.0.0.1:{port}") };

        // With the PIN: a request without it counts as a failed attempt, and the rate limiter would
        // then throttle the test's own connect that follows.
        http.DefaultRequestHeaders.Add(SyncProtocol.PinHeader, DefaultPin);
        using var response = await http.GetAsync(new Uri(SyncProtocol.VersionPath, UriKind.Relative));
        return await presented.Task.WaitAsync(TimeSpan.FromSeconds(5));
    }

    /// <summary>
    /// Starts <paramref name="host"/> on a port the OS picks as part of the bind and returns it. Never
    /// pick a port with <see cref="FreeTcpPort"/> and bind it afterwards: between the two a parallel
    /// test's socket can take it, and the bind fails with "address already in use".
    /// </summary>
    public static async Task<int> StartOnFreePortAsync(IncidentHost host, IPAddress? bindAddress = null)
    {
        await host.StartAsync(bindAddress ?? IPAddress.Loopback, 0);
        return Assert.IsType<int>(host.BoundPort);
    }

    /// <summary>
    /// A port nothing listens on right now, for a test that needs a refused connection. Not for
    /// starting a server on: use <see cref="StartOnFreePortAsync"/> or bind port 0 directly.
    /// </summary>
    public static int FreeTcpPort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    public static async Task<(IncidentHost Host, int Port)> StartAsync(
        LocalIncidentSession session,
        IClock clock,
        string version = "1.0.0",
        IUiDispatcher? ui = null,
        string pin = DefaultPin,
        MasterDataSet? masterData = null,
        int protocolVersion = SyncProtocol.ProtocolVersion,
        int minimumProtocolVersion = SyncProtocol.MinimumProtocolVersion,
        string? identityKeyPath = null)
    {
        var host = new IncidentHost(
            session,
            clock,
            version,
            ui ?? new ImmediateUiDispatcher(),
            pin,
            masterData,
            protocolVersion,
            minimumProtocolVersion,
            identityKeyPath);
        var port = await StartOnFreePortAsync(host);
        return (host, port);
    }
}

/// <summary>
/// An <see cref="IUiDispatcher"/> that runs every callback on one dedicated background thread, standing
/// in for the app's single UI thread. Lets a test assert that a host broadcast is marshalled onto that
/// thread (as the real Avalonia dispatcher demands) rather than mutating bound state on SignalR's
/// receive loop or a Kestrel request thread.
/// </summary>
internal sealed class SingleThreadUiDispatcher : IUiDispatcher, IDisposable
{
    private readonly BlockingCollection<Action> _queue = new();
    private readonly Thread _thread;

    public SingleThreadUiDispatcher()
    {
        _thread = new Thread(() =>
        {
            foreach (var work in _queue.GetConsumingEnumerable())
            {
                work();
            }
        })
        { IsBackground = true, Name = "test-ui-thread" };
        _thread.Start();
    }

    /// <summary>The managed id of the stand-in UI thread, to compare against where work actually ran.</summary>
    public int ThreadId => _thread.ManagedThreadId;

    public void Post(Action action) => _queue.Add(action);

    public Task<T> InvokeAsync<T>(Func<T> func)
    {
        var tcs = new TaskCompletionSource<T>();

        // CA1031: exceptions are captured here, not swallowed — delivered to the await-er via the TCS.
#pragma warning disable CA1031
        _queue.Add(() =>
        {
            try
            {
                tcs.SetResult(func());
            }
            catch (Exception ex)
            {
                tcs.SetException(ex);
            }
        });
#pragma warning restore CA1031
        return tcs.Task;
    }

    public void Dispose() => _queue.CompleteAdding();
}

/// <summary>
/// Runs every callback inline (like <see cref="ImmediateUiDispatcher"/>) but counts calls, so a test
/// can prove how many UI-thread hops a host operation takes — e.g. that a file upload's byte write
/// (issue #167 P1 #1) happens between two hops rather than inside either one.
/// </summary>
internal sealed class RecordingUiDispatcher : IUiDispatcher
{
    public int InvokeCount { get; private set; }

    public void Post(Action action) => action();

    public Task<T> InvokeAsync<T>(Func<T> func)
    {
        InvokeCount++;
        return Task.FromResult(func());
    }
}

/// <summary>
/// An <see cref="IIncidentStore"/> whose file writes don't complete until the caller-supplied gate
/// task does — lets a test hold an upload mid-write to observe what has (and hasn't) happened by
/// then, e.g. that the UI dispatcher was already released before the write finished.
/// </summary>
internal sealed class DelayedFileWriteStore : IIncidentStore
{
    private readonly Task _gate;
    private readonly Dictionary<string, Incident> _saved = new();

    public DelayedFileWriteStore(Task gate) => _gate = gate;

    public void Save(string path, Incident incident) => _saved[path] = incident;

    public Task FlushAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task<string> KeepDamagedCopyAsync(string path) => throw new NotSupportedException();

    public LoadedIncident Load(string path) => new(_saved[path], LoadDamage.None);

    public IncidentState? TryReadState(string path) => _saved.TryGetValue(path, out var i) ? i.State : null;

    public async Task SaveFileBytesAsync(string path, string storageFileName, byte[] bytes, CancellationToken cancellationToken = default) =>
        await _gate;

    public async Task SaveFileStreamAsync(string path, string storageFileName, Stream source, CancellationToken cancellationToken = default) =>
        await _gate;

    public Task<byte[]?> TryReadFileBytesAsync(string path, string storageFileName, CancellationToken cancellationToken = default) =>
        Task.FromResult<byte[]?>(null);

    public Task DeleteFileBytesAsync(string path, string storageFileName, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public event Action<Exception>? SaveFailed
    {
        add { }
        remove { }
    }

    public event Action? SaveSucceeded
    {
        add { }
        remove { }
    }
}

/// <summary>
/// Reconnects almost at once, for as long as a test needs; the production policy waits 3 s between
/// attempts.
/// </summary>
internal sealed class ReconnectImmediately : Microsoft.AspNetCore.SignalR.Client.IRetryPolicy
{
    public TimeSpan? NextRetryDelay(Microsoft.AspNetCore.SignalR.Client.RetryContext retryContext) =>
        retryContext.PreviousRetryCount < 50 ? TimeSpan.FromMilliseconds(20) : null;
}

/// <summary>
/// An <see cref="IUiDispatcher"/> with production's threading model: one dedicated thread that runs
/// everything posted to it in order, and runs a call inline when it is already on that thread — which
/// is what <c>AvaloniaUiDispatcher</c> does over <c>Dispatcher.UIThread</c>.
/// <see cref="ImmediateUiDispatcher"/> instead runs every call on whichever thread made it, so under it
/// SignalR's receive loop, an HTTP response and the reconcile poll all execute concurrently; this one
/// serializes them, the way a device does.
/// </summary>
internal sealed class SerialUiDispatcher : IUiDispatcher, IDisposable
{
    private readonly System.Collections.Concurrent.BlockingCollection<Action> _queue = new();
    private readonly Thread _thread;
    private int _invocations;

    public SerialUiDispatcher()
    {
        _thread = new Thread(Run) { IsBackground = true, Name = "SerialUiDispatcher" };
        _thread.Start();
    }

    /// <summary>How many <see cref="InvokeAsync{T}"/> calls reached this dispatcher.</summary>
    public int Invocations => Volatile.Read(ref _invocations);

    public void Post(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (Thread.CurrentThread == _thread)
        {
            action();
        }
        else
        {
            _queue.Add(action);
        }
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage(
        "Design",
        "CA1031",
        Justification = "Not swallowed: the exception faults the returned task, which is where the caller awaits it — as Dispatcher.UIThread.InvokeAsync does.")]
    public Task<T> InvokeAsync<T>(Func<T> func)
    {
        ArgumentNullException.ThrowIfNull(func);
        Interlocked.Increment(ref _invocations);
        var result = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        Post(() =>
        {
            try
            {
                result.SetResult(func());
            }
            catch (Exception ex)
            {
                result.SetException(ex);
            }
        });
        return result.Task;
    }

    public void Dispose()
    {
        _queue.CompleteAdding();
        _thread.Join();
        _queue.Dispose();
    }

    private void Run()
    {
        foreach (var action in _queue.GetConsumingEnumerable())
        {
            action();
        }
    }
}

/// <summary>A fresh directory under the temp path, deleted with everything in it on dispose.</summary>
internal sealed class TempDirectory : IDisposable
{
    public string Path { get; } = Directory.CreateTempSubdirectory("lagebuch-test-").FullName;

    public void Dispose() => Directory.Delete(Path, recursive: true);
}
