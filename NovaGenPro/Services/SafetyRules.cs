using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using NovaGenPro.Models;

namespace NovaGenPro.Services
{
    /// <summary>Decides what may be removed, and what may be ticked before the user has looked at it.</summary>
    public static class SafetyRules
    {
        private const string User = @"^C:\\Users\\[^\\]+";

        // "$" protects only the folder itself. "(\\|$)" protects the folder and everything inside it.
        private static readonly Regex[] Protected = new[]
        {
            @"^C:\\Program Files( \(x86\))?(\\Common Files)?$",
            @"^C:\\Program Files( \(x86\))?\\(WindowsApps|ModifiableWindowsApps|Windows [^\\]+|WindowsPowerShell|Internet Explorer|Reference Assemblies|MSBuild|dotnet|Hyper-V|WSL|NVIDIA Corporation|Microsoft Update Health Tools)(\\|$)",
            @"^C:\\ProgramData(\\Microsoft)?$",
            @"^C:\\ProgramData\\(Microsoft\\Windows|Microsoft\\Crypto|Package Cache|Packages|NVIDIA Corporation|USOShared|USOPrivate|SoftwareDistribution|ssh|regid\.[^\\]+|WindowsHolographicDevices)(\\|$)",
            @"^C:\\Users$",
            User + "$",
            User + @"\\AppData(\\(Local|LocalLow|Roaming)(\\Microsoft)?)?$",
            User + @"\\AppData\\(Local|Roaming)\\Microsoft\\(Windows|Credentials|Crypto|Protect|Vault|SystemCertificates)(\\|$)",
            User + @"\\AppData\\Local\\(Packages|Programs|Temp|ConnectedDevicesPlatform|VirtualStore|Publishers|Comms|PlaceholderTileLogoFolder|NovaGen)$",
            User + @"\\AppData\\Local\\Package Cache(\\|$)",
            User + @"\\(Desktop|Documents|Downloads|Pictures|Music|Videos|Contacts|Favorites|Links|Saved Games|Searches|OneDrive[^\\]*)$"
        }.Select(r => new Regex(r, RegexOptions.IgnoreCase | RegexOptions.Compiled)).ToArray();

        // Everything else under C:\Windows is protected.
        private static readonly Regex WindowsAllowed = new Regex(
            @"^C:\\Windows\\(Temp|Prefetch|SoftwareDistribution\\Download|ServiceProfiles\\NetworkService\\AppData\\Local\\Microsoft\\Windows\\DeliveryOptimization\\Cache|ServiceProfiles\\LocalService\\AppData\\Local\\FontCache)\\.",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        // Folders the user or Windows needs, wherever they were moved to.
        private static readonly string[] KnownFolders = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
            Environment.GetFolderPath(Environment.SpecialFolder.MyMusic),
            Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            NativeMethods.GetKnownDownloadsPath(),
            AppDomain.CurrentDomain.BaseDirectory
        }.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p.TrimEnd('\\')).ToArray();

        public static bool IsProtectedPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return true;
            string clean;
            try
            {
                if (!Regex.IsMatch(path.Trim(), @"^[A-Za-z]:[\\/]")) return true;
                clean = NativeMethods.ToLongPath(Path.GetFullPath(path.Trim())).TrimEnd('\\');
            }
            catch { return true; }
            if (clean.Length <= 10) return true;
            if (Regex.IsMatch(clean, @"^C:\\Windows(\\|$)", RegexOptions.IgnoreCase) && !WindowsAllowed.IsMatch(clean)) return true;
            if (KnownFolders.Any(k => IsInside(k, clean))) return true;
            return Protected.Any(r => r.IsMatch(clean));
        }

        /// <summary>True when the files inside may be cleared. Temp and Prefetch stay as folders, but may be emptied.</summary>
        public static bool CanEmpty(string path)
        {
            if (!IsProtectedPath(path)) return true;
            string clean = (path ?? "").Trim().TrimEnd('\\');
            return WindowsAllowed.IsMatch(clean + @"\x") || Regex.IsMatch(clean, User + @"\\AppData\\Local\\Temp$", RegexOptions.IgnoreCase);
        }

        /// <summary>True when child is the folder itself or something inside it.</summary>
        public static bool IsInside(string child, string folder)
        {
            if (string.IsNullOrWhiteSpace(child) || string.IsNullOrWhiteSpace(folder)) return false;
            string f = folder.TrimEnd('\\'), c = child.TrimEnd('\\');
            return c.Equals(f, StringComparison.OrdinalIgnoreCase) || c.StartsWith(f + "\\", StringComparison.OrdinalIgnoreCase);
        }

        // One key below SOFTWARE that belongs to Windows or to many programs.
        private static readonly HashSet<string> SharedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Microsoft", "Classes", "Policies", "WOW6432Node", "RegisteredApplications", "Clients", "ODBC", "OEM", "Windows",
            "Intel", "Khronos", "OpenSSH", "Partner", "Setup", "AppDataLow", "Wow6432Node", "NVIDIA Corporation", "AMD", "Realtek"
        };

        /// <summary>Only a key one level below SOFTWARE, or one program's own uninstall entry, may be removed.</summary>
        public static bool IsProtectedKey(string key)
        {
            if (string.IsNullOrWhiteSpace(key) || key.IndexOf('"') >= 0) return true;
            var m = Regex.Match(key.TrimEnd('\\'), @"^(HKLM|HKCU)\\SOFTWARE\\(WOW6432Node\\)?(.+)$", RegexOptions.IgnoreCase);
            if (!m.Success) return true;
            string rest = m.Groups[3].Value;
            if (Regex.IsMatch(rest, @"^Microsoft\\Windows\\CurrentVersion\\Uninstall\\[^\\]+$", RegexOptions.IgnoreCase)) return false;
            return rest.IndexOf('\\') >= 0 || SharedKeys.Contains(rest);
        }

        /// <summary>Letters and digits only, so "Video Meeting" and "video-meeting" are the same.</summary>
        public static string Norm(string s)
        {
            var sb = new StringBuilder();
            foreach (char c in s ?? "") if (char.IsLetterOrDigit(c)) sb.Append(char.ToLowerInvariant(c));
            return sb.ToString();
        }

        /// <summary>The folders a program runs from: its install folder and the folder of its uninstaller.</summary>
        public static List<string> FoldersOf(InstalledAppItem app)
        {
            var list = new List<string>();
            if (!string.IsNullOrWhiteSpace(app.InstallLocation)) list.Add(app.InstallLocation.Trim().Trim('"').TrimEnd('\\'));
            foreach (var cmd in new[] { app.UninstallString, app.QuietUninstallString })
            {
                var m = Regex.Match(cmd ?? "", @"[A-Za-z]:\\[^""<>|?*]+?\.exe", RegexOptions.IgnoreCase);
                if (!m.Success) continue;
                string dir = m.Value.Substring(0, m.Value.LastIndexOf('\\'));
                if (!IsInside(dir, @"C:\Windows") && dir.IndexOf(@"\Package Cache", StringComparison.OrdinalIgnoreCase) < 0) list.Add(dir);
            }
            return list.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        /// <summary>True when one of these programs runs from this folder or from inside it.</summary>
        public static bool HoldsProgram(string folder, IEnumerable<InstalledAppItem> apps)
        {
            return apps.Any(a => FoldersOf(a).Any(f => IsInside(f, folder)));
        }

        /// <summary>
        /// True when the name is clearly this program's own. A name that only shares a word with it, or that
        /// another installed program or its maker also uses, is shown but not ticked.
        /// </summary>
        public static bool IsOwnName(string found, string appName, string publisher, string installLocation, IEnumerable<InstalledAppItem> others)
        {
            string name = Norm(found), full = Norm(UninstallerService.CleanName(appName));
            if (name.Length < 3 || UninstallerService.IsCommonWord(found)) return false;
            string noYear = Regex.Replace(full, @"\d+$", "");
            string leaf = string.IsNullOrWhiteSpace(installLocation) ? "" : Norm(Path.GetFileName(installLocation.TrimEnd('\\')));
            string maker = Norm(publisher);
            if (leaf.Length > 0 && maker.StartsWith(leaf, StringComparison.Ordinal)) leaf = "";

            bool own = name == full || (noYear.Length >= 4 && name == noYear) || (leaf.Length >= 4 && name == leaf) ||
                       (full.Length >= 8 && name.StartsWith(full, StringComparison.Ordinal));
            if (!own) return false;
            return !others.Any(o =>
            {
                string on = Norm(UninstallerService.CleanName(o.DisplayName));
                return on.StartsWith(name, StringComparison.Ordinal) || Norm(o.Publisher).StartsWith(name, StringComparison.Ordinal) ||
                       FoldersOf(o).Any(f => Norm(Path.GetFileName(f)) == name);
            });
        }
    }
}
