using DisplayManager.Core.Models;
using DisplayManager.Core.Services;
using MegaSchoen.ViewModels;

namespace MegaSchoen.UITests;

[TestClass]
public sealed class LayoutEditorModesTests
{
    sealed class ModeFailureState
    {
        public bool Broken { get; set; } = true;
    }

    string _directory = "";
    string? _previousDirectory;

    [TestInitialize]
    public void Initialize()
    {
        _directory = Path.Combine(Path.GetTempPath(), "MegaSchoen-modes-" + Guid.NewGuid());
        _previousDirectory = Environment.GetEnvironmentVariable("MEGASCHOEN_PROFILE_DATA_DIRECTORY");
        Environment.SetEnvironmentVariable("MEGASCHOEN_PROFILE_DATA_DIRECTORY", _directory);
    }

    [TestCleanup]
    public void Cleanup()
    {
        Environment.SetEnvironmentVariable("MEGASCHOEN_PROFILE_DATA_DIRECTORY", _previousDirectory);
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, true);
        }
    }

    [TestMethod]
    [DataRow("entry")]
    [DataRow("library")]
    [DataRow("provider")]
    [DataRow("empty")]
    public async Task InitializationSurvivesModesFailureAndRecovers(string failure)
    {
        var state = new ModeFailureState();
        var expected = new DisplayMode { Width = 1920, Height = 1080, RefreshRate = 60 };
        var preset = new SavedDisplayProfile
        {
            Name = "Test layout",
            Displays = [new SavedDisplayConfig
            {
                EdidManufactureId = 10, EdidProductCodeId = 20,
                Width = 1920, Height = 1080, IsPrimary = true
            }]
        };
        var commitService = new LayoutCommitService(
            apply: _ => throw new AssertFailedException("Must not apply to hardware."),
            compare: _ => throw new AssertFailedException("Must not compare live hardware."),
            presetExists: _ => Task.FromResult(false));
        var viewModel = new LayoutEditorViewModel(preset,
            new LayoutDraftStore(_directory), commitService,
            modesProvider: (manufacturer, product) =>
            {
                Assert.AreEqual(10, manufacturer);
                Assert.AreEqual(20, product);
                if (!state.Broken)
                {
                    return [expected];
                }
                return failure switch
                {
                    "entry" => throw new EntryPointNotFoundException("missing export"),
                    "library" => throw new DllNotFoundException("missing library"),
                    "provider" => throw new InvalidOperationException("query failed"),
                    _ => []
                };
            },
            liveDisplaysProvider: () => []);

        await viewModel.Initialization;
        Assert.IsNotNull(viewModel.Selected);
        Assert.IsEmpty(viewModel.AvailableModes);
        Assert.IsFalse(viewModel.HasAvailableModes);
        Assert.IsTrue(viewModel.HasModesMessage);
        StringAssert.Contains(viewModel.ModesMessage, "unavailable");
        viewModel.Status = "Unrelated editor status";
        Assert.IsTrue(viewModel.HasModesMessage);
        Assert.IsFalse(viewModel.CanCommit);

        var changed = new HashSet<string?>();
        viewModel.PropertyChanged += (_, arguments) => changed.Add(arguments.PropertyName);
        state.Broken = false;
        viewModel.Selected = viewModel.Monitors[0];
        Assert.HasCount(1, viewModel.AvailableModes);
        Assert.AreSame(expected, viewModel.AvailableModes[0]);
        Assert.IsTrue(viewModel.HasAvailableModes);
        Assert.IsFalse(viewModel.HasModesMessage);
        Assert.Contains(nameof(viewModel.HasAvailableModes), changed);
        Assert.Contains(nameof(viewModel.ModesMessage), changed);
        Assert.Contains(nameof(viewModel.HasModesMessage), changed);

        state.Broken = true;
        viewModel.Selected = viewModel.Monitors[0];
        Assert.IsEmpty(viewModel.AvailableModes);
        Assert.IsFalse(viewModel.HasAvailableModes);
        Assert.IsTrue(viewModel.HasModesMessage);
        viewModel.Selected = null;
        Assert.IsEmpty(viewModel.AvailableModes);
        Assert.IsFalse(viewModel.HasAvailableModes);
        Assert.IsFalse(viewModel.HasModesMessage);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task MissingNativeLibraryDuringAddableQueryDoesNotAbortOpening(bool missingExport)
    {
        var preset = new SavedDisplayProfile
        {
            Displays = [new SavedDisplayConfig { Width = 1920, Height = 1080 }]
        };
        var viewModel = new LayoutEditorViewModel(preset,
            new LayoutDraftStore(_directory),
            new LayoutCommitService(
                apply: _ => throw new AssertFailedException("No native apply allowed."),
                compare: _ => throw new AssertFailedException("No native comparison allowed.")),
            modesProvider: (_, _) => [],
            liveDisplaysProvider: () => throw (missingExport
                ? new EntryPointNotFoundException("missing enumeration export")
                : new DllNotFoundException("missing library")));
        await viewModel.Initialization;
        Assert.IsNotNull(viewModel.Selected);
        Assert.IsEmpty(viewModel.AddableMonitors);
        Assert.IsFalse(viewModel.HasAvailableModes);
        Assert.IsTrue(viewModel.HasModesMessage);
    }
}
