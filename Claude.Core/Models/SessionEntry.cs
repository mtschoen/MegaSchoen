using System.Text.Json.Serialization;

namespace Claude.Core.Models;

public sealed class SessionEntry
{
    [JsonPropertyName("harness")]
    public string Harness { get; set; } = "claude";

    [JsonPropertyName("processId")]
    public uint? ProcessId { get; set; }

    [JsonPropertyName("processStartedAt")]
    public DateTimeOffset? ProcessStartedAt { get; set; }

    [JsonPropertyName("turnId")]
    public string? TurnId { get; set; }

    [JsonPropertyName("cwd")]
    public string Cwd { get; set; } = "";

    [JsonPropertyName("transcriptPath")]
    public string? TranscriptPath { get; set; }

    [JsonPropertyName("notifiedAt")]
    public DateTimeOffset NotifiedAt { get; set; }

    [JsonPropertyName("message")]
    public string? Message { get; set; }

    [JsonPropertyName("reason")]
    public WaitingReason Reason { get; set; } = WaitingReason.Permission;

    [JsonPropertyName("mode")]
    public SessionMode Mode { get; set; }
}
