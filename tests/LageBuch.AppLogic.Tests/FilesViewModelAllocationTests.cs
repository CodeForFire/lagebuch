using LageBuch.AppLogic.ViewModels;
using LageBuch.Domain;
using LageBuch.Domain.Files;

namespace LageBuch.AppLogic.Tests;

/// <summary>
/// The Files tab's "refused without being read into memory" guards. They measure with
/// <see cref="GC.GetTotalAllocatedBytes(bool)"/>, which counts every thread in the process, so
/// they run in a non-parallel collection: a neighbouring test class allocating at the same time
/// would otherwise count against them (#1010). The per-thread counter is no alternative, because
/// the calls await before the size check and may resume on another thread.
/// </summary>
[CollectionDefinition(nameof(FilesViewModelAllocationTests), DisableParallelization = true)]
[Collection(nameof(FilesViewModelAllocationTests))]
public sealed class FilesViewModelAllocationTests
{
    private static readonly DateTimeOffset T0 = new(2026, 6, 22, 9, 0, 0, TimeSpan.FromHours(2));

    [Fact]
    public async Task AddFile_rejects_an_oversized_file_without_reading_it_into_memory()
    {
        var clock = new FixedClock(T0);
        var session = TestSession.StartNew(
            new FakeStore(),
            clock,
            new SessionOperator("Müller", "FFB 12/1"),
            "/x.lagebuch",
            Array.Empty<(string, bool)>(),
            Array.Empty<(string, bool)>());
        var path = Path.Join(Path.GetTempPath(), $"riesig-{Guid.NewGuid():N}.jpg");
        using (var fs = new FileStream(path, FileMode.CreateNew))
        {
            fs.SetLength(IncidentFile.MaxSizeBytes + 1); // sparse — no real disk write, so the test stays fast
        }

        try
        {
            var vm = new FilesViewModel(session, new FakeDialogs { AttachmentPath = path }, () => { });

            var allocatedBefore = GC.GetTotalAllocatedBytes(precise: true);
            await vm.AddFileCommand.ExecuteAsync(null);
            var allocatedDuring = GC.GetTotalAllocatedBytes(precise: true) - allocatedBefore;

            Assert.Empty(session.Incident.Files);
            Assert.Equal(IncidentFile.TooLargeMessage, vm.ErrorMessage);
            Assert.True(
                allocatedDuring < 10 * 1024 * 1024,
                $"expected the oversized file to be rejected without reading it into memory, but the call allocated {allocatedDuring} bytes");
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task AddFiles_rejects_oversized_files_in_a_batch_without_reading_them_into_memory()
    {
        var clock = new FixedClock(T0);
        var session = TestSession.StartNew(
            new FakeStore(),
            clock,
            new SessionOperator("Müller", "FFB 12/1"),
            "/x.lagebuch",
            Array.Empty<(string, bool)>(),
            Array.Empty<(string, bool)>());
        var path1 = Path.Join(Path.GetTempPath(), $"riesig1-{Guid.NewGuid():N}.jpg");
        var path2 = Path.Join(Path.GetTempPath(), $"riesig2-{Guid.NewGuid():N}.jpg");
        foreach (var p in new[] { path1, path2 })
        {
            using var fs = new FileStream(p, FileMode.CreateNew);
            fs.SetLength(IncidentFile.MaxSizeBytes + 1); // sparse — no real disk write, so the test stays fast
        }

        try
        {
            var vm = new FilesViewModel(session, new FakeDialogs(), () => { });

            var allocatedBefore = GC.GetTotalAllocatedBytes(precise: true);
            await vm.AddFilesAsync(new[] { path1, path2 });
            var allocatedDuring = GC.GetTotalAllocatedBytes(precise: true) - allocatedBefore;

            Assert.Empty(session.Incident.Files);
            Assert.NotNull(vm.ErrorMessage);
            Assert.True(
                allocatedDuring < 10 * 1024 * 1024,
                $"expected both oversized files to be rejected without reading them into memory, but the call allocated {allocatedDuring} bytes");
        }
        finally
        {
            File.Delete(path1);
            File.Delete(path2);
        }
    }
}
