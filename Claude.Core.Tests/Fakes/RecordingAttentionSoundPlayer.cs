namespace Claude.Core.Tests.Fakes;

// Records alerts instead of making noise, so no test ever reaches a real speaker.
sealed class RecordingAttentionSoundPlayer : IAttentionSoundPlayer
{
    readonly object _lock = new();
    readonly List<AttentionAlertKind> _played = [];

    public IReadOnlyList<AttentionAlertKind> Played
    {
        get
        {
            lock (_lock)
            {
                return _played.ToList();
            }
        }
    }

    public void Play(AttentionAlertKind kind)
    {
        lock (_lock)
        {
            _played.Add(kind);
        }
    }
}
