namespace Mjr.Core;

/// <summary>Aksi yang bisa dipicu pintasan keyboard (v0.8.2, parity iOS Cmd+ → Ctrl+ di Windows/Linux).</summary>
public enum ShortcutAction
{
    NewTab,
    CloseTab,
    ReopenClosedTab,
    NewIncognitoTab,
    NewDownload,
    Reload,
    HardReload,
    FocusAddress,
    Find,
    Bookmark,
    Print,
    GoBack,
    GoForward,
    Downloads,
    Settings,
    ZoomIn,
    ZoomOut,
    ZoomReset,
    ToggleDevTools,
    PrevTab,
    NextTab,
    SwitchTab,
    ToggleSidebar,
}

/// <summary>Hasil pemetaan satu tombol: aksi + (untuk SwitchTab) nomor tab 1-5.</summary>
public readonly record struct ShortcutMatch(ShortcutAction Action, int TabIndex = 0);

/// <summary>
/// Pemetaan pintasan keyboard platform-netral (v0.8.2, parity iOS/macOS).
/// Dipakai handler Windows (WPF + CefSharp IKeyboardHandler), Linux
/// (Gtk KeyPressEvent + CefGlue CefKeyboardHandler), dan Android
/// (cerminan Kotlin di KeyboardShortcuts.kt — keduanya harus sama).
/// Ctrl+Shift+B = tampil/sembunyi sidebar (v0.8.7 redesign H1;
/// sebelumnya dilewati karena desktop belum punya sidebar 3 keadaan).
/// </summary>
public static class KeyboardShortcuts
{
    /// <summary>
    /// Virtual-Key Windows → nama kunci ternormalisasi (dipakai handler CEF
    /// Windows + Linux: CEF memberi WindowsKeyCode di kedua platform).
    /// </summary>
    public static string? NormalizeWindowsKeyCode(int vk) => vk switch
    {
        0x54 => "t", 0x57 => "w", 0x52 => "r", 0x4C => "l", 0x46 => "f",
        0x44 => "d", 0x50 => "p", 0x4E => "n", 0x4A => "j", 0x49 => "i", 0x43 => "c",
        0x42 => "b",
        0x30 => "0", 0x31 => "1", 0x32 => "2", 0x33 => "3", 0x34 => "4", 0x35 => "5",
        0xDB => "[", 0xDD => "]", 0xBC => ",", 0xBD => "-", 0xBB => "=",
        0x25 => "left", 0x27 => "right", 0x7B => "f12",
        _ => null,
    };

    /// <summary>
    /// Petakan tombol ke aksi. key = nama kunci ternormalisasi huruf kecil:
    /// "t","w","r","l","f","d","p","n","j","[","]",",","-","=","0".."5",
    /// "left","right","f12". Modifier persis seperti ditekan.
    /// </summary>
    public static ShortcutMatch? Resolve(bool ctrl, bool shift, bool alt, string key)
    {
        if (string.IsNullOrWhiteSpace(key)) return null;
        key = key.Trim().ToLowerInvariant();
        // F12 tanpa modifier = DevTools (ala Chrome).
        if (!ctrl && !shift && !alt && key == "f12") return new(ShortcutAction.ToggleDevTools);
        // Alt+Panah = back/forward (standar Chrome).
        if (alt && !ctrl && !shift && key is "left" or "right")
            return new(key == "left" ? ShortcutAction.GoBack : ShortcutAction.GoForward);
        if (!ctrl) return null;
        if (shift)
        {
            return key switch
            {
                "t" => new(ShortcutAction.ReopenClosedTab),
                "r" => new(ShortcutAction.HardReload),
                "n" => new(ShortcutAction.NewIncognitoTab),
                "b" => new(ShortcutAction.ToggleSidebar),
                "i" or "c" => new(ShortcutAction.ToggleDevTools),
                _ => null,
            };
        }
        if (alt)
        {
            return key switch
            {
                "left" => new(ShortcutAction.PrevTab),
                "right" => new(ShortcutAction.NextTab),
                _ => null,
            };
        }
        return key switch
        {
            "t" => new(ShortcutAction.NewTab),
            "w" => new(ShortcutAction.CloseTab),
            "r" => new(ShortcutAction.Reload),
            "l" => new(ShortcutAction.FocusAddress),
            "f" => new(ShortcutAction.Find),
            "d" => new(ShortcutAction.Bookmark),
            "p" => new(ShortcutAction.Print),
            "n" => new(ShortcutAction.NewDownload),
            "j" => new(ShortcutAction.Downloads),
            "[" => new(ShortcutAction.GoBack),
            "]" => new(ShortcutAction.GoForward),
            "," => new(ShortcutAction.Settings),
            "-" => new(ShortcutAction.ZoomOut),
            "=" => new(ShortcutAction.ZoomIn),
            "0" => new(ShortcutAction.ZoomReset),
            "1" or "2" or "3" or "4" or "5" => new(ShortcutAction.SwitchTab, key[0] - '0'),
            _ => null,
        };
    }
}
