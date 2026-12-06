namespace Claude.Core;

public enum AttentionAlertKind
{
    PermissionPrompt,
    AwaitingInput
}

// Playback seam for session attention alerts. Implementations must return
// quickly and must never throw into the dashboard.
public interface IAttentionSoundPlayer
{
    void Play(AttentionAlertKind kind);
}

public sealed class NullAttentionSoundPlayer : IAttentionSoundPlayer
{
    public void Play(AttentionAlertKind kind)
    {
    }
}
