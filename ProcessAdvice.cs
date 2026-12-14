using System;
using System.Collections.Generic;
using System.IO;

namespace RamReclaim
{
    internal sealed partial class ProcessAdvice
    {
        private const string Review = "Review if unused";
        private const string InUse = "Keep if in use";
        private const string Keep = "Keep running";

        private static readonly string Windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        private static readonly string ProgramFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        private static readonly string ProgramFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        private static readonly string LocalAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        private static readonly Dictionary<string, Entry> Catalog = BuildCatalog();
        private static readonly ProcessAdvice WslMemory = new ProcessAdvice(InUse,
            "This shows RAM used by Windows Subsystem for Linux, which runs Linux apps inside Windows. To free that RAM, finish your Linux work and shut down WSL in Workloads.");

        internal readonly string Category;
        internal readonly string Guidance;
        internal readonly bool IsCandidate;

        private ProcessAdvice(string category, string guidance)
        {
            Category = category;
            Guidance = guidance;
            IsCandidate = category == Review;
        }

        internal static ProcessAdvice For(string processName, string executablePath, int processId = -1, int parentId = -1)
        {
            if (string.IsNullOrWhiteSpace(processName)) return null;
            if (processName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                processName = processName.Substring(0, processName.Length - 4);
            if (string.IsNullOrWhiteSpace(executablePath))
                return string.Equals(processName, "vmmemWSL", StringComparison.OrdinalIgnoreCase) ? WslMemory :
                    ForInstalledProcessWithoutPath(processName, processId, parentId);

            try
            {
                // Only interpret executable names in the expected installation locations.
                if (executablePath.Length < 4 || executablePath[1] != ':' || executablePath[2] != '\\') return null;
                string executable = Path.GetFullPath(executablePath);
                if (!string.Equals(Path.GetFileName(executable), processName + ".exe", StringComparison.OrdinalIgnoreCase))
                    return null;
                Entry entry;
                if (Catalog.TryGetValue(processName, out entry) && entry.Matches(executable)) return entry.Advice;
                return ForAlternateInstalledProcess(processName, executable);
            }
            catch (ArgumentException) { return null; }
            catch (NotSupportedException) { return null; }
            catch (PathTooLongException) { return null; }
        }

        private static Dictionary<string, Entry> BuildCatalog()
        {
            var result = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
            Add(result, Review, "Windows Widgets shows small cards for weather, news and other updates. Open them from the Widgets area on the taskbar or press Win+W. If you do not use those cards, you can end this process. The cards may disappear or stop updating until Windows starts Widgets again.",
                path => InPackage(path, "MicrosoftWindows.Client.WebExperience", "cw5n1h2txyewy"), "Widgets");
            Add(result, Review, "This keeps the weather, news and other cards in Windows Widgets up to date. Open the cards from the taskbar or with Win+W. If you end it, the cards and taskbar weather may stop updating until Windows starts the process again.",
                path => InPackage(path, "Microsoft.WidgetsPlatformRuntime", "8wekyb3d8bbwe")
                    || InPackage(path, "MicrosoftWindows.Client.WebExperience", "cw5n1h2txyewy"), "WidgetService");
            Add(result, Review, "Phone Link brings notifications, messages and calls from your phone to this PC. If you do not use those features, you can end the process. The PC may stop receiving them until Phone Link runs again.",
                path => InPackage(path, "Microsoft.YourPhone", "8wekyb3d8bbwe"), "PhoneExperienceHost", "YourPhone");
            Add(result, Review, "This adds Visual Studio Code shortcuts and results to PowerToys Command Palette, the quick launcher for apps and commands. Ending it can remove those shortcuts until the extension restarts.",
                path => InPackage(path, "JonahFintzDEV.602808C55E867", "fwb52qngbph2e"), "CmdPalVsCode");
            Add(result, InUse, "This lets another app show part of a website inside its own window, such as a sign-in page or a news feed. Ending this process can leave that part of the app blank. Close the app itself when you are finished.",
                path => InProgramFiles(path, @"Microsoft\EdgeWebView\Application"), "msedgewebview2");
            Add(result, InUse, "This is part of Google Chrome, the browser you use for web pages and downloads. Ending one process can close a tab, interrupt a download or disrupt an extension.",
                path => InProgramFiles(path, @"Google\Chrome\Application") || Under(path, LocalAppData, @"Google\Chrome\Application"), "chrome");
            Add(result, InUse, "Google Drive for desktop keeps your files in sync with Google Drive and opens files stored online. Ending it can interrupt transfers or access to online files. Use its icon near the clock to pause or quit.",
                path => InProgramFiles(path, @"Google\Drive File Stream"), "GoogleDriveFS");
            Add(result, InUse, "This helper records error information if Google Drive for desktop crashes. Ending it can prevent that report from being created.",
                path => InProgramFiles(path, @"Google\Drive File Stream"), "crashpad_handler");
            Add(result, InUse, "OneDrive keeps selected folders in sync and opens files stored only online. Ending it can interrupt transfers or prevent those files opening. Use its cloud icon near the clock to pause or quit.",
                path => InProgramFiles(path, @"Microsoft OneDrive") || Under(path, LocalAppData, @"Microsoft\OneDrive"),
                "OneDrive", "OneDrive.Sync.Service", "FileSyncHelper");
            Add(result, InUse, "Tailscale gives your devices a private network for things like remote access and shared services. Closing it can break connections to or from this PC.",
                path => InProgramFiles(path, "Tailscale"), "tailscale-ipn", "tailscaled");
            Add(result, InUse, "NVIDIA uses this background host for graphics options and hardware support. Ending it can interrupt display settings or an NVIDIA app. The exact feature varies by instance.",
                path => InProgramFiles(path, "NVIDIA Corporation") || Under(path, Windows, @"System32\DriverStore"), "nvcontainer", "NVDisplay.Container");
            Add(result, InUse, "This helps Windows build a catalogue of files or email so searches return quickly. Ending it can pause that work and make results slower or incomplete. Review Windows Search in Services.",
                InWindowsSystem, "SearchIndexer", "SearchFilterHost", "SearchProtocolHost");
            Add(result, InUse, "This displays the search box and results when you search from Start or the taskbar. Ending it can close that interface until Windows opens it again.",
                path => Under(path, Windows, "SystemApps"), "SearchHost");
            Add(result, InUse, "Windows Subsystem for Linux lets Linux apps and shells run on this PC. Ending a helper can interrupt those apps, shells and work that depends on them. Use Workloads for a clean shutdown.",
                path => InWindowsSystem(path) || InProgramFiles(path, "WSL") || InPackage(path, "MicrosoftCorporationII.WindowsSubsystemForLinux", "8wekyb3d8bbwe"),
                "wsl", "wslhost", "wslservice", "wslrelay", "wslconfig");
            Add(result, InUse, "Hyper-V runs virtual computers on this PC. Ending one of its components can interrupt a guest or its management. Shut down the guest through Workloads first.",
                InWindowsSystem, "vmcompute", "vmms", "vmwp");
            Add(result, InUse, "Strata runs AI models and apps locally on this PC. Ending its background component can interrupt a running model or app. Review its entries in Workloads when finished.",
                path => Under(path, LocalAppData, "Strata") || InProgramFiles(path, "Strata"), "strata", "strata-desktop");
            Add(result, InUse, "This is part of the Codex desktop app or a runtime it uses for tools. Ending it can interrupt a chat, tool or coding task.",
                path => InPackage(path, "OpenAI.Codex", "2p2nqsd0c76g0"),
                "codex", "codex-code-mode-host", "codex-computer-use-swift", "extension-host", "node_repl", "node");
            Add(result, InUse, "Microsoft Office uses Click-to-Run to install and update apps such as Word and Excel. Ending it can interrupt installations or security updates.",
                path => InProgramFiles(path, @"Common Files\Microsoft Shared\ClickToRun"), "OfficeClickToRun");
            Add(result, InUse, "Everything finds files and folders by name using its own catalogue. Ending it can close a search or stop the catalogue being updated.",
                path => InProgramFiles(path, "Everything"), "Everything");
            Add(result, InUse, "Print Spooler queues documents for printers, including PDF printers. Ending it can interrupt print jobs and prevent printing. Review Print Spooler in Services.",
                InWindowsSystem, "spoolsv");
            Add(result, Keep, "This Windows host runs services. Ending the process can interrupt several services at once. Review the individual services in Services.",
                InWindowsSystem, "svchost");
            Add(result, Keep, "Windows uses this core runtime for starting and managing app processes and console sessions. Ending it can disrupt Windows.",
                InWindowsSystem, "csrss");
            Add(result, Keep, "Windows uses this component to check sign-ins and keep account credentials protected. Ending it can disrupt authentication or sign you out.",
                InWindowsSystem, "lsass", "LsaIso");
            Add(result, Keep, "Windows uses this process to start and supervise background services. Ending it can disrupt services throughout the PC.",
                InWindowsSystem, "services");
            Add(result, Keep, "Windows uses this core process to start system or user sessions. Ending it can destabilise Windows.",
                InWindowsSystem, "smss", "wininit");
            Add(result, Keep, "Windows uses this process for sign-in, locking the PC and signing out. Ending it can disrupt your session.",
                InWindowsSystem, "winlogon");
            Add(result, Keep, "Desktop Window Manager puts together the windows, previews and effects you see on screen. Ending it can disrupt the display.",
                InWindowsSystem, "dwm");
            Add(result, Keep, "Windows uses this host for pieces of the desktop interface. Ending it can interrupt desktop controls.",
                InWindowsSystem, "sihost");
            Add(result, Keep, "Windows uses this host to process fonts for displaying text. Ending it can interfere with how text appears in apps.",
                InWindowsSystem, "fontdrvhost");
            Add(result, Keep, "Microsoft Defender scans files and network activity for threats. Ending its background components can interrupt that protection.",
                path => InWindowsSystem(path) || InProgramFiles(path, "Windows Defender") || Under(path,
                    Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"Microsoft\Windows Defender\Platform"),
                "MsMpEng", "NisSrv", "MpDefenderCoreService");
            Add(result, Keep, "This component reports the state of Windows security features. Ending it can prevent security warnings or status updates from appearing.",
                InWindowsSystem, "SecurityHealthService");
            Add(result, Keep, "Windows SmartScreen checks the reputation of downloads and apps so it can warn you about unsafe ones. Ending it can interrupt those checks.",
                InWindowsSystem, "smartscreen");
            AddInstalledProcessAdvice(result);
            return result;
        }

        private static void Add(Dictionary<string, Entry> entries, string category, string guidance,
            Func<string, bool> matches, params string[] names)
        {
            var entry = new Entry(new ProcessAdvice(category, guidance), matches);
            foreach (string name in names) entries.Add(name, entry);
        }

        private static bool InWindowsSystem(string path)
        {
            return Under(path, Windows, "System32") || Under(path, Windows, "SysWOW64");
        }

        private static bool InProgramFiles(string path, string folder)
        {
            return Under(path, ProgramFiles, folder) || Under(path, ProgramFilesX86, folder);
        }

        private static bool Under(string path, string root, string folder)
        {
            return root.Length > 0 && path.StartsWith(Path.Combine(root, folder) + "\\", StringComparison.OrdinalIgnoreCase);
        }

        private static bool InPackage(string path, string packageName, string publisherId)
        {
            string folder = Path.Combine(ProgramFiles, "WindowsApps") + "\\";
            if (!path.StartsWith(folder, StringComparison.OrdinalIgnoreCase))
                folder = Path.Combine(Path.GetPathRoot(path), "WindowsApps") + "\\";
            if (!path.StartsWith(folder + packageName + "_", StringComparison.OrdinalIgnoreCase)) return false;
            int end = path.IndexOf('\\', folder.Length);
            if (end < 0) return false;
            return path.Substring(folder.Length, end - folder.Length)
                .EndsWith("__" + publisherId, StringComparison.OrdinalIgnoreCase);
        }

        private sealed class Entry
        {
            internal readonly ProcessAdvice Advice;
            internal readonly Func<string, bool> Matches;

            internal Entry(ProcessAdvice advice, Func<string, bool> matches)
            {
                Advice = advice;
                Matches = matches;
            }
        }
    }
}
