using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Input;

namespace WinPulseOptimizer;

internal enum GlobalHotkeyAction
{
    ToggleGameStudy = 1,
    AutoCloseBackground = 2,
    ToggleWindow = 3
}

internal sealed record GlobalHotkeyBinding(
    GlobalHotkeyAction Action,
    uint Modifiers,
    uint VirtualKey,
    string DisplayChord,
    string Description);

internal sealed class GlobalHotkeys : IDisposable
{
    internal const int WmHotKey = 0x0312;
    private const uint ModAlt = 0x0001;
    private const uint ModControl = 0x0002;
    private const uint ModShift = 0x0004;
    private const uint ModWin = 0x0008;
    private const uint ModNoRepeat = 0x4000;

    internal static readonly GlobalHotkeyBinding[] Bindings =
    [
        new(GlobalHotkeyAction.ToggleGameStudy, ModControl | ModAlt, 0x47, "Ctrl+Alt+G", "Alternar Jugar / Estudiar"),
        new(GlobalHotkeyAction.AutoCloseBackground, ModControl | ModAlt, 0x42, "Ctrl+Alt+B", "Auto-cerrar 2.º plano"),
        new(GlobalHotkeyAction.ToggleWindow, ModControl | ModAlt, 0x57, "Ctrl+Alt+W", "Mostrar u ocultar WinPulse")
    ];

    private static readonly Dictionary<string, (uint Vk, string Canonical)> NamedKeys =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["Space"] = (0x20, "Space"),
            ["Tab"] = (0x09, "Tab"),
            ["Enter"] = (0x0D, "Enter"),
            ["Return"] = (0x0D, "Enter"),
            ["Back"] = (0x08, "Backspace"),
            ["Backspace"] = (0x08, "Backspace"),
            ["PageUp"] = (0x21, "PgUp"),
            ["PgUp"] = (0x21, "PgUp"),
            ["Prior"] = (0x21, "PgUp"),
            ["PageDown"] = (0x22, "PgDn"),
            ["PgDn"] = (0x22, "PgDn"),
            ["Next"] = (0x22, "PgDn"),
            ["End"] = (0x23, "End"),
            ["Home"] = (0x24, "Home"),
            ["Left"] = (0x25, "Left"),
            ["Up"] = (0x26, "Up"),
            ["Right"] = (0x27, "Right"),
            ["Down"] = (0x28, "Down"),
            ["Insert"] = (0x2D, "Insert"),
            ["Delete"] = (0x2E, "Delete"),
            ["Del"] = (0x2E, "Delete"),
            ["Pause"] = (0x13, "Pause")
        };

    private readonly IntPtr _hwnd;
    private readonly List<int> _registeredIds = new();

    internal GlobalHotkeys(IntPtr hwnd) => _hwnd = hwnd;

    internal static string GetDefaultChord(GlobalHotkeyAction action) =>
        Bindings.First(b => b.Action == action).DisplayChord;

    internal static string ResolveToggleProfileTarget(string? activeProfileTag) =>
        string.Equals(activeProfileTag, "JUGAR", StringComparison.OrdinalIgnoreCase)
            ? "ESTUDIAR"
            : "JUGAR";

    internal static bool TryParseChord(string? chord, out uint modifiers, out uint virtualKey, out string normalized)
    {
        modifiers = 0;
        virtualKey = 0;
        normalized = "";
        if (string.IsNullOrWhiteSpace(chord)) return false;

        string[] parts = chord.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length < 2) return false;

        string? keyToken = null;
        foreach (string part in parts)
        {
            switch (part.ToUpperInvariant())
            {
                case "CTRL":
                case "CONTROL":
                    modifiers |= ModControl;
                    break;
                case "ALT":
                    modifiers |= ModAlt;
                    break;
                case "SHIFT":
                    modifiers |= ModShift;
                    break;
                case "WIN":
                case "WINDOWS":
                    modifiers |= ModWin;
                    break;
                default:
                    if (keyToken != null) return false;
                    keyToken = part;
                    break;
            }
        }

        if (modifiers == 0 || keyToken == null) return false;
        if (!TryParseKeyToken(keyToken, out virtualKey, out string canonicalKey)) return false;

        var tokens = new List<string>(5);
        if ((modifiers & ModControl) != 0) tokens.Add("Ctrl");
        if ((modifiers & ModAlt) != 0) tokens.Add("Alt");
        if ((modifiers & ModShift) != 0) tokens.Add("Shift");
        if ((modifiers & ModWin) != 0) tokens.Add("Win");
        tokens.Add(canonicalKey);
        normalized = string.Join("+", tokens);
        return true;
    }

    internal static bool TryFormatWpfKey(ModifierKeys modifiers, Key rawKey, out string normalized)
    {
        normalized = "";
        Key key = rawKey == Key.System ? Key.None : rawKey;
        if (key == Key.None) return false;
        return TryFormatWpfKeyInternal(modifiers, key, out normalized);
    }

    internal static bool TryFormatWpfEvent(ModifierKeys modifiers, Key key, Key systemKey, out string normalized)
    {
        Key effective = key == Key.System ? systemKey : key;
        return TryFormatWpfKeyInternal(modifiers, effective, out normalized);
    }

    private static bool TryFormatWpfKeyInternal(ModifierKeys modifiers, Key key, out string normalized)
    {
        normalized = "";
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt
            or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin
            or Key.DeadCharProcessed or Key.ImeProcessed)
            return false;

        var parts = new List<string>(5);
        if (modifiers.HasFlag(ModifierKeys.Control)) parts.Add("Ctrl");
        if (modifiers.HasFlag(ModifierKeys.Alt)) parts.Add("Alt");
        if (modifiers.HasFlag(ModifierKeys.Shift)) parts.Add("Shift");
        if (modifiers.HasFlag(ModifierKeys.Windows)) parts.Add("Win");
        if (parts.Count == 0) return false;

        string? keyName = MapWpfKeyName(key);
        if (keyName == null) return false;
        parts.Add(keyName);
        return TryParseChord(string.Join("+", parts), out _, out _, out normalized);
    }

    private static string? MapWpfKeyName(Key key)
    {
        if (key is >= Key.A and <= Key.Z)
            return ((char)('A' + (key - Key.A))).ToString();
        if (key is >= Key.D0 and <= Key.D9)
            return ((char)('0' + (key - Key.D0))).ToString();
        if (key is >= Key.F1 and <= Key.F12)
            return $"F{key - Key.F1 + 1}";
        if (key is >= Key.NumPad0 and <= Key.NumPad9)
            return $"Num{key - Key.NumPad0}";

        return key switch
        {
            Key.Space => "Space",
            Key.Tab => "Tab",
            Key.Enter => "Enter",
            Key.Back => "Backspace",
            Key.PageUp => "PgUp",
            Key.PageDown => "PgDn",
            Key.End => "End",
            Key.Home => "Home",
            Key.Left => "Left",
            Key.Up => "Up",
            Key.Right => "Right",
            Key.Down => "Down",
            Key.Insert => "Insert",
            Key.Delete => "Delete",
            Key.Pause => "Pause",
            _ => null
        };
    }

    private static bool TryParseKeyToken(string token, out uint virtualKey, out string canonical)
    {
        virtualKey = 0;
        canonical = "";
        if (token.Length == 1)
        {
            char ch = char.ToUpperInvariant(token[0]);
            if (ch is >= 'A' and <= 'Z' or >= '0' and <= '9')
            {
                virtualKey = ch;
                canonical = ch.ToString();
                return true;
            }
            return false;
        }

        if (token.Length is 2 or 3 && (token[0] == 'F' || token[0] == 'f') &&
            int.TryParse(token[1..], out int fNum) && fNum is >= 1 and <= 12)
        {
            virtualKey = (uint)(0x70 + (fNum - 1));
            canonical = $"F{fNum}";
            return true;
        }

        if ((token.StartsWith("Num", StringComparison.OrdinalIgnoreCase) && token.Length == 4 ||
             token.StartsWith("NumPad", StringComparison.OrdinalIgnoreCase) && token.Length == 7) &&
            char.IsDigit(token[^1]))
        {
            int digit = token[^1] - '0';
            virtualKey = (uint)(0x60 + digit);
            canonical = $"Num{digit}";
            return true;
        }

        if (NamedKeys.TryGetValue(token, out var named))
        {
            virtualKey = named.Vk;
            canonical = named.Canonical;
            return true;
        }
        return false;
    }

    internal static GlobalHotkeyBinding[] BuildBindings(IReadOnlyDictionary<string, string>? overrides)
    {
        var result = new GlobalHotkeyBinding[Bindings.Length];
        for (int i = 0; i < Bindings.Length; i++)
        {
            var def = Bindings[i];
            if (overrides != null &&
                overrides.TryGetValue(def.Action.ToString(), out string? custom) &&
                TryParseChord(custom, out uint mods, out uint vk, out string normalized))
            {
                result[i] = def with { Modifiers = mods, VirtualKey = vk, DisplayChord = normalized };
            }
            else
            {
                result[i] = def;
            }
        }
        return result;
    }

    internal static string[] FindDuplicateChords(IReadOnlyList<GlobalHotkeyBinding> bindings) =>
        bindings.GroupBy(b => b.DisplayChord, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() > 1)
            .Select(g => g.Key)
            .ToArray();

    internal IReadOnlyList<GlobalHotkeyBinding> RegisterAll() => RegisterAll(Bindings);

    internal IReadOnlyList<GlobalHotkeyBinding> RegisterAll(IReadOnlyList<GlobalHotkeyBinding> bindings)
    {
        UnregisterAll();
        var failed = new List<GlobalHotkeyBinding>();
        foreach (var binding in bindings)
        {
            int id = (int)binding.Action;
            if (RegisterHotKey(_hwnd, id, binding.Modifiers | ModNoRepeat, binding.VirtualKey))
                _registeredIds.Add(id);
            else
                failed.Add(binding);
        }
        return failed;
    }

    internal void UnregisterAll()
    {
        foreach (int id in _registeredIds)
            UnregisterHotKey(_hwnd, id);
        _registeredIds.Clear();
    }

    public void Dispose() => UnregisterAll();

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
}
