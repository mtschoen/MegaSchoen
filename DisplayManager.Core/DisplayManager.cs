using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using DisplayManager.Core.Models;

namespace DisplayManager.Core;

/// <summary>
/// Result of applying a display configuration.
/// </summary>
public class ApplyResult
{
    public bool Success { get; set; }
    public bool Deferred { get; set; }
    public TimeSpan RetryAfter { get; set; }
    public List<string> Errors { get; set; } = [];
    public List<string> Applied { get; set; } = [];
}

public static class DisplayManager
{
    static readonly DisplayApplyCooldown ApplyCooldown = new(
        TimeProvider.System,
        TimeSpan.FromSeconds(15),
        DisplayApplyCooldown.DefaultSharedStatePath);

    [DllImport("DisplayManagerNative.dll")]
    static extern int GetAllDisplaysJson(byte[] buffer, int bufferSize);

    [DllImport("DisplayManagerNative.dll", EntryPoint = "ApplyConfiguration", CharSet = CharSet.Ansi, BestFitMapping = false, ThrowOnUnmappableChar = true)]
    static extern int ApplyConfigurationNative([MarshalAs(UnmanagedType.LPStr)] string activeDevicesJson);

    [DllImport("DisplayManagerNative.dll")]
    static extern int GetSupportedModesJson(int edidManufactureId, int edidProductCodeId, byte[] buffer, int bufferSize);

    static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };
    static readonly DisplayApplyGate _applyGate = new(
        TimeSpan.FromSeconds(1.5),
        () => Stopwatch.GetElapsedTime(0),
        DiagnosticLog.Log);

    public static List<DisplayInfo> GetAllDisplays()
    {
        const int bufferSize = 256 * 1024; // 256KB buffer
        var buffer = new byte[bufferSize];

        try
        {
            var result = GetAllDisplaysJson(buffer, bufferSize);
            if (result < 0)
            {
                DiagnosticLog.Log(
                    $"DisplayManager.GetAllDisplays: native enumeration failed with code {result}.");
                return [];
            }

            var jsonString = System.Text.Encoding.UTF8.GetString(buffer, 0, result);
            var displays = JsonSerializer.Deserialize<DisplayInfo[]>(jsonString, JsonOptions);
            return displays?.ToList() ?? [];
        }
        catch (JsonException exception)
        {
            // Malformed JSON from the native layer: degrade gracefully. Any
            // other (unexpected) failure propagates so it stays diagnosable.
            DiagnosticLog.Log($"DisplayManager.GetAllDisplays: malformed native display JSON: {exception.Message}");
            return [];
        }
    }

    public static string GetRawDisplayJson()
    {
        const int bufferSize = 256 * 1024; // 256KB buffer
        var buffer = new byte[bufferSize];

        try
        {
            var result = GetAllDisplaysJson(buffer, bufferSize);
            if (result < 0)
            {
                return $"Error: Native call failed. Error code: {result}";
            }

            return System.Text.Encoding.UTF8.GetString(buffer, 0, result);
        }
        catch (Exception ex)
        {
            return $"Error getting raw JSON: {ex.Message}";
        }
    }

    /// <summary>
    /// Enumerates the supported display modes for a monitor identified by EDID.
    /// Returns an empty list if the monitor is not currently active, if the native
    /// library or export is unavailable, or on query/JSON failure.
    /// </summary>
    public static List<DisplayMode> GetSupportedModes(int edidManufactureId, int edidProductCodeId) =>
        GetSupportedModes(edidManufactureId, edidProductCodeId, GetSupportedModesJson);

    internal static List<DisplayMode> GetSupportedModes(
        int edidManufactureId,
        int edidProductCodeId,
        Func<int, int, byte[], int, int> enumerateModes)
    {
        const int bufferSize = 64 * 1024;
        var buffer = new byte[bufferSize];
        try
        {
            var result = enumerateModes(edidManufactureId, edidProductCodeId, buffer, bufferSize);
            if (result <= 0)
            {
                DiagnosticLog.Log(
                    $"DisplayManager.GetSupportedModes(edid {edidManufactureId}/{edidProductCodeId}): native enumeration failed with code {result}.");
                return [];
            }
            var jsonString = System.Text.Encoding.UTF8.GetString(buffer, 0, result);
            var modes = JsonSerializer.Deserialize<DisplayMode[]>(jsonString, JsonOptions);
            return modes?.ToList() ?? [];
        }
        catch (Exception exception) when (exception is JsonException or
            EntryPointNotFoundException or DllNotFoundException)
        {
            DiagnosticLog.Log(
                $"DisplayManager.GetSupportedModes(edid {edidManufactureId}/{edidProductCodeId}): {exception.GetType().Name}: {exception.Message}");
            return [];
        }
    }

    /// <summary>
    /// Starts the display-apply safety cooldown after Windows reports a system resume.
    /// </summary>
    public static void RecordSystemResume()
    {
        ApplyCooldown.RecordResume();
        DiagnosticLog.Log($"DisplayManager: system resumed; display applies paused for {ApplyCooldown.Cooldown.TotalSeconds:0} seconds.");
    }

    /// <summary>
    /// Apply a display configuration. All displays in the list will be enabled,
    /// all displays NOT in the list will be disabled.
    /// Requests are dropped while another apply is running and for 1.5 seconds
    /// afterward so native topology changes cannot overlap.
    /// </summary>
    /// <param name="displays">Display configurations that should be active</param>
    /// <returns>Result with success status and any errors</returns>
    public static ApplyResult ApplyConfiguration(IEnumerable<SavedDisplayConfig> displays) =>
        _applyGate.Apply(() => ApplyConfiguration(displays, ApplyCooldown, ApplyConfigurationNative));

    internal static ApplyResult ApplyConfiguration(
        IEnumerable<SavedDisplayConfig> displays,
        DisplayApplyCooldown applyCooldown,
        Func<string, int> applyNative)
    {
        var result = new ApplyResult { Success = true };
        var displayList = displays.ToList();
        var remainingCooldown = applyCooldown.GetRemainingCooldown();
        if (remainingCooldown > TimeSpan.Zero)
        {
            var seconds = Math.Max(1, (int)Math.Ceiling(remainingCooldown.TotalSeconds));
            var message = $"Display apply deferred for {seconds} seconds after system resume while display drivers reinitialize.";
            DiagnosticLog.Log($"DisplayManager.ApplyConfiguration: {message}");
            return new ApplyResult
            {
                Success = false,
                Deferred = true,
                RetryAfter = remainingCooldown,
                Errors = [message]
            };
        }

        try
        {
            // Serialize full display config to JSON array
            var json = JsonSerializer.Serialize(displayList, JsonOptions);

            // Call the native function
            var nativeResult = applyNative(json);

            if (nativeResult == 0)
            {
                var names = string.Join(", ", displayList.Select(d => d.MonitorName));
                result.Applied.Add($"Applied configuration: {names}");
            }
            else
            {
                result.Success = false;
                // Native encodes each failure stage as -(stageBase) - win32error, stage bases 100 apart:
                // 100 = GetDisplayConfigBufferSizes, 200 = QueryDisplayConfig, 300 = SetDisplayConfig (Step 1
                // topology activation), 400 = SetDisplayConfig (Step 2 positioning). Arms are bounded to their
                // 100-wide band so a stage's win32error (<100 in practice) can't bleed into a neighbouring
                // stage's message; an out-of-band code falls through to "Unknown" rather than being mislabeled.
                var errorMessage = nativeResult switch
                {
                    -1 => "Invalid parameter (null JSON)",
                    -2 => "JSON is not an array",
                    -3 => "JSON parse error",
                    _ when nativeResult is <= -400 and > -500 => $"Monitors activated, but positioning failed: SetDisplayConfig error {-(nativeResult + 400)}",
                    _ when nativeResult is <= -300 and > -400 => $"SetDisplayConfig failed with error {-(nativeResult + 300)}",
                    _ when nativeResult is <= -200 and > -300 => $"QueryDisplayConfig failed with error {-(nativeResult + 200)}",
                    _ when nativeResult is <= -100 and > -200 => $"GetDisplayConfigBufferSizes failed with error {-(nativeResult + 100)}",
                    _ => $"Unknown error: {nativeResult}"
                };
                result.Errors.Add(errorMessage);
            }
        }
        catch (DllNotFoundException)
        {
            result.Success = false;
            result.Errors.Add("DisplayManagerNative.dll not found");
        }
        catch (Exception ex)
        {
            result.Success = false;
            result.Errors.Add($"Exception: {ex.Message}");
        }

        return result;
    }
}
