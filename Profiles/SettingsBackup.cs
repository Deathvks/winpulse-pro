using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace WinPulseOptimizer;

public sealed record WinPulseSettingsBackup(
    int FormatVersion,
    DateTimeOffset ExportedAtUtc,
    string AppVersion,
    string ThemeMode,
    string LanguageMode,
    bool AutoGameSwitch,
    bool AutoBatteryChill,
    bool AutoGameOnBattery,
    bool AutoForceDedicatedGpu,
    bool AutoCloseAppsOnGame,
    bool GlobalHotkeysEnabled,
    Dictionary<string, string>? GlobalHotkeys,
    bool SmartGameScheduling,
    bool AdaptiveMemoryEnabled,
    bool? AdaptiveMemoryAutomatic,
    List<string> AdaptiveMemoryApps,
    List<string> IncludedGameExecutables,
    List<string> ExcludedGameExecutables,
    List<string> ExcludedBackgroundExecutables,
    List<GameProfile> GameProfiles);

internal static class SettingsBackup
{
    internal const int CurrentFormatVersion = 1;
    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };

    internal static WinPulseSettingsBackup CreateSnapshot(AuditStore store, string appVersion) =>
        new(
            CurrentFormatVersion,
            DateTimeOffset.UtcNow,
            appVersion,
            ThemeManager.SerializeMode(ThemeManager.ParseMode(store.ThemeMode)),
            LocalizationManager.SerializeMode(LocalizationManager.ParseMode(store.LanguageMode)),
            store.AutoGameSwitch,
            store.AutoBatteryChill,
            store.AutoGameOnBattery,
            store.AutoForceDedicatedGpu,
            store.AutoCloseAppsOnGame,
            store.GlobalHotkeysEnabled,
            store.GlobalHotkeys != null ? new Dictionary<string, string>(store.GlobalHotkeys, StringComparer.OrdinalIgnoreCase) : null,
            store.SmartGameScheduling,
            store.AdaptiveMemoryEnabled,
            store.AdaptiveMemoryAutomatic,
            CleanList(store.AdaptiveMemoryApps),
            CleanList(store.IncludedGameExecutables),
            CleanList(store.ExcludedGameExecutables),
            CleanList(store.ExcludedBackgroundExecutables),
            store.GameProfiles?.ToList() ?? new List<GameProfile>());

    internal static string Serialize(WinPulseSettingsBackup backup) =>
        JsonSerializer.Serialize(backup, JsonOpts);

    internal static WinPulseSettingsBackup? TryDeserialize(string json, out string error)
    {
        error = "";
        try
        {
            var backup = JsonSerializer.Deserialize<WinPulseSettingsBackup>(json, JsonOpts);
            if (backup == null)
            {
                error = "El archivo está vacío o no tiene formato válido.";
                return null;
            }
            if (backup.FormatVersion != CurrentFormatVersion)
            {
                error = $"Versión de copia no compatible ({backup.FormatVersion}).";
                return null;
            }
            return backup;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return null;
        }
    }

    internal static void ApplyToStore(WinPulseSettingsBackup backup, AuditStore target)
    {
        target.ThemeMode = ThemeManager.SerializeMode(ThemeManager.ParseMode(backup.ThemeMode));
        target.LanguageMode = LocalizationManager.SerializeMode(LocalizationManager.ParseMode(backup.LanguageMode));
        target.AutoGameSwitch = backup.AutoGameSwitch;
        target.AutoBatteryChill = backup.AutoBatteryChill;
        target.AutoGameOnBattery = backup.AutoGameOnBattery;
        target.AutoForceDedicatedGpu = backup.AutoForceDedicatedGpu;
        target.AutoCloseAppsOnGame = backup.AutoCloseAppsOnGame;
        target.GlobalHotkeysEnabled = backup.GlobalHotkeysEnabled;
        target.SmartGameScheduling = backup.SmartGameScheduling;
        target.AdaptiveMemoryEnabled = backup.AdaptiveMemoryEnabled;
        target.AdaptiveMemoryAutomatic = backup.AdaptiveMemoryAutomatic;
        target.AdaptiveMemoryApps = CleanList(backup.AdaptiveMemoryApps);
        target.IncludedGameExecutables = CleanList(backup.IncludedGameExecutables);
        target.ExcludedGameExecutables = CleanList(backup.ExcludedGameExecutables);
        target.ExcludedBackgroundExecutables = CleanList(backup.ExcludedBackgroundExecutables);
        target.GameProfiles = (backup.GameProfiles ?? new List<GameProfile>())
            .Where(p => p != null && !string.IsNullOrWhiteSpace(p.Name))
            .ToList();

        var sanitizedHotkeys = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (backup.GlobalHotkeys != null)
        {
            foreach (var (actionName, chord) in backup.GlobalHotkeys)
            {
                if (Enum.TryParse<GlobalHotkeyAction>(actionName, out _) &&
                    GlobalHotkeys.TryParseChord(chord, out _, out _, out string normalized))
                {
                    sanitizedHotkeys[actionName] = normalized;
                }
            }
        }

        var built = GlobalHotkeys.BuildBindings(sanitizedHotkeys);
        target.GlobalHotkeys = GlobalHotkeys.FindDuplicateChords(built).Length == 0 && sanitizedHotkeys.Count > 0
            ? sanitizedHotkeys
            : null;
    }

    internal static void ExportToFile(AuditStore store, string appVersion, string filePath)
    {
        var snapshot = CreateSnapshot(store, appVersion);
        File.WriteAllText(filePath, Serialize(snapshot));
    }

    private static List<string> CleanList(IEnumerable<string>? items) =>
        (items ?? Array.Empty<string>())
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Select(s => s.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
}
