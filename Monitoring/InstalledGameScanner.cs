using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace WinPulseOptimizer;

internal sealed record InstalledGameEntry(
    string Name,
    string Source,
    string ExecutablePath)
{
    public string FileName => Path.GetFileName(ExecutablePath);
}

internal static partial class InstalledGameScanner
{
    private static readonly string[] IgnoredFolderNames =
    [
        "_CommonRedist", "CommonRedist", "Redist", "DirectX", "Installer", "Installers",
        "EasyAntiCheat", "BattlEye", "Support", "CrashReport", "CrashHandler", "__Installer",
        "VCRedist", "DotNet", "Prerequisites", "Bonus", "Soundtrack", "Artbook"
    ];

    private static readonly string[] ExcludedExeTokens =
    [
        "unins", "uninstall", "setup", "redist", "vcredist", "dxsetup", "dxwebsetup",
        "prereq", "crash", "handler", "reporter", "updater", "update", "easyanticheat",
        "battleye", "dotnet", "webview", "cefsharp", "cefprocess", "python", "node",
        "vc_redist", "oalinst", "physx", "touchup", "activationui", "cleanup",
        "steamerrorreporter", "unitycrashhandler", "ue4prereq", "ueprereq",
        "modmanager", "editor", "benchmark", "dedicatedserver", "server"
    ];

    private static readonly string[] IgnoredSteamNames =
    [
        "Steamworks Common Redistributables",
        "Steam Linux Runtime",
        "Proton ",
        "SteamVR",
        "Wallpaper Engine",
        "Lossless Scaling"
    ];

    internal static List<InstalledGameEntry> ScanInstalledGames()
    {
        var found = new Dictionary<string, InstalledGameEntry>(StringComparer.OrdinalIgnoreCase);

        void Add(InstalledGameEntry entry)
        {
            if (string.IsNullOrWhiteSpace(entry.Name) || string.IsNullOrWhiteSpace(entry.ExecutablePath))
                return;
            if (!File.Exists(entry.ExecutablePath))
                return;
            found.TryAdd(entry.ExecutablePath, entry);
        }

        try { foreach (var g in ScanSteam()) Add(g); } catch { }
        try { foreach (var g in ScanEpic()) Add(g); } catch { }
        try { foreach (var g in ScanUbisoft()) Add(g); } catch { }
        try { foreach (var g in ScanGog()) Add(g); } catch { }

        return found.Values
            .OrderBy(g => g.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(g => g.Source, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    internal static string[] ParseSteamLibraryFolders(string vdfText)
    {
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match match in VdfPathRegex().Matches(vdfText))
        {
            string raw = match.Groups[1].Value.Replace(@"\\", @"\").Trim();
            if (!string.IsNullOrWhiteSpace(raw))
                paths.Add(raw);
        }
        return paths.ToArray();
    }

    internal static (string? Name, string? InstallDir) ParseSteamAppManifest(string acfText)
    {
        string? name = MatchVdfField(acfText, "name");
        string? installDir = MatchVdfField(acfText, "installdir");
        return (name, installDir);
    }

    private static string? MatchVdfField(string text, string key)
    {
        var match = Regex.Match(text, $"\"{Regex.Escape(key)}\"\\s+\"([^\"]+)\"", RegexOptions.IgnoreCase);
        return match.Success ? match.Groups[1].Value.Replace(@"\\", @"\").Trim() : null;
    }

    private static IEnumerable<InstalledGameEntry> ScanSteam()
    {
        var steamRoots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        TryAddRegistryDir(steamRoots, Registry.CurrentUser, @"Software\Valve\Steam", "SteamPath");
        TryAddRegistryDir(steamRoots, Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath");
        TryAddRegistryDir(steamRoots, Registry.LocalMachine, @"SOFTWARE\Valve\Steam", "InstallPath");
        string defaultSteam = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam");
        if (Directory.Exists(defaultSteam)) steamRoots.Add(defaultSteam);

        var libraries = new HashSet<string>(steamRoots, StringComparer.OrdinalIgnoreCase);
        foreach (string root in steamRoots)
        {
            string vdfPath = Path.Combine(root, "steamapps", "libraryfolders.vdf");
            if (!File.Exists(vdfPath)) continue;
            try
            {
                foreach (string lib in ParseSteamLibraryFolders(File.ReadAllText(vdfPath)))
                    libraries.Add(lib);
            }
            catch { }
        }

        foreach (string library in libraries)
        {
            string steamApps = Path.Combine(library, "steamapps");
            if (!Directory.Exists(steamApps)) continue;
            string commonDir = Path.Combine(steamApps, "common");

            IEnumerable<string> manifests;
            try { manifests = Directory.EnumerateFiles(steamApps, "appmanifest_*.acf"); }
            catch { continue; }

            foreach (string manifest in manifests)
            {
                string? name = null;
                string? installDir = null;
                try { (name, installDir) = ParseSteamAppManifest(File.ReadAllText(manifest)); }
                catch { continue; }

                if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(installDir)) continue;
                if (IgnoredSteamNames.Any(ignored => name.StartsWith(ignored, StringComparison.OrdinalIgnoreCase)))
                    continue;

                string gameDir = Path.Combine(commonDir, installDir);
                if (!Directory.Exists(gameDir)) continue;

                string? exe = SelectBestExecutable(gameDir, name);
                if (exe != null)
                    yield return new InstalledGameEntry(name, "Steam", exe);
            }
        }
    }

    private static IEnumerable<InstalledGameEntry> ScanEpic()
    {
        string manifestsDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            "Epic", "EpicGamesLauncher", "Data", "Manifests");
        if (!Directory.Exists(manifestsDir)) yield break;

        IEnumerable<string> items;
        try { items = Directory.EnumerateFiles(manifestsDir, "*.item"); }
        catch { yield break; }

        foreach (string itemPath in items)
        {
            string? displayName = null;
            string? installLocation = null;
            string? launchExecutable = null;
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(itemPath));
                var root = doc.RootElement;
                if (root.TryGetProperty("DisplayName", out var nameEl) && nameEl.ValueKind == JsonValueKind.String)
                    displayName = nameEl.GetString();
                if (root.TryGetProperty("InstallLocation", out var dirEl) && dirEl.ValueKind == JsonValueKind.String)
                    installLocation = dirEl.GetString();
                if (root.TryGetProperty("LaunchExecutable", out var exeEl) && exeEl.ValueKind == JsonValueKind.String)
                    launchExecutable = exeEl.GetString();
            }
            catch { continue; }

            if (string.IsNullOrWhiteSpace(displayName) || string.IsNullOrWhiteSpace(installLocation) ||
                !Directory.Exists(installLocation))
                continue;

            string? exe = SelectBestExecutable(installLocation, displayName, launchExecutable);
            if (exe != null)
                yield return new InstalledGameEntry(displayName.Trim(), "Epic", exe);
        }
    }

    private static IEnumerable<InstalledGameEntry> ScanUbisoft()
    {
        using var installs = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\Ubisoft\Launcher\Installs");
        if (installs == null) yield break;

        foreach (string subName in installs.GetSubKeyNames())
        {
            string? installDir = null;
            try
            {
                using var key = installs.OpenSubKey(subName);
                installDir = key?.GetValue("InstallDir") as string;
            }
            catch { continue; }

            if (string.IsNullOrWhiteSpace(installDir)) continue;
            installDir = installDir.Replace('/', Path.DirectorySeparatorChar).TrimEnd(Path.DirectorySeparatorChar);
            if (!Directory.Exists(installDir)) continue;

            string name = Path.GetFileName(installDir);
            if (string.IsNullOrWhiteSpace(name)) continue;

            string? exe = SelectBestExecutable(installDir, name);
            if (exe != null)
                yield return new InstalledGameEntry(name, "Ubisoft", exe);
        }
    }

    private static IEnumerable<InstalledGameEntry> ScanGog()
    {
        using var games = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\GOG.com\Games");
        if (games == null) yield break;

        foreach (string subName in games.GetSubKeyNames())
        {
            string? name = null;
            string? path = null;
            string? exeValue = null;
            try
            {
                using var key = games.OpenSubKey(subName);
                name = key?.GetValue("gameName") as string;
                path = key?.GetValue("path") as string;
                exeValue = key?.GetValue("exe") as string;
            }
            catch { continue; }

            if (string.IsNullOrWhiteSpace(name)) continue;
            if (!string.IsNullOrWhiteSpace(exeValue) && File.Exists(exeValue))
            {
                yield return new InstalledGameEntry(name.Trim(), "GOG", exeValue);
                continue;
            }
            if (!string.IsNullOrWhiteSpace(path) && Directory.Exists(path))
            {
                string? exe = SelectBestExecutable(path, name);
                if (exe != null)
                    yield return new InstalledGameEntry(name.Trim(), "GOG", exe);
            }
        }
    }

    internal static bool IsExcludedHelperExecutable(string fileName)
    {
        string lower = Path.GetFileNameWithoutExtension(fileName).ToLowerInvariant();
        if (string.IsNullOrEmpty(lower)) return true;
        return ExcludedExeTokens.Any(token => lower.Contains(token, StringComparison.Ordinal));
    }

    internal static int ScoreExecutableCandidate(string relativePath, string gameName, long fileSizeBytes)
    {
        string fileName = Path.GetFileNameWithoutExtension(relativePath);
        if (IsExcludedHelperExecutable(fileName)) return int.MinValue;

        string lowerExe = fileName.ToLowerInvariant();
        int score = 0;

        if (lowerExe.EndsWith("-win64-shipping", StringComparison.Ordinal) ||
            lowerExe.EndsWith("-win64-shipping.exe", StringComparison.Ordinal))
            score += 45;

        if (lowerExe.Contains("launcher", StringComparison.Ordinal))
            score -= 20;

        var gameTokens = Tokenize(gameName);
        var exeTokens = Tokenize(fileName);
        int matched = gameTokens.Count(token =>
            exeTokens.Contains(token) || lowerExe.Contains(token, StringComparison.Ordinal));
        score += matched * 18;

        int depth = relativePath.Count(ch => ch is '\\' or '/');
        score -= depth * 2;

        // Real game binaries are usually much larger than stub wrappers.
        double mb = fileSizeBytes / (1024.0 * 1024.0);
        score += (int)Math.Min(35, mb * 0.8);
        return score;
    }

    private static string? SelectBestExecutable(string installDir, string gameName, string? preferredRelativeExe = null)
    {
        if (!string.IsNullOrWhiteSpace(preferredRelativeExe))
        {
            string candidate = Path.IsPathFullyQualified(preferredRelativeExe)
                ? preferredRelativeExe
                : Path.Combine(installDir, preferredRelativeExe.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(candidate) && !IsExcludedHelperExecutable(candidate))
                return Path.GetFullPath(candidate);
        }

        string? bestPath = null;
        int bestScore = int.MinValue;
        foreach (string exePath in EnumerateCandidateExecutables(installDir, maxDepth: 3))
        {
            long size = 0;
            try { size = new FileInfo(exePath).Length; } catch { continue; }
            if (size < 100 * 1024) continue;

            string rel = Path.GetRelativePath(installDir, exePath);
            int score = ScoreExecutableCandidate(rel, gameName, size);
            if (score > bestScore)
            {
                bestScore = score;
                bestPath = exePath;
            }
        }
        return bestPath;
    }

    private static IEnumerable<string> EnumerateCandidateExecutables(string rootDir, int maxDepth)
    {
        var stack = new Stack<(string Dir, int Depth)>();
        stack.Push((rootDir, 0));
        while (stack.Count > 0)
        {
            var (dir, depth) = stack.Pop();
            IEnumerable<string> files;
            try { files = Directory.EnumerateFiles(dir, "*.exe"); }
            catch { continue; }
            foreach (string file in files)
                yield return file;

            if (depth >= maxDepth) continue;
            IEnumerable<string> subDirs;
            try { subDirs = Directory.EnumerateDirectories(dir); }
            catch { continue; }
            foreach (string sub in subDirs)
            {
                string folder = Path.GetFileName(sub);
                if (IgnoredFolderNames.Contains(folder, StringComparer.OrdinalIgnoreCase)) continue;
                stack.Push((sub, depth + 1));
            }
        }
    }

    private static string[] Tokenize(string input) =>
        TokenRegex().Matches(input.ToLowerInvariant())
            .Select(m => m.Value)
            .Where(t => t.Length >= 3 && t is not ("the" or "and" or "for" or "win64" or "shipping" or "edition" or "game"))
            .Distinct()
            .ToArray();

    private static void TryAddRegistryDir(HashSet<string> target, RegistryKey hive, string subKey, string valueName)
    {
        try
        {
            using var key = hive.OpenSubKey(subKey);
            if (key?.GetValue(valueName) is string raw && !string.IsNullOrWhiteSpace(raw))
            {
                string normalized = raw.Replace('/', Path.DirectorySeparatorChar);
                if (Directory.Exists(normalized)) target.Add(normalized);
            }
        }
        catch { }
    }

    [GeneratedRegex("\"path\"\\s+\"([^\"]+)\"", RegexOptions.IgnoreCase)]
    private static partial Regex VdfPathRegex();

    [GeneratedRegex("[a-z0-9]+")]
    private static partial Regex TokenRegex();
}
