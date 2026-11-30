using Microsoft.Win32;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace UsageWidget;

[SupportedOSPlatform("windows")]
internal static class WindowsTrayIconVisibility
{
    private const string SettingsPath = @"Control Panel\NotifyIconSettings";
    private const string PreferenceName = "IsPromoted";
    // InitializePresence creates the process's first and only WinForms NotifyIcon.
    private const int IconId = 1;
    private const uint KnownFolderDontVerify = 0x4000;

    internal static string? ExecutablePath { get; } = OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000)
        && string.Equals(Path.GetFileName(Environment.ProcessPath), "AIUsageWidget.exe", StringComparison.OrdinalIgnoreCase)
        ? Environment.ProcessPath : null;

    internal static bool? ReadOrSet(string executable, bool? visible = null)
    {
        // Explorer owns the store. Only update the existing user preference for our registered icon.
        using var settings = Registry.CurrentUser.OpenSubKey(SettingsPath);
        return settings is null ? null : ReadOrSet(settings, executable, visible);
    }

    internal static bool? ReadOrSet(RegistryKey settings, string executable, bool? visible = null)
    {
        string? entryName = null;
        foreach (var name in settings.GetSubKeyNames())
        {
            if (!ulong.TryParse(name, out _)) continue;
            using var candidate = settings.OpenSubKey(name);
            if (!MatchesIcon(candidate, executable)) continue;
            if (entryName is not null) return null;
            entryName = name;
        }

        if (entryName is null) return null;
        using var entry = settings.OpenSubKey(entryName, writable: visible.HasValue);
        if (entry is null || !MatchesIcon(entry, executable)) return null;
        if (entry.GetValue(PreferenceName, 0) is not int value || value is < 0 or > 1) return null;
        if (visible is not { } desired || desired == (value == 1)) return value == 1;

        entry.SetValue(PreferenceName, desired ? 1 : 0, RegistryValueKind.DWord);
        return entry.GetValue(PreferenceName, 0) is 1;
    }

    private static bool MatchesIcon(RegistryKey? entry, string executable)
    {
        if (entry is null || entry.GetValue("UID") is not IconId || entry.GetValue("ExecutablePath") is not string path
            || !string.Equals(Path.GetFileName(path), Path.GetFileName(executable), StringComparison.OrdinalIgnoreCase)) return false;

        path = Environment.ExpandEnvironmentVariables(path);
        // Explorer can store a known-folder GUID followed by a relative executable path.
        var separator = path.IndexOf('\\');
        if (separator > 0 && path[0] == '{'
            && Guid.TryParseExact(path.AsSpan(0, separator), "B", out var folderId))
        {
            var result = SHGetKnownFolderPath(in folderId, KnownFolderDontVerify, IntPtr.Zero, out var buffer);
            try
            {
                if (result != 0 || Marshal.PtrToStringUni(buffer) is not { } folder) return false;
                path = Path.Combine(folder, path[(separator + 1)..]);
            }
            finally { Marshal.FreeCoTaskMem(buffer); }
        }

        if (!Path.IsPathFullyQualified(path)) return false;
        try { return string.Equals(Path.GetFullPath(path), executable, StringComparison.OrdinalIgnoreCase); }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException) { return false; }
    }

    [DllImport("shell32.dll", ExactSpelling = true)]
    private static extern int SHGetKnownFolderPath(in Guid id, uint flags, IntPtr token, out IntPtr path);
}
