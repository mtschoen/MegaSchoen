namespace Claude.Core.Tests;

[TestClass]
public class AttentionSoundPlayerAndSettingsTests
{
    readonly List<(int Frequency, int Duration)> _beeps = [];
    readonly List<string> _logged = [];

    ConsoleBeepAttentionSoundPlayer CreatePlayer(bool supported = true, Action<int, int>? beep = null) =>
        new(
            beep ?? ((frequency, duration) => _beeps.Add((frequency, duration))),
            () => supported,
            work => work(),
            _logged.Add);

    [TestMethod]
    public void Player_PermissionIsTheHighShortBeep()
    {
        CreatePlayer().Play(AttentionAlertKind.PermissionPrompt);

        CollectionAssert.AreEqual(new[] { (1320, 200) }, _beeps.ToArray());
    }

    [TestMethod]
    public void Player_AwaitingInputIsTheLowerBeep()
    {
        CreatePlayer().Play(AttentionAlertKind.AwaitingInput);

        CollectionAssert.AreEqual(new[] { (880, 250) }, _beeps.ToArray());
    }

    [TestMethod]
    public void Player_UnsupportedPlatformDoesNothing()
    {
        CreatePlayer(supported: false).Play(AttentionAlertKind.PermissionPrompt);

        Assert.IsEmpty(_beeps);
    }

    [TestMethod]
    public void Player_BeepFailureIsLoggedNotThrown()
    {
        CreatePlayer(beep: (_, _) => throw new InvalidOperationException("no device")).Play(AttentionAlertKind.PermissionPrompt);

        Assert.HasCount(1, _logged);
    }

    [TestMethod]
    public void NullPlayer_DoesNothing() =>
        new NullAttentionSoundPlayer().Play(AttentionAlertKind.AwaitingInput);

    [TestMethod]
    public void Settings_DefaultIsOffAndRoundTrips()
    {
        var directory = Path.Combine(Path.GetTempPath(), "attention-" + Guid.NewGuid().ToString("N"));
        try
        {
            var settings = new AttentionSoundSettings(Path.Combine(directory, "nested", "attention-sound.json"));
            Assert.IsFalse(settings.Load());

            settings.Save(true);
            Assert.IsTrue(settings.Load());

            settings.Save(false);
            Assert.IsFalse(settings.Load());
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    [TestMethod]
    public void Settings_CorruptFileReadsAsOff()
    {
        var file = Path.Combine(Path.GetTempPath(), "attention-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            File.WriteAllText(file, "{not json");
            Assert.IsFalse(new AttentionSoundSettings(file).Load());
        }
        finally
        {
            File.Delete(file);
        }
    }

    [TestMethod]
    public void Settings_DefaultPathLivesInTheAppDataDirectory() =>
        Assert.AreEqual(Paths.AppDataDirectory, Path.GetDirectoryName(AttentionSoundSettings.DefaultPath));
}
