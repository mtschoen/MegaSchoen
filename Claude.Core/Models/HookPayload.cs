using System.Text.Json.Serialization;

namespace Claude.Core.Models;

public sealed class HookPayload
{
    [JsonPropertyName("harness")]
    public string Harness { get; set; } = "claude";

    [JsonPropertyName("process_id")]
    public uint? ProcessId { get; set; }

    [JsonPropertyName("process_started_at")]
    public DateTimeOffset? ProcessStartedAt { get; set; }

    [JsonPropertyName("turn_id")]
    public string? TurnId { get; set; }

    [JsonPropertyName("session_id")]
    public string? SessionId { get; set; }

    [JsonPropertyName("transcript_path")]
    public string? TranscriptPath { get; set; }

    [JsonPropertyName("cwd")]
    public string? Cwd { get; set; }

    [JsonPropertyName("permission_mode")]
    public string? PermissionMode { get; set; }

    [JsonPropertyName("hook_event_name")]
    public string? HookEventName { get; set; }

    [JsonPropertyName("notification_type")]
    public string? NotificationType { get; set; }

    [JsonPropertyName("message")]
    public string? Message { get; set; }
}
