using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Interop;

namespace Dayframe;

/// <summary>Parsed, normalized representation of a Windows global shortcut.</summary>
public sealed record GlobalHotkeyShortcut(ModifierKeys Modifiers, Key Key)
{
    public const string DefaultText = "Ctrl+Alt+Space";
    public static readonly GlobalHotkeyShortcut Default = new(ModifierKeys.Control | ModifierKeys.Alt, Key.Space);

    public uint NativeModifiers
    {
        get
        {
            uint value = 0x4000; // MOD_NOREPEAT
            if (Modifiers.HasFlag(ModifierKeys.Alt)) value |= 0x0001;
            if (Modifiers.HasFlag(ModifierKeys.Control)) value |= 0x0002;
            if (Modifiers.HasFlag(ModifierKeys.Shift)) value |= 0x0004;
            if (Modifiers.HasFlag(ModifierKeys.Windows)) value |= 0x0008;
            return value;
        }
    }

    public uint VirtualKey => (uint)KeyInterop.VirtualKeyFromKey(Key);

    public override string ToString()
    {
        var parts = new List<string>(5);
        if (Modifiers.HasFlag(ModifierKeys.Control)) parts.Add("Ctrl");
        if (Modifiers.HasFlag(ModifierKeys.Alt)) parts.Add("Alt");
        if (Modifiers.HasFlag(ModifierKeys.Shift)) parts.Add("Shift");
        if (Modifiers.HasFlag(ModifierKeys.Windows)) parts.Add("Win");
        parts.Add(FormatKey(Key));
        return string.Join("+", parts);
    }

    public static string Normalize(string? text) =>
        TryParse(text, out var parsed, out _) ? parsed.ToString() : DefaultText;

    public static bool TryValidate(ModifierKeys modifiers, Key key, out GlobalHotkeyShortcut? shortcut, out string error)
    {
        shortcut = null;
        if (key is Key.None or Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt
            or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin or Key.System or Key.ImeProcessed)
        {
            error = "Press a modifier (Ctrl, Alt, or Shift) together with a regular key.";
            return false;
        }
        if (modifiers == ModifierKeys.None)
        {
            error = "Include at least one modifier key (Ctrl, Alt, or Shift).";
            return false;
        }
        if (modifiers == ModifierKeys.Shift && ((key >= Key.A && key <= Key.Z) || (key >= Key.D0 && key <= Key.D9) || key == Key.Space))
        {
            error = "Shift alone with a letter, number, or Space conflicts with typing. Add Ctrl or Alt.";
            return false;
        }
        if (IsReservedSystemShortcut(modifiers, key))
        {
            error = "That combination is reserved by Windows. Choose another shortcut.";
            return false;
        }
        if (KeyInterop.VirtualKeyFromKey(key) == 0 || !IsAllowedKey(key))
        {
            error = "Choose a letter, number, Space, or function key (F1–F12).";
            return false;
        }
        shortcut = new GlobalHotkeyShortcut(modifiers, key);
        error = "";
        return true;
    }

    public static bool TryParse(string? text, out GlobalHotkeyShortcut shortcut, out string error)
    {
        shortcut = Default;
        if (string.IsNullOrWhiteSpace(text))
        {
            error = "Shortcut cannot be empty.";
            return false;
        }
        var modifiers = ModifierKeys.None;
        Key? key = null;
        foreach (var raw in text.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (raw.Equals("Ctrl", StringComparison.OrdinalIgnoreCase) || raw.Equals("Control", StringComparison.OrdinalIgnoreCase))
                modifiers |= ModifierKeys.Control;
            else if (raw.Equals("Alt", StringComparison.OrdinalIgnoreCase))
                modifiers |= ModifierKeys.Alt;
            else if (raw.Equals("Shift", StringComparison.OrdinalIgnoreCase))
                modifiers |= ModifierKeys.Shift;
            else if (raw.Equals("Win", StringComparison.OrdinalIgnoreCase) || raw.Equals("Windows", StringComparison.OrdinalIgnoreCase))
                modifiers |= ModifierKeys.Windows;
            else if (key is null && TryParseKey(raw, out var parsedKey))
                key = parsedKey;
            else
            {
                error = $"Unsupported shortcut token '{raw}'.";
                return false;
            }
        }
        if (key is null)
        {
            error = "Shortcut is missing a main key.";
            return false;
        }
        if (!TryValidate(modifiers, key.Value, out var validated, out error)) return false;
        shortcut = validated!;
        return true;
    }

    private static bool IsReservedSystemShortcut(ModifierKeys modifiers, Key key)
    {
        if (modifiers == (ModifierKeys.Control | ModifierKeys.Alt) && key == Key.Delete) return true;
        if (modifiers == ModifierKeys.Alt && key is Key.Tab or Key.F4 or Key.Escape or Key.Space) return true;
        if (modifiers == (ModifierKeys.Control | ModifierKeys.Shift) && key == Key.Escape) return true;
        if (modifiers == ModifierKeys.Windows && key is Key.L or Key.D or Key.E or Key.R or Key.Tab or Key.X) return true;
        if (key is Key.PrintScreen or Key.Escape or Key.Enter or Key.Return or Key.Back) return true;
        return false;
    }

    private static bool IsAllowedKey(Key key) =>
        (key >= Key.A && key <= Key.Z)
        || (key >= Key.D0 && key <= Key.D9)
        || (key >= Key.F1 && key <= Key.F12)
        || key is Key.Space or Key.Insert or Key.Home or Key.End or Key.PageUp or Key.PageDown
            or Key.OemPlus or Key.OemMinus or Key.OemComma or Key.OemPeriod or Key.OemQuestion
            or Key.OemOpenBrackets or Key.OemCloseBrackets or Key.OemSemicolon or Key.OemQuotes or Key.Oem3;

    private static bool TryParseKey(string token, out Key key)
    {
        if (token.Length == 1 && token[0] is >= '0' and <= '9')
        {
            key = Key.D0 + (token[0] - '0');
            return true;
        }
        if (token.Equals("Space", StringComparison.OrdinalIgnoreCase)) { key = Key.Space; return true; }
        if (token.Equals("Plus", StringComparison.OrdinalIgnoreCase)) { key = Key.OemPlus; return true; }
        if (token.Equals("Minus", StringComparison.OrdinalIgnoreCase)) { key = Key.OemMinus; return true; }
        return Enum.TryParse(token, ignoreCase: true, out key);
    }

    private static string FormatKey(Key key) => key switch
    {
        >= Key.D0 and <= Key.D9 => ((char)('0' + (key - Key.D0))).ToString(),
        Key.Space => "Space",
        Key.OemPlus => "Plus",
        Key.OemMinus => "Minus",
        _ => key.ToString()
    };
}

public interface IGlobalHotkeyService : IDisposable
{
    bool IsRegistered { get; }
    string? RegisteredShortcut { get; }
    event Action? Pressed;
    bool TryRegister(GlobalHotkeyShortcut shortcut, out string error);
    void Unregister();
}

/// <summary>Registers a system-wide shortcut via Win32 RegisterHotKey (with MOD_NOREPEAT) on a
/// dedicated message-only HWND so it stays active while Dayframe is hidden in the tray and never
/// touches TopmostGuard or installs any keyboard hook.</summary>
public sealed class Win32GlobalHotkeyService : IGlobalHotkeyService
{
    private const int WmHotkey = 0x0312;
    private const int ErrorHotkeyAlreadyRegistered = 1409;
    private static readonly IntPtr HwndMessage = new(-3);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    private HwndSource? _source;
    private int _currentId;
    private int _nextId = 0xDF60;
    private bool _disposed;

    public bool IsRegistered => _currentId != 0;
    public string? RegisteredShortcut { get; private set; }
    public event Action? Pressed;

    private IntPtr EnsureHandle()
    {
        if (_disposed) throw new ObjectDisposedException(nameof(Win32GlobalHotkeyService));
        if (_source is { IsDisposed: false }) return _source.Handle;
        var parameters = new HwndSourceParameters("DayframeQuickAddHotkey")
        {
            ParentWindow = HwndMessage,
            Width = 0,
            Height = 0,
            WindowStyle = 0
        };
        _source = new HwndSource(parameters);
        _source.AddHook(WndProc);
        return _source.Handle;
    }

    public bool TryRegister(GlobalHotkeyShortcut shortcut, out string error)
    {
        if (_disposed) { error = "Shortcut service is unavailable."; return false; }
        var normalized = shortcut.ToString();
        if (IsRegistered && string.Equals(RegisteredShortcut, normalized, StringComparison.OrdinalIgnoreCase))
        {
            error = "";
            return true;
        }
        IntPtr hwnd;
        try { hwnd = EnsureHandle(); }
        catch (Exception ex) { error = "Could not initialize shortcut listener: " + ex.Message; return false; }

        var candidateId = ++_nextId;
        if (!RegisterHotKey(hwnd, candidateId, shortcut.NativeModifiers, shortcut.VirtualKey))
        {
            var code = Marshal.GetLastWin32Error();
            error = code == ErrorHotkeyAlreadyRegistered
                ? $"{normalized} is already used by another app. You can still use '+' on Today or the tray menu."
                : $"Could not register {normalized} (Windows error {code}). '+' on Today and the tray menu still work.";
            return false;
        }
        // Only release the previous working shortcut once the replacement succeeds.
        if (_currentId != 0) UnregisterHotKey(hwnd, _currentId);
        _currentId = candidateId;
        RegisteredShortcut = normalized;
        error = "";
        return true;
    }

    public void Unregister()
    {
        if (_currentId != 0 && _source is { IsDisposed: false })
            UnregisterHotKey(_source.Handle, _currentId);
        _currentId = 0;
        RegisteredShortcut = null;
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WmHotkey && _currentId != 0 && wParam.ToInt32() == _currentId)
        {
            handled = true;
            Pressed?.Invoke();
        }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        if (_disposed) return;
        Unregister();
        _disposed = true;
        if (_source is { IsDisposed: false })
        {
            _source.RemoveHook(WndProc);
            _source.Dispose();
        }
        _source = null;
    }
}

/// <summary>In-memory hotkey service used by DayframeSmoke so automated tests never register real
/// system-wide shortcuts on Windows while still verifying toggle, remap, conflicts, and cleanup.</summary>
public sealed class SimulatedGlobalHotkeyService : IGlobalHotkeyService
{
    public HashSet<string> ConflictingShortcuts { get; } = new(StringComparer.OrdinalIgnoreCase);
    public int RegisterAttempts { get; private set; }
    public int UnregisterCount { get; private set; }
    public bool Disposed { get; private set; }
    public bool IsRegistered => RegisteredShortcut != null && !Disposed;
    public string? RegisteredShortcut { get; private set; }
    public event Action? Pressed;

    public bool TryRegister(GlobalHotkeyShortcut shortcut, out string error)
    {
        RegisterAttempts++;
        if (Disposed) { error = "Disposed."; return false; }
        var normalized = shortcut.ToString();
        if (ConflictingShortcuts.Contains(normalized))
        {
            error = $"{normalized} is already used by another app. You can still use '+' on Today or the tray menu.";
            return false;
        }
        RegisteredShortcut = normalized;
        error = "";
        return true;
    }

    public void Unregister()
    {
        if (RegisteredShortcut != null) UnregisterCount++;
        RegisteredShortcut = null;
    }

    public void SimulatePress()
    {
        if (IsRegistered) Pressed?.Invoke();
    }

    public void Dispose()
    {
        if (Disposed) return;
        Unregister();
        Disposed = true;
    }
}
