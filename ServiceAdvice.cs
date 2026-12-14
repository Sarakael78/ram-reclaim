using System;
using System.Collections.Generic;
using System.Globalization;

namespace RamReclaim
{
    internal sealed partial class ServiceAdvice
    {
        private const string Review = "Review if unused";
        private const string InUse = "Keep if in use";
        private const string Keep = "Keep running";

        private static readonly Dictionary<string, ServiceAdvice> Catalog = BuildCatalog();
        private static readonly HashSet<string> PerUserServices = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "AarSvc", "BluetoothUserService", "CaptureService", "cbdhsvc", "CDPUserSvc", "DevicesFlowUserSvc",
            "MessagingService", "NPSMSvc", "OneSyncSvc", "PimIndexMaintenanceSvc", "PrintWorkflowUserSvc",
            "UserDataSvc", "UnistoreSvc", "webthreatdefusersvc", "WpnUserService"
        };

        internal readonly string Category;
        internal readonly string Guidance;
        internal readonly bool IsCandidate;

        private ServiceAdvice(string category, string guidance)
        {
            Category = category;
            Guidance = guidance;
            IsCandidate = category == Review;
        }

        internal static ServiceAdvice For(string serviceName)
        {
            if (string.IsNullOrEmpty(serviceName)) return null;
            ServiceAdvice advice;
            string name = GoogleUpdaterName(SearchName(serviceName));
            return Catalog.TryGetValue(name, out advice) ? advice : null;
        }

        private static string GoogleUpdaterName(string name)
        {
            // Chromium Updater creates a new service name for each updater version.
            // https://chromium.googlesource.com/chromium/src/+/main/docs/updater/design_doc.md
            const string internalService = "GoogleUpdaterInternalService";
            const string service = "GoogleUpdaterService";
            string family = name.StartsWith(internalService, StringComparison.OrdinalIgnoreCase) ? internalService :
                name.StartsWith(service, StringComparison.OrdinalIgnoreCase) ? service : null;
            Version version;
            return family != null && Version.TryParse(name.Substring(family.Length).TrimStart(), out version)
                && version.Revision >= 0 ? family : name;
        }

        internal static string SearchName(string serviceName, bool userInstance = false)
        {
            if (string.IsNullOrEmpty(serviceName)) return serviceName;

            // Windows appends the logon session ID in hex to instances of per-user services.
            int suffix = serviceName.LastIndexOf('_');
            uint logonId;
            if (suffix < 1 || !uint.TryParse(serviceName.Substring(suffix + 1), NumberStyles.AllowHexSpecifier,
                CultureInfo.InvariantCulture, out logonId)) return serviceName;
            string template = serviceName.Substring(0, suffix);
            return userInstance || PerUserServices.Contains(template) ? template : serviceName;
        }

        private static Dictionary<string, ServiceAdvice> BuildCatalog()
        {
            var catalog = new Dictionary<string, ServiceAdvice>(StringComparer.OrdinalIgnoreCase);
            Add(catalog, Review, "Windows Search keeps a catalogue of file names and contents so Start, File Explorer and apps such as Outlook can find things quickly. If you stop it, indexed file and email searches may be slower or show fewer results until it restarts.", "WSearch");
            Add(catalog, Review, "This collects Windows usage and error data according to your diagnostic settings. Stop it for the session only if you can do without that collection and reporting.", "DiagTrack");
            Add(catalog, Review, "These services help Xbox and Game Pass games install, download updates and run on your PC. Stop them only after games and downloads have finished.",
                "GamingServices", "GamingServicesNet");
            Add(catalog, Review, "Print Spooler queues print jobs and sends them to your printer. If you stop it, printing is unavailable, including Microsoft Print to PDF.", "Spooler");
            Add(catalog, Review, "Some printer apps use this service for print job notifications and custom settings. Those features may be unavailable while it is stopped.", "PrintNotify");
            Add(catalog, Review, "Some printer apps add steps to Windows printing, such as a custom settings screen. These steps may fail while this service is stopped.", "PrintWorkflowUserSvc");
            Add(catalog, Review, "Windows uses this to import images from scanners and some cameras. Stop it only when you are done scanning or importing images.", "StiSvc");
            Add(catalog, Review, "This lets music apps find and communicate with MIDI instruments and controllers. Stopping it may disconnect a keyboard or controller from your music app.", "midisrv");
            Add(catalog, Review, "Windows uses this to manage phone calls and their status. Stop it only if you do not use calling features on this PC.", "PhoneSvc");
            Add(catalog, Review, "This lets Windows control lighting on compatible Logitech devices, such as a keyboard. Stopping it can interrupt lighting changes and effects.", "logi_lamparray_service");
            Add(catalog, Review, "Everything uses this service to keep its fast file search up to date on Windows drives. Stopping it may leave results stale or incomplete until it restarts.", "Everything");
            Add(catalog, Review, "Windows uses these services to connect and manage Bluetooth devices. Stopping them can disconnect devices such as a mouse, keyboard or headphones.",
                "bthserv", "BluetoothUserService");
            Add(catalog, Review, "This supports hands-free calls through some Bluetooth headsets. Stopping it can interrupt the headset's microphone or call audio.", "BTAGService");
            Add(catalog, Review, "This handles Bluetooth media commands such as play, pause and skip. Those buttons may stop responding while it is stopped.", "BthAvctpSvc");
            Add(catalog, Review, "This helps Windows and apps find compatible devices such as media players on your home network. Stopping it can prevent those devices being discovered automatically.", "SSDPSRV");
            Add(catalog, Review, "Windows uses WebDAV to open some shared web folders in File Explorer or other apps. Stopping this service can cut access to those folders.", "WebClient");
            Add(catalog, Review, "Windows uses this to share your location with apps you allow. Stopping it can prevent automatic location in apps that rely on it, such as a map app.", "lfsvc");
            Add(catalog, Review, "Development tools can use this to find devices on the network for testing and debugging. Keep it while you are connected to a test device this way.",
                "DebugRegSvc");

            Add(catalog, InUse, "Microsoft Office uses this service to install and update desktop apps such as Word and Excel. Stopping it can interrupt an installation, repair or security update.", "ClickToRunSvc");
            Add(catalog, InUse, "The Windows Subsystem for Linux runs Linux apps and terminals inside Windows. Use Workloads to shut down WSL after you finish work in its Linux distributions.",
                "WSLService", "LxssManager", "LxssManagerUser");
            Add(catalog, InUse, "Windows uses this to manage environments such as WSL 2 and Windows containers. Stopping it can prevent those environments starting or interrupt management while they are running.", "vmcompute");
            Add(catalog, InUse, "Windows uses this to connect containers and WSL 2 to virtual networks. Stopping it may interrupt their network access.", "HNS");
            Add(catalog, InUse, "Hyper-V Manager and its commands use this service to control virtual computers. Stopping it makes those controls unavailable until the service restarts. Review guests in Workloads first.", "vmms");
            Add(catalog, InUse, "This helps Windows report performance information for Hyper-V virtual computers. Keep it while using or monitoring them.", "HvHost");
            Add(catalog, InUse, "This supports Windows virtual networking. Keep it if your Hyper-V setup uses virtual networks that depend on it.", "nvagent");
            Add(catalog, InUse, "Tailscale connects this PC to other devices on your private network. Stopping it disconnects services you reach over Tailscale, such as a remote desktop or shared file.", "Tailscale");
            Add(catalog, InUse, "This helps OneDrive copy changes between this PC and cloud storage. Stopping it may interrupt uploads or downloads that OneDrive is processing.", "FileSyncHelper");
            Add(catalog, InUse, "Windows apps can use this to sync mail, contacts and calendars. Apps that rely on it may stop receiving updates while it is stopped.", "OneSyncSvc");
            Add(catalog, InUse, "Windows apps use these services to store or look up contacts, appointments and messages on the PC. Those apps may stop showing some of that information.",
                "UserDataSvc", "UnistoreSvc");
            Add(catalog, InUse, "This lets other computers reach this PC through an SSH terminal or copy files through SFTP. Stopping it prevents new connections of those kinds.", "sshd");
            Add(catalog, InUse, "Windows can link this service to remote access or app deployment over SSH. Its exact role depends on the setup. Keep it if you connect to or test this PC that way.", "SshdBroker");
            Add(catalog, InUse, "This lets administrators and scripts manage Windows over the network, for example through a remote PowerShell session. Stopping it can prevent that access.", "WinRM");
            Add(catalog, InUse, "This lets other devices reach files or printers shared by this PC. Stopping it cuts access to those shares.", "LanmanServer");
            Add(catalog, InUse, "Windows uses this for the Win+V clipboard history and for sharing copied items across devices. Those features can stop working while it is stopped.", "cbdhsvc");
            Add(catalog, InUse, "Windows uses these services to connect to devices such as a wireless display or nearby PC. Pairing, device control or nearby sharing may be affected.",
                "CDPSvc", "CDPUserSvc", "DevicesFlowUserSvc", "DeviceAssociationService");
            Add(catalog, InUse, "This lets apps use Windows screen capture. Stopping it can interrupt a screen recording or screen share that depends on it.", "CaptureService");
            Add(catalog, InUse, "Windows apps use this for text messaging and related phone features. Stopping it can prevent those apps from sending or receiving texts.", "MessagingService");
            Add(catalog, InUse, "This keeps Windows contact searches up to date. A name may be missing from results when an app looks up a contact while it is stopped.", "PimIndexMaintenanceSvc");
            Add(catalog, InUse, "This starts assistant apps that use Windows activation, such as a compatible voice assistant. Stopping it may prevent those apps being activated this way.", "AarSvc");
            Add(catalog, InUse, "Windows uses this to show what is playing and let you pause or skip tracks outside the player. The shared controls may stop responding.", "NPSMSvc");
            Add(catalog, InUse, "Windows delivers online alerts such as messages and app notifications through these services. Alerts may be delayed or missing while they are stopped.", "WpnService", "WpnUserService");
            Add(catalog, InUse, "Backup apps can use these services to take a point-in-time copy of files while you are using them. Stopping them can interrupt a backup or restore.", "VSS", "swprv");
            Add(catalog, InUse, "Windows Backup and Restore uses this service to make and restore backups. Keep it while a backup or restore job is running.", "SDRSVC");
            Add(catalog, InUse, "This lets other devices or some workloads use this PC's internet connection, for example through Mobile hotspot. Stopping it can cut their connection.", "SharedAccess");
            Add(catalog, InUse, "These services provide Windows sound and make speakers and microphones available to apps. Stopping them can interrupt playback, recording or calls.", "Audiosrv", "AudioEndpointBuilder");

            Add(catalog, Keep, "Microsoft Defender uses these services to scan files, watch for malicious activity and inspect network traffic. Stopping them can weaken protection.",
                "WinDefend", "WdNisSvc", "MDCoreSvc");
            Add(catalog, Keep, "Windows Security uses these services to report protection status. Stopping them can hide warnings that your PC needs attention.",
                "SecurityHealthService", "wscsvc");
            Add(catalog, Keep, "These services apply Windows Firewall rules. Stopping them can interfere with network protections and apps that rely on firewall filtering.", "mpssvc", "BFE");
            Add(catalog, Keep, "These services help warn about attempts to steal your sign-in details. Stopping them can turn off those warnings.", "webthreatdefsvc", "webthreatdefusersvc");
            Add(catalog, Keep, "Windows uses this to protect private keys that prove your identity, for example a sign-in certificate. Apps that use those keys may fail to sign in.", "KeyIso");
            Add(catalog, Keep, "Windows Credential Manager stores sign-in details, for example for a shared folder. Stopping it can prevent apps from finding saved credentials.", "VaultSvc");
            Add(catalog, Keep, "Windows uses this service to make local account information available. Stopping it can disrupt sign-in and account checks.", "SamSs");
            Add(catalog, Keep, "Sysmon records system activity, such as which programs start, for security monitoring. Stopping it leaves gaps in the activity log.", "Sysmon", "Sysmon64");
            Add(catalog, Keep, "Windows uses these services to check for, download or install updates. Stopping them can interrupt an update, including a security fix.",
                "wuauserv", "UsoSvc", "WaaSMedicSvc", "BITS", "DoSvc");
            Add(catalog, Keep, "Windows components use this to send messages to each other. Core interface features can fail if it stops.",
                "CoreMessagingRegistrar");
            Add(catalog, Keep, "Windows and apps use these services to start and talk to other Windows components. Many desktop and system features can fail if they stop.",
                "RpcSs", "RpcEptMapper", "DcomLaunch");
            Add(catalog, Keep, "Windows uses this to coordinate background tasks. Stopping it can prevent system or app tasks from running.", "BrokerInfrastructure");
            Add(catalog, Keep, "Windows uses these services to open sign-in sessions and load each user's profile and settings. Stopping them can disrupt signing in or using the desktop.",
                "LSM", "ProfSvc", "UserManager");
            Add(catalog, Keep, "Task Scheduler starts jobs at set times or when events occur. Stopping it can interrupt scheduled maintenance, backups and other jobs.", "Schedule");
            Add(catalog, Keep, "Windows and apps write events here for troubleshooting and security checks. Stopping it can leave gaps in those logs.", "EventLog");
            Add(catalog, Keep, "Windows exposes system information through this service. Stopping it can break tools and scripts that read details like hardware or service status.", "Winmgmt");
            Add(catalog, Keep, "Windows uses this to detect and set up hardware. Stopping it can prevent new devices from working correctly.", "PlugPlay");
            Add(catalog, Keep, "Windows uses this for power plans and sleep behaviour. Stopping it can interfere with power and battery settings.", "Power");
            Add(catalog, Keep, "Windows uses this service to run a program as administrator after you approve it. Stopping it can prevent apps from requesting those permissions.", "Appinfo");
            Add(catalog, Keep, "Windows uses this to get an address on your local network automatically. Stopping it can disrupt network access when you connect or renew that address.", "Dhcp");
            Add(catalog, Keep, "Windows uses this to look up network names, such as a website or server address. Apps may have trouble reaching a network destination if name lookup is interrupted.", "Dnscache");
            Add(catalog, Keep, "Windows and apps rely on these services to track connections and recognise networks. Stopping them can disrupt connection management or network-dependent features.",
                "nsi", "Wcmsvc", "NlaSvc", "netprofm");
            Add(catalog, Keep, "Windows uses this to connect to file shares on other computers, such as a mapped network drive. Stopping it can cut access to those shares.", "LanmanWorkstation");
            Add(catalog, Keep, "Windows uses this to check digital signatures and certificates. Stopping it can interfere with verifying updates or trusted software.", "CryptSvc");
            Add(catalog, Keep, "Windows uses this to manage BitLocker drive encryption. Stopping it can interrupt encryption or changes to how protected drives are unlocked.", "BDESVC");
            Add(catalog, Keep, "Windows uses this to access files encrypted through the Encrypting File System. Stopping it can make those files unavailable to apps.", "EFS");
            Add(catalog, Keep, "Windows uses these services to handle identity keys for features such as Windows Hello. Stopping them can disrupt supported sign-in methods.",
                "NgcSvc", "NgcCtnrSvc");
            Add(catalog, Keep, "Windows tracks information about installed apps here. Stopping it can interrupt Windows apps and features that need to find or manage them.", "StateRepository");
            Add(catalog, Keep, "Windows keeps track of installed software and devices for compatibility checks and maintenance. Stopping this interrupts that inventory work.", "InventorySvc");

            AddRunningServiceAdvice(catalog);
            AddOtherServiceAdvice(catalog);
            return catalog;
        }

        private static void Add(Dictionary<string, ServiceAdvice> catalog, string category, string guidance, params string[] serviceNames)
        {
            var advice = new ServiceAdvice(category, guidance);
            foreach (string serviceName in serviceNames) catalog.Add(serviceName, advice);
        }
    }
}
