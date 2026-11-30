using Microsoft.Win32;
using System.Runtime.Versioning;
using UsageWidget;

[SupportedOSPlatform("windows")]
internal static class TrayIconVisibilityChecks
{
    internal static void Run(Action<bool, string> check)
    {
        // Never use Explorer's live notification settings for verification.
        var fixturePath = @"Software\AIUsageWidget.TrayVisibilityVerification-" + Guid.NewGuid().ToString("N");
        try
        {
            using var fixture = Registry.CurrentUser.CreateSubKey(fixturePath);
            using var settings = Registry.CurrentUser.OpenSubKey(fixturePath)!;
            const string installed = @"C:\Apps\Mellow.AIUsageViewer\current\AIUsageWidget.exe";
            using var current = CreateEntry(fixture, "101", installed);
            using var dev = CreateEntry(fixture, "102", @"C:\Development\AIUsageWidget.exe");
            using var otherIcon = CreateEntry(fixture, "103", installed, id: 2);
            dev.SetValue("IsPromoted", 1, RegistryValueKind.DWord);

            check(WindowsTrayIconVisibility.ReadOrSet(settings, installed) == false && current.GetValue("IsPromoted") is null,
                "Opening appearance reads the installed icon without changing its Windows preference");
            check(WindowsTrayIconVisibility.ReadOrSet(settings, installed.ToLowerInvariant(), true) == true
                && current.GetValue("IsPromoted") is 1 && otherIcon.GetValue("IsPromoted") is null
                && dev.GetValue("IsPromoted") is 1,
                "Showing the AI Usage icon changes only the exact executable path and icon ID");
            check(WindowsTrayIconVisibility.ReadOrSet(settings, installed) == true
                && WindowsTrayIconVisibility.ReadOrSet(settings, installed, false) == false
                && current.GetValue("IsPromoted") is 0 && dev.GetValue("IsPromoted") is 1,
                "The Windows preference is read back and the switch can return just that icon to the overflow menu");

            using var duplicate = CreateEntry(fixture, "104", installed);
            check(WindowsTrayIconVisibility.ReadOrSet(settings, installed, true) is null
                && current.GetValue("IsPromoted") is 0 && duplicate.GetValue("IsPromoted") is null,
                "Ambiguous registrations for the same executable and icon ID are left untouched");
            check(WindowsTrayIconVisibility.ReadOrSet(settings, @"C:\Another PC\AIUsageWidget.exe", true) is null,
                "An unregistered path cannot change a similarly named executable's icon");

            const string programFilesEntry = @"{6D809377-6AF0-444B-8957-A3773F02200E}\Mellow\AIUsageWidget.exe";
            using var knownFolder = CreateEntry(fixture, "105", programFilesEntry);
            var knownFolderExe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"Mellow\AIUsageWidget.exe");
            check(WindowsTrayIconVisibility.ReadOrSet(settings, knownFolderExe, true) == true && knownFolder.GetValue("IsPromoted") is 1,
                "Explorer known-folder paths match the installed executable on the current PC");
        }
        finally { Registry.CurrentUser.DeleteSubKeyTree(fixturePath, throwOnMissingSubKey: false); }
    }

    private static RegistryKey CreateEntry(RegistryKey root, string name, string executable, int id = 1)
    {
        var entry = root.CreateSubKey(name);
        entry.SetValue("ExecutablePath", executable, RegistryValueKind.String);
        entry.SetValue("UID", id, RegistryValueKind.DWord);
        return entry;
    }
}
