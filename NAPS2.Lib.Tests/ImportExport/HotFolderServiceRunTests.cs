using NAPS2.EtoForms;
using NAPS2.EtoForms.Notifications;
using NAPS2.ImportExport;
using NAPS2.Ocr;
using NAPS2.Pdf;
using NAPS2.Scan;
using NAPS2.Sdk.Tests;
using NAPS2.Search;
using NSubstitute;
using Xunit;

namespace NAPS2.Lib.Tests.ImportExport;

/// <summary>
/// Runs the real hot folder against temp folders: drop a file in, wait for it to be processed,
/// then check where the output and the source file ended up.
/// </summary>
public class HotFolderServiceRunTests : ContextualTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    private readonly Naps2Config _config = Naps2Config.Stub();
    private readonly StubProfileManager _profileManager = new();
    private readonly ErrorOutput _errorOutput = Substitute.For<ErrorOutput>();
    private readonly string _watch;
    private readonly string _destination;

    public HotFolderServiceRunTests()
    {
        _watch = Directory.CreateDirectory(Path.Combine(FolderPath, "watch")).FullName;
        _destination = Directory.CreateDirectory(Path.Combine(FolderPath, "out")).FullName;
        _profileManager.Mutate(new ListMutation<ScanProfile>.Append(new ScanProfile
        {
            DisplayName = "Hot",
            IsDefault = true,
            EnableAutoSave = true,
            AutoSaveSettings = new AutoSaveSettings { FilePath = "hot$(n).pdf" }
        }), ListSelection.Empty<ScanProfile>());
        _config.User.Set(c => c.EnableHotFolder, true);
        _config.User.Set(c => c.HotFolderPath, _watch);
        _config.User.Set(c => c.HotFolderDestinationPath, _destination);
        _config.User.Set(c => c.HotFolderProfileName, "Hot");
    }

    private HotFolderService CreateService(ISaveNotify? notify = null)
    {
        var autoSaver = new AutoSaver(_errorOutput, Substitute.For<DialogHelper>(),
            Substitute.For<OperationProgress>(), notify ?? Substitute.For<ISaveNotify>(), new PdfExporter(ScanningContext),
            Substitute.For<IOverwritePrompt>(), _config, ImageContext, new UiImageList(),
            new ZonalOcrService(ScanningContext, _config, new ZonalOcrResultsStore()),
            new SearchIndexService(Path.Combine(FolderPath, "search-index.db")));
        return new HotFolderService(_config, _profileManager, ScanningContext, autoSaver, ImageContext);
    }

    private string DropImage(string name)
    {
        var path = Path.Combine(_watch, name);
        File.WriteAllBytes(path, ImageResources.dog);
        return path;
    }

    private static async Task WaitUntil(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow + Timeout;
        while (!condition())
        {
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException("Hot folder didn't reach the expected state in time");
            }
            await Task.Delay(100);
        }
    }

    [Fact]
    public async Task ProcessesADroppedImageIntoTheDestination()
    {
        using var service = CreateService();
        service.Start();
        Assert.True(service.IsActive, service.StatusText);

        DropImage("page.png");
        await WaitUntil(() => service.ProcessedCount + service.FailedCount > 0);

        Assert.Equal(1, service.ProcessedCount);
        Assert.Single(Directory.GetFiles(_destination, "*.pdf"));
        Assert.True(File.Exists(Path.Combine(_watch, "processed", "page.png")));
    }

    [Fact]
    public async Task UsesTheDestinationCheckedAtStartEvenIfSettingsChangeLater()
    {
        using var service = CreateService();
        service.Start();
        Assert.True(service.IsActive, service.StatusText);

        // Settings now point inside the watched folder, which Start() would have refused.
        // The running service must keep saving to the destination it validated.
        _config.User.Set(c => c.HotFolderDestinationPath, Path.Combine(_watch, "inside"));
        DropImage("page.png");
        await WaitUntil(() => service.ProcessedCount + service.FailedCount > 0);

        Assert.Equal(1, service.ProcessedCount);
        Assert.Single(Directory.GetFiles(_destination, "*.pdf"));
        Assert.False(Directory.Exists(Path.Combine(_watch, "inside")));
    }

    [Fact]
    public async Task KeepsWorkingAfterStopAndStart()
    {
        using var service = CreateService();
        service.Start();
        service.Stop();
        service.Start();
        Assert.True(service.IsActive, service.StatusText);

        DropImage("page.png");
        await WaitUntil(() => service.ProcessedCount + service.FailedCount > 0);

        Assert.Equal(1, service.ProcessedCount);
    }

    [Fact]
    public async Task SaveFailureDoesNotShowAnErrorDialog()
    {
        // Any unexpected error inside the save step used to reach AutoSaver's error dialog, which
        // pops up from a background thread with nobody at the screen. Hot-folder failures should go
        // to the activity log and the failed/ folder instead.
        var notify = Substitute.For<ISaveNotify>();
        notify.When(n => n.PdfSaved(Arg.Any<string>())).Do(_ => throw new InvalidOperationException("boom"));
        using var service = CreateService(notify);
        service.Start();
        Assert.True(service.IsActive, service.StatusText);

        DropImage("page.png");
        await WaitUntil(() => service.ProcessedCount + service.FailedCount > 0);

        Assert.Equal(1, service.FailedCount);
        Assert.True(File.Exists(Path.Combine(_watch, "failed", "page.png")));
        _errorOutput.DidNotReceiveWithAnyArgs().DisplayError(default(string)!, default(Exception)!);
        _errorOutput.DidNotReceiveWithAnyArgs().DisplayError(default(string)!);
    }
}
