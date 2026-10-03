using System.Text;
using System.Text.Json;
using Claude.Core.Models;

namespace Claude.Core;

public static class CodexTranscriptReader
{
    const int MaximumTailBytes = 256 * 1024;

    public static SessionState Classify(SessionEntry entry)
    {
        var fallback = entry.Reason == WaitingReason.AwaitingInput
            ? SessionState.AwaitingInput : SessionState.Working;
        if (string.IsNullOrEmpty(entry.TranscriptPath))
        {
            return fallback;
        }
        try
        {
            using var stream = new FileStream(entry.TranscriptPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var length = stream.Length;
            var offset = Math.Max(0, length - MaximumTailBytes);
            stream.Position = offset;
            var buffer = new byte[(int)(length - offset)];
            var count = stream.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false);
            var lines = Encoding.UTF8.GetString(buffer, 0, count).Split('\n');
            for (var index = lines.Length - 1; index >= (offset > 0 ? 1 : 0); index--)
            {
                if (ReadState(lines[index], entry.NotifiedAt) is { } state)
                {
                    return state;
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Logger.Log($"Codex transcript unavailable: {exception.Message}");
        }
        return fallback;
    }

    static SessionState? ReadState(string line, DateTimeOffset notifiedAt)
    {
        if (string.IsNullOrWhiteSpace(line))
        {
            return null;
        }
        try
        {
            using var document = JsonDocument.Parse(line);
            var root = document.RootElement;
            if (Text(root, "timestamp") is not { } timestamp
                || !DateTimeOffset.TryParse(timestamp, out var recordedAt)
                || recordedAt <= notifiedAt
                || root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("payload", out var payload))
            {
                return null;
            }
            return Text(root, "type") switch
            {
                "event_msg" => Text(payload, "type") switch
                {
                    "task_complete" or "turn_complete" or "turn_aborted" => SessionState.AwaitingInput,
                    "task_started" or "turn_started" or "user_message" => SessionState.Working,
                    _ => null
                },
                "response_item" => Text(payload, "type") switch
                {
                    "function_call" or "function_call_output" or "custom_tool_call" or "custom_tool_call_output" => SessionState.Working,
                    "message" when Text(payload, "role") == "user" => SessionState.Working,
                    "message" when Text(payload, "role") == "assistant" && Text(payload, "phase") == "final_answer" => SessionState.AwaitingInput,
                    "message" when Text(payload, "role") == "assistant" => SessionState.Working,
                    _ => null
                },
                _ => null
            };
        }
        catch (JsonException)
        {
            return null;
        }
    }

    static string? Text(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object
        && element.TryGetProperty(name, out var value)
        && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
