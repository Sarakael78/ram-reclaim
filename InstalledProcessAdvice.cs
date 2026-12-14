using System;
using System.Collections.Generic;
using System.IO;

namespace RamReclaim
{
    internal sealed partial class ProcessAdvice
    {
        private static void AddInstalledProcessAdvice(Dictionary<string, Entry> catalog)
        {
            Add(catalog, Keep, "Windows uses this to play and record sound and apply audio effects. Ending it can interrupt sound from your speakers or microphone.",
                InWindowsSystem, "audiodg");
            Add(catalog, Keep, "Windows runs jobs for apps in the background, such as refreshing content or receiving notifications. The current job is unknown, so let Windows manage it.",
                InWindowsSystem, "backgroundTaskHost");
            Add(catalog, Keep, "Windows calls this Microsoft Aggregator Host. Its current job and the effect of ending it are unconfirmed. Let Windows manage it.",
                InWindowsSystem, "AggregatorHost");
            Add(catalog, Keep, "Windows App Actions lets an app offer shortcuts to its features from other apps or parts of Windows. Ending it can interrupt those shortcuts.",
                InWindowsSystemApps, "AppActions");
            Add(catalog, InUse, "Windows Resume lets you pick up work from a supported app on another device. Ending it may prevent Windows from offering to resume that work.",
                InWindowsSystemApps, "CrossDeviceResume");
            Add(catalog, Keep, "This supports the on-screen keyboard and other ways of entering text in Windows. Ending it can interrupt those typing features.",
                InWindowsSystemApps, "TextInputHost");
            Add(catalog, Keep, "Windows uses this to switch keyboard languages and ways of entering text. Ending it can interrupt those switches.",
                InWindowsSystem, "ctfmon");
            Add(catalog, Keep, "Windows uses this to find and pair devices. Ending it can interrupt a device setup or connection.",
                InWindowsSystem, "dasHost");
            Add(catalog, Keep, "Windows uses this to help apps exchange data. The current transfer is unknown, so let Windows manage it to avoid interrupting an app.",
                InWindowsSystem, "DataExchangeHost");
            Add(catalog, Keep, "Windows uses this to run small app components separately, for example to create file thumbnails. Ending it can interrupt the app, its thumbnails or related file tasks.",
                InWindowsSystem, "dllhost");
            Add(catalog, Keep, "This shows the contents of a file in the preview pane without opening the whole app. Ending it can interrupt previews in File Explorer and other apps.",
                InWindowsSystem, "prevhost");
            Add(catalog, Keep, "Windows and apps use this to run small pieces of shared code. The current task is unknown, so ending it may interrupt whichever app or Windows feature started it.",
                InWindowsSystem, "rundll32");
            Add(catalog, Keep, "This checks what features Windows apps have permission to use. Let Windows manage it so those permission checks can continue.",
                InWindowsSystem, "RuntimeBroker");
            Add(catalog, Keep, "This runs jobs for Windows and other apps in the background. Ending it can interrupt one or more jobs that use it.",
                InWindowsSystem, "taskhostw");
            Add(catalog, Keep, "Windows Explorer provides file browsing and core desktop features such as the taskbar. Ending it can close File Explorer or temporarily remove the desktop controls.",
                path => string.Equals(Path.GetDirectoryName(path), Windows, StringComparison.OrdinalIgnoreCase), "explorer");
            Add(catalog, Keep, "This supports the desktop controls you use to navigate Windows. Ending it can temporarily interrupt parts of the desktop.",
                path => InWindowsSystem(path) || InWindowsSystemApps(path), "ShellHost", "ShellExperienceHost");
            Add(catalog, Keep, "This component powers the Windows Start menu. Ending it can interrupt the Start menu or require Windows to restart it.",
                InWindowsSystemApps, "StartMenuExperienceHost");
            Add(catalog, Keep, "Windows uses this when you set up a PC or an account. Ending it can interrupt those setup screens.",
                path => Under(path, Windows, @"System32\oobe"), "UserOOBEBroker");
            Add(catalog, Keep, "This lets system monitors and inventory tools read information about Windows or receive updates. Ending it can interrupt those tools.",
                path => Under(path, Windows, @"System32\wbem") || Under(path, Windows, @"SysWOW64\wbem"),
                "WmiPrvSE", "unsecapp");
            Add(catalog, Keep, "Windows uses this to run software that controls some connected devices. Ending it can temporarily interrupt the devices it handles.",
                InWindowsSystem, "WUDFHost");
            Add(catalog, Keep, "Windows Hello uses this to handle sign-in separately from ordinary apps. Ending it can disrupt Windows Hello sign-in.",
                InWindowsSystem, "NgcIso");
            Add(catalog, Keep, "This helps Microsoft Defender protect your current Windows session. Leave it running so that protection can continue.",
                path => Under(path, Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                    @"Microsoft\Windows Defender\Platform"), "DefenderSessionHelper");
            Add(catalog, Keep, "Sysmon records activity on your PC for security checks and troubleshooting. Stopping it leaves a gap in those records.",
                path => InWindowsSystem(path) || string.Equals(Path.GetDirectoryName(path), Windows, StringComparison.OrdinalIgnoreCase),
                "sysmon", "Sysmon64");
            Add(catalog, Keep, "Windows uses this to check software licences and activation. Ending it can interrupt those checks.",
                InWindowsSystem, "sppsvc");
            Add(catalog, InUse, "Volume Shadow Copy helps Windows keep a point-in-time copy of files for backups and recovery. Ending it can interrupt a backup or restore in progress.",
                InWindowsSystem, "VSSVC");
            Add(catalog, InUse, "This runs Windows commands and scripts for you, other apps or scheduled jobs. Ending it can leave the current command or script unfinished.",
                InWindowsSystem, "cmd", "powershell");
            Add(catalog, InUse, "This connects terminal windows to the programs running inside them. Ending it can interrupt an open terminal, command or script.",
                path => InWindowsSystem(path) || InPackage(path, "Microsoft.WindowsTerminal", "8wekyb3d8bbwe"),
                "conhost", "OpenConsole");
            Add(catalog, InUse, "Windows Terminal is where you run commands in tabs or windows. Close it normally after the commands you need have finished.",
                path => InPackage(path, "Microsoft.WindowsTerminal", "8wekyb3d8bbwe"), "WindowsTerminal");
            Add(catalog, InUse, "Windows runs ping to check whether a device can be reached over the network. Ending it interrupts this check.",
                InWindowsSystem, "PING");
            Add(catalog, InUse, "OpenSSH lets people run commands on this PC or transfer files to it over the network. Ending it can interrupt those connections. Review it in Services.",
                path => Under(path, Windows, @"System32\OpenSSH") || InProgramFiles(path, "OpenSSH"), "sshd");
            Add(catalog, InUse, "Windows Subsystem for Linux uses this to show Linux app windows on the Windows desktop. Ending it may close those windows while Linux tasks keep running.",
                path => InProgramFiles(path, "WSL"), "msrdc");
            Add(catalog, InUse, "Xbox Gaming Services helps install and run PC games from Xbox. Ending it can interrupt a game or download. Review it in Services when you are done.",
                path => InPackage(path, "Microsoft.GamingServices", "8wekyb3d8bbwe"), "gamingservices", "gamingservicesnet");
            Add(catalog, InUse, "The MIDI service passes notes and control messages between music apps, instruments and controllers. Ending it can interrupt that connection.",
                InWindowsSystem, "MidiSrv");
            Add(catalog, InUse, "This lets Windows control lights on compatible Logitech devices. Ending it can interrupt lighting changes and effects.",
                LogitechLighting, "logi_lamparray_service.AMD64");
            Add(catalog, InUse, "This helps people edit the same Office document at once through OneDrive. Ending it can interrupt shared editing or syncing.",
                path => InProgramFiles(path, "Microsoft OneDrive") || Under(path, LocalAppData, @"Microsoft\OneDrive"), "FileCoAuth");
            Add(catalog, InUse, "This installs or updates WebView2, which lets apps display web content inside their windows. Ending it can interrupt that installation or security update.",
                path => InProgramFiles(path, @"Microsoft\EdgeWebView\Application") &&
                    string.Equals(Path.GetFileName(Path.GetDirectoryName(path)), "Installer", StringComparison.OrdinalIgnoreCase),
                "setup");
            Add(catalog, Review, "Opera GX installs this separate helper, which can run even when the browser is closed. Ending it stops the helper for now. Opera can start it again.",
                path => Under(path, LocalAppData, @"Programs\Opera GX\assistant") || InProgramFiles(path, @"Opera GX\assistant"),
                "browser_assistant");
            Add(catalog, InUse, "This Opera GX browser process can support tabs, downloads or extensions. Close Opera normally when finished to protect work in progress.",
                InOperaGx, "opera");
            Add(catalog, InUse, "This helper handles Opera GX crash reports. It can be left running with Opera so reports remain available if the browser crashes.",
                InOperaGx, "opera_crashreporter");
            Add(catalog, InUse, "Thunderbird handles email and related background operations. Ending it can interrupt sending, receiving or editing messages.",
                path => InProgramFiles(path, "Mozilla Thunderbird"), "thunderbird");
            Add(catalog, InUse, "Thunderbird uses this to collect a report when it crashes. Ending it can interrupt a report in progress.",
                path => InProgramFiles(path, "Mozilla Thunderbird"), "crashhelper");
            Add(catalog, InUse, "This is the WhatsApp desktop app. Closing it can interrupt calls, messages or media transfers on this PC.",
                path => InPackage(path, "5319275A.WhatsAppDesktop", "cv1g1gvanyjgm"), "WhatsApp.Root");
            Add(catalog, InUse, "Snipping Tool captures screenshots and screen recordings. Closing it can interrupt a recording or discard a capture you have not saved.",
                path => InPackage(path, "Microsoft.ScreenSketch", "8wekyb3d8bbwe"), "SnippingTool");
            Add(catalog, InUse, "WinDirStat scans drives and shows disk usage. Closing it stops any scan in progress and closes its results.",
                path => InProgramFiles(path, "WinDirStat"), "WinDirStat");
            Add(catalog, InUse, "Task Manager shows running apps and how much memory and processing power they use. Closing it removes that view.",
                InWindowsSystem, "Taskmgr");
            Add(catalog, InUse, "This runs the Codex desktop app and its background tools. Ending it can interrupt open chats or coding work.",
                path => InPackage(path, "OpenAI.Codex", "2p2nqsd0c76g0"), "ChatGPT");
            Add(catalog, InUse, "This is RAM Reclaim. Close its window only when you have finished reviewing or applying choices.",
                path => string.Equals(Path.GetFileName(Path.GetDirectoryName(path)), "ram-reclaim", StringComparison.OrdinalIgnoreCase),
                "RAM Reclaim");
            Add(catalog, InUse, "This runs a Python script or app. RAM Reclaim cannot see which one, so ending it may interrupt work you or another app started.",
                InPython, "pythonw", "python");
            Add(catalog, InUse, "Codex uses this copy of PowerShell to run commands. Ending it can interrupt a command or tool that is still working.",
                InCodexRuntime, "pwsh");
            // Universal Audio documents the recording and authorisation roles of these apps.
            // https://help.uaudio.com/hc/en-us/articles/13178401374612-Getting-Started-with-UA-Connect
            Add(catalog, InUse, "LUNA is Universal Audio's recording and mixing app. Close it normally after saving your session and finishing recordings.",
                path => InProgramFiles(path, "LUNA"), "LUNA");
            Add(catalog, InUse, "UA Connect installs and updates Universal Audio software and activates supported music plug-ins. Ending it can interrupt a download, update or licence check.",
                path => InProgramFiles(path, "UA Connect"), "UA Connect");
            Add(catalog, InUse, "This helps UA Connect install and update Universal Audio music software and check its licences. Ending it can interrupt any of those jobs.",
                path => InProgramFiles(path, @"UA Connect\resources\native\windows"), "uahelperservice");
            // https://help.ilok.com/server_known_issues.html
            Add(catalog, InUse, "Some audio apps and plug-ins use iLok to check whether you have a licence. Ending it can interrupt those checks.",
                path => InProgramFiles(path, @"Common Files\PACE\Services\LicenseServices"), "LDSvc");
            Add(catalog, InUse, "Windows Notepad edits text files. Close it through Desktop apps after saving any changes you want to keep.",
                path => InPackage(path, "Microsoft.WindowsNotepad", "8wekyb3d8bbwe") || InWindowsSystem(path), "Notepad");
            // https://learn.microsoft.com/windows/powertoys/file-explorer
            Add(catalog, Review, "PowerToys uses this to preview text or source code in File Explorer. Ending it can interrupt an open preview. Opening another preview may start it again.",
                path => Under(path, LocalAppData, "PowerToys") || InProgramFiles(path, "PowerToys"), "PowerToys.MonacoPreviewHandler");
            Add(catalog, InUse, "This checks for and installs Opera GX browser updates. Ending it can interrupt an update in progress.",
                path => InOperaGx(path) && string.Equals(Path.GetFileName(Path.GetDirectoryName(path)), "autoupdate",
                    StringComparison.OrdinalIgnoreCase), "opera_autoupdate");
        }

        private static ProcessAdvice ForInstalledProcessWithoutPath(string processName, int processId, int parentId)
        {
            string name = processName.ToUpperInvariant();
            if (processId == 0 && (name == "IDLE" || name == "SYSTEM IDLE PROCESS"))
                return new ProcessAdvice(Keep, "This shows how much time the processor spends waiting for work. There is no app memory to reclaim here.");
            if (processId == 4 && name == "SYSTEM")
                return new ProcessAdvice(Keep, "The core of Windows (the kernel) uses this process to work with hardware. Windows needs it to keep running.");
            if (name == "VMMEM")
                return new ProcessAdvice(InUse, "This shows memory used by a virtual machine or container. Review the workload using that memory in Workloads.");
            if (parentId != 4) return null;
            switch (name)
            {
                case "SECURE SYSTEM":
                    return new ProcessAdvice(Keep, "Windows uses this to keep sensitive security work separate from ordinary apps. Leave it running to preserve that protection.");
                case "REGISTRY":
                    return new ProcessAdvice(Keep, "Windows keeps its registry settings in memory here so it can read them quickly. Let Windows manage it.");
                case "MEMORY COMPRESSION":
                    return new ProcessAdvice(Keep, "Windows shrinks data it is not using often so it can keep more in memory and avoid using the drive. Let Windows manage it.");
                case "PARTITIONSYSTM":
                    return new ProcessAdvice(Keep, "Windows manages this as part of its System process. RAM Reclaim cannot verify what it does or what ending it would affect.");
                default:
                    return null;
            }
        }

        private static ProcessAdvice ForAlternateInstalledProcess(string processName, string executablePath)
        {
            if (string.Equals(processName, "node", StringComparison.OrdinalIgnoreCase))
            {
                if (InCodexRuntime(executablePath))
                    return new ProcessAdvice(InUse, "Codex uses this copy of Node.js to run tools and background tasks. Ending it can interrupt active tools or coding work.");
                if (Under(executablePath, LocalAppData, @"hermes\node"))
                    return new ProcessAdvice(InUse, "Hermes uses this copy of Node.js to run background jobs and connect to other apps. Ending it can interrupt those jobs or connections.");
                if (InStrataData(executablePath, @"Desktop\node"))
                    return new ProcessAdvice(InUse, "Strata uses this copy of Node.js to run part of the app. Ending it can interrupt Strata sessions or work with a model.");
            }
            if (string.Equals(processName, "python", StringComparison.OrdinalIgnoreCase) &&
                InStrataData(executablePath, @"Desktop\control\python"))
                return new ProcessAdvice(InUse, "Strata uses this copy of Python to run tasks for its local models. Ending it can interrupt those tasks.");
            if ((string.Equals(processName, "strata", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(processName, "strata-desktop", StringComparison.OrdinalIgnoreCase)) &&
                (InStrataData(executablePath, "Desktop") || InStrataData(executablePath, "Components")))
                return new ProcessAdvice(InUse, "This supports active Strata sessions or AI models running on this PC. Review them in Workloads before closing it.");
            return null;
        }

        private static bool InWindowsSystemApps(string path)
        {
            return Under(path, Windows, "SystemApps");
        }

        private static bool InOperaGx(string path)
        {
            return Under(path, LocalAppData, @"Programs\Opera GX") || InProgramFiles(path, "Opera GX");
        }

        private static bool InPython(string path)
        {
            string folder = Path.GetDirectoryName(path);
            string installation = Path.GetFileName(folder);
            return installation.StartsWith("Python", StringComparison.OrdinalIgnoreCase)
                && (string.Equals(Path.GetDirectoryName(folder), ProgramFiles, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(Path.GetDirectoryName(folder), ProgramFilesX86, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(Path.GetDirectoryName(folder), Path.Combine(LocalAppData, @"Programs\Python"),
                        StringComparison.OrdinalIgnoreCase));
        }

        private static bool InStrataData(string path, string folder)
        {
            return Under(path, LocalAppData, Path.Combine("Strata", folder))
                || Under(path, Path.GetPathRoot(path), Path.Combine(@"AppData\Strata", folder));
        }

        private static bool InCodexRuntime(string path)
        {
            const string separator = @"\WindowsApps\";
            int start = path.IndexOf(separator, StringComparison.OrdinalIgnoreCase);
            if (start < 0) return false;
            start += separator.Length;
            int end = path.IndexOf('_', start);
            if (end < 0) return false;
            string packageName = path.Substring(start, end - start);
            return packageName.StartsWith("OpenAI.CodexPrimaryRuntime.v", StringComparison.OrdinalIgnoreCase)
                && InPackage(path, packageName, "3k8sg7r9htsxt");
        }

        private static bool LogitechLighting(string path)
        {
            return path.StartsWith(Path.Combine(Windows, @"System32\DriverStore\FileRepository\logi_lamparray_usb.inf_"),
                StringComparison.OrdinalIgnoreCase);
        }
    }
}
