namespace Claude.Core;

// Windows playback via Console.Beep, which blocks for the tone's duration, so it
// always runs off the caller's thread. Every seam is injectable so tests never
// reach a speaker; the parameterless constructor wires the real ones.
public sealed class ConsoleBeepAttentionSoundPlayer : IAttentionSoundPlayer
{
    public const int PermissionFrequencyHertz = 1320;
    public const int PermissionDurationMilliseconds = 200;
    public const int AwaitingInputFrequencyHertz = 880;
    public const int AwaitingInputDurationMilliseconds = 250;

    readonly Action<int, int> _beep;
    readonly Func<bool> _isSupported;
    readonly Action<Action> _runInBackground;
    readonly Action<string> _log;
    readonly object _playbackLock = new();

    public ConsoleBeepAttentionSoundPlayer()
        : this(
            (frequency, duration) =>
            {
                if (OperatingSystem.IsWindows())
                {
                    Console.Beep(frequency, duration);
                }
            },
            OperatingSystem.IsWindows,
            work => _ = Task.Run(work),
            Logger.Log)
    {
    }

    public ConsoleBeepAttentionSoundPlayer(
        Action<int, int> beep,
        Func<bool> isSupported,
        Action<Action> runInBackground,
        Action<string> log)
    {
        _beep = beep;
        _isSupported = isSupported;
        _runInBackground = runInBackground;
        _log = log;
    }

    public void Play(AttentionAlertKind kind)
    {
        if (!_isSupported())
        {
            return;
        }

        var (frequency, duration) = kind == AttentionAlertKind.PermissionPrompt
            ? (PermissionFrequencyHertz, PermissionDurationMilliseconds)
            : (AwaitingInputFrequencyHertz, AwaitingInputDurationMilliseconds);

        _runInBackground(() =>
        {
            try
            {
                lock (_playbackLock)
                {
                    _beep(frequency, duration);
                }
            }
            catch (Exception exception)
            {
                _log($"ConsoleBeepAttentionSoundPlayer: beep failed: {exception}");
            }
        });
    }
}
