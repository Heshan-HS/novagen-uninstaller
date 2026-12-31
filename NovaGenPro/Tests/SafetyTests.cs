using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Microsoft.Win32;
using NovaGenPro.Models;
using NovaGenPro.Services;

/// <summary>Works only on folders and one registry key that it makes itself, and removes them at the end.</summary>
static class SafetyTests
{
    static int passed, failed;
    static void Check(string what, bool ok) { if (ok) passed++; else { failed++; Console.WriteLine("FAIL  " + what); } }
    static InstalledAppItem App(string name, string maker, string folder, string uninstall = "")
    {
        return new InstalledAppItem { DisplayName = name, Publisher = maker, InstallLocation = folder, UninstallString = uninstall, QuietUninstallString = "", RegistryPath = @"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\" + name };
    }
    static LeftoverItem Item(string type, string path, string tag = "") { return new LeftoverItem { ItemType = type, TargetPath = path, LocationTag = tag, IsSelected = true }; }

    static int Main()
    {
        foreach (var p in new[] {
            @"C:\", @"C:\Windows", @"C:\Windows\System32\drivers\x.sys", @"C:\Windows\Installer\a.msi", @"C:\Windows\Temp", @"C:\Windows\Prefetch", @"C:\Program Files", @"C:\Program Files\", @"c:\program files (x86)",
            @"C:\Program Files\Common Files", @"C:\Program Files\Windows Defender\x", @"C:\Program Files\OldApp\..", @"C:\PROGRA~1", @"C:/Program Files/", @"C:\ProgramData", @"C:\ProgramData\Package Cache\{1}",
            @"C:\ProgramData\Microsoft", @"C:\Users", @"C:\Users\you", @"C:\Users\you\AppData", @"C:\Users\you\AppData\Local", @"C:\Users\you\AppData\Local\Packages", @"C:\Users\you\AppData\Local\Temp",
            @"C:\Users\you\AppData\Local\Programs", @"C:\Users\you\AppData\Roaming\Microsoft\Credentials\1", @"C:\Users\you\Documents", @"C:\Users\you\OneDrive - Work", @"\\server\share\folder", @"relative\folder", "", null,
            NativeMethods.GetKnownDownloadsPath(), Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments) })
            Check("protected: " + p, UninstallerService.IsProtectedPath(p));
        foreach (var p in new[] { @"C:\Program Files\OldApp", @"C:\Program Files\Common Files\OldApp", @"C:\ProgramData\OldApp", @"C:\Users\you\AppData\Local\OldApp", @"C:\Users\you\AppData\Local\Programs\OldApp",
            @"C:\Users\you\AppData\Local\Temp\OldApp", @"C:\Users\you\AppData\LocalLow\OldApp", @"C:\Users\you\Downloads\old-setup.exe", @"C:\Windows\Prefetch\OLD.EXE-1A2B3C4D.pf", @"C:\Windows\Temp\old", @"D:\Projects\old\node_modules" })
            Check("can be cleaned: " + p, !UninstallerService.IsProtectedPath(p));
        Check("Temp can be emptied", SafetyRules.CanEmpty(@"C:\Windows\Temp") && SafetyRules.CanEmpty(@"C:\Users\you\AppData\Local\Temp\") && SafetyRules.CanEmpty(@"C:\Windows\Prefetch") && SafetyRules.CanEmpty(@"C:\Windows\SoftwareDistribution\Download"));
        Check("Documents cannot be emptied", !SafetyRules.CanEmpty(@"C:\Users\you\Documents") && !SafetyRules.CanEmpty(@"C:\Windows\System32"));

        foreach (var k in new[] { @"HKLM\SOFTWARE", @"HKLM\SOFTWARE\Microsoft", @"HKCU\Software\Classes", @"HKLM\SOFTWARE\WOW6432Node", @"HKLM\SOFTWARE\WOW6432Node\Microsoft", @"HKLM\SYSTEM\CurrentControlSet", @"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", @"HKCU\Software\Old\Sub", @"HKCU\Software\a"" /f", "" })
            Check("protected key: " + k, SafetyRules.IsProtectedKey(k));
        foreach (var k in new[] { @"HKCU\Software\OldApp", @"HKLM\SOFTWARE\WOW6432Node\OldApp", @"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\{123}" })
            Check("key can go: " + k, !SafetyRules.IsProtectedKey(k));

        var none = new List<InstalledAppItem>();
        var sister = new List<InstalledAppItem> { App("SampleMaker Draw", "SampleMaker Inc.", @"C:\Program Files\SampleMaker\Draw") };
        Func<string, List<InstalledAppItem>, bool> own = (n, o) => SafetyRules.IsOwnName(n, "SampleMaker Photo Studio 2026", "SampleMaker Inc.", @"C:\Program Files\SampleMaker\PhotoStudio26", o);
        Check("full name is its own", own("SampleMaker Photo Studio", sister) && own("SampleMakerPhotoStudio2026", sister) && own("PhotoStudio26", sister));
        Check("maker name alone is not ticked", !own("SampleMaker", sister) && !own("SampleMaker", none));
        Check("one shared word is not ticked", !own("Photo Viewer", none) && !own("SampleMaker Draw", none));
        Check("a name also used by another program is not ticked", !SafetyRules.IsOwnName("Chatter", "Chatter", "Chatter Inc", "", new[] { App("Chatter Beta", "Chatter Inc", "") }) && SafetyRules.IsOwnName("Chatter", "Chatter", "Chatter Inc", "", none));
        Check("a folder that holds another program is found", SafetyRules.HoldsProgram(@"C:\Program Files\SampleMaker", sister) && !SafetyRules.HoldsProgram(@"C:\Program Files\Sample", sister));
        Check("the uninstaller's folder counts", SafetyRules.HoldsProgram(@"C:\Users\you\AppData\Local\Chatter", new[] { App("Chatter", "", "", "\"C:\\Users\\you\\AppData\\Local\\Chatter\\Update.exe\" --uninstall") }));

        var chat = App("Chatter", "Chatter Inc", "", @"C:\Users\you\AppData\Local\Chatter\Update.exe");
        var reset = UninstallerService.PickResetItems(new[] {
            Item("FOLDER", @"C:\Users\you\AppData\Local\Chatter", "AppData Local"), Item("FOLDER", @"C:\Users\you\AppData\Roaming\Chatter", "AppData Roaming"), Item("FOLDER", @"C:\Program Files\Chatter", "Program Files"),
            Item("REG_KEY", @"HKCU\Software\Chatter", "HKCU Software"), Item("REG_KEY", @"HKLM\SOFTWARE\Chatter", "HKLM Software"), Item("REG_KEY", chat.RegistryPath, "Uninstall Hive"), Item("SERVICE", "Chatter", "Win Service") }, chat, none);
        Check("reset keeps the program", string.Join("|", reset.Select(r => r.LocationTag + r.IsSelected)) == "AppData RoamingTrue|HKCU SoftwareTrue|HKLM SoftwareFalse");

        string id = "NovaGenSelfTest" + Process.GetCurrentProcess().Id;
        string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), id);
        string backups = Path.Combine(Path.GetTempPath(), id + "_backups"), outside = Path.Combine(Path.GetTempPath(), id + "_outside");
        string key = @"HKCU\Software\" + id;
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "cache", "deep")); Directory.CreateDirectory(outside);
            File.WriteAllBytes(Path.Combine(root, "cache", "deep", "a.bin"), new byte[50000]);
            File.SetAttributes(Path.Combine(root, "cache", "deep", "a.bin"), FileAttributes.ReadOnly);
            File.WriteAllText(Path.Combine(outside, "keep.txt"), "keep");
            Process.Start(new ProcessStartInfo("cmd.exe", string.Format("/c mklink /J \"{0}\" \"{1}\"", Path.Combine(root, "link"), outside)) { UseShellExecute = false, CreateNoWindow = true }).WaitForExit();
            using (var k = Registry.CurrentUser.CreateSubKey(@"Software\" + id)) k.SetValue("Choice", "blue");

            var found = UninstallerService.DeepScanLeftovers(id, "", "", "");
            Check("scan finds the folder and the key, ticked", found.Any(f => f.TargetPath == root && f.IsSelected && f.SizeBytes == 50000) && found.Any(f => f.TargetPath.Equals(key, StringComparison.OrdinalIgnoreCase) && f.IsSelected));
            Check("the link was made", Directory.Exists(Path.Combine(root, "link")));
            var todo = found.Where(f => f.TargetPath == root || f.ItemType == "REG_KEY").ToList();
            Check("only test items are wiped", todo.All(f => f.TargetPath.IndexOf(id, StringComparison.Ordinal) >= 0));
            var docs = Item("FOLDER", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));
            // This folder does not exist, so the backup cannot be saved.
            string badBackup = Path.Combine(Path.GetTempPath(), id + "_none", "bad.reg");
            Check("no backup is reported as failed", !UninstallerService.BackupKey(@"HKCU\Software\" + id + "_missing", Path.Combine(Path.GetTempPath(), id + "_x.reg")) && !UninstallerService.BackupKey(key, badBackup));
            todo.Add(docs);
            long freed = UninstallerService.WipeLeftovers(todo, backups, null);
            Check("folder is gone and counted", !Directory.Exists(root) && freed == 50000);
            Check("a linked folder keeps its files", File.Exists(Path.Combine(outside, "keep.txt")));
            Check("Documents was kept", !docs.IsRemoved && Directory.Exists(docs.TargetPath));
            using (var k = Registry.CurrentUser.OpenSubKey(@"Software\" + id)) Check("key is gone", k == null);
            string reg = Directory.GetFiles(backups, "*.reg", SearchOption.AllDirectories).Single();
            var back = Process.Start(new ProcessStartInfo("reg.exe", "import \"" + reg + "\"") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true }); back.WaitForExit();
            using (var k = Registry.CurrentUser.OpenSubKey(@"Software\" + id)) Check("the backup brings the key back", k != null && (string)k.GetValue("Choice") == "blue");

            Directory.CreateDirectory(Path.Combine(root, "in"));
            File.WriteAllText(Path.Combine(root, "in", "free.txt"), "x");
            using (File.Open(Path.Combine(root, "in", "busy.txt"), FileMode.Create, FileAccess.Write, FileShare.None))
            {
                UninstallerService.DeleteTree(root);
                Check("a file in use stays, the rest goes", File.Exists(Path.Combine(root, "in", "busy.txt")) && !File.Exists(Path.Combine(root, "in", "free.txt")));
            }
            Process.Start(new ProcessStartInfo("cmd.exe", string.Format("/c mklink /J \"{0}\" \"{1}\"", Path.Combine(root, "link"), outside)) { UseShellExecute = false, CreateNoWindow = true }).WaitForExit();
            Check("file search does not follow links", BloatRadarService.FilesUnder(root).Count() == 1);
            PcSpeedBoostService.CleanPathSafe(root, false);
            Check("emptying a cache does not follow links", File.Exists(Path.Combine(outside, "keep.txt")) && Directory.Exists(root) && !Directory.EnumerateFileSystemEntries(root).Any());
        }
        finally
        {
            Registry.CurrentUser.DeleteSubKeyTree(@"Software\" + id, false);
            foreach (var d in new[] { root, backups, outside }) UninstallerService.DeleteTree(d);
        }
        Console.WriteLine(passed + " passed, " + failed + " failed");
        return failed == 0 ? 0 : 1;
    }
}
