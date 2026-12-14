using System.Collections.Generic;

namespace RamReclaim
{
    internal sealed partial class ServiceAdvice
    {
        private static void AddOtherServiceAdvice(Dictionary<string, ServiceAdvice> catalog)
        {
            // Windows sign-in, app compatibility and administration
            Add(catalog, Keep, "Checks which program is being opened so Windows can enforce your organisation's rules about which apps may run. Leave it on if your PC uses those rules.",
                "AppIDSvc");
            Add(catalog, InUse, "Lets an organisation install, remove or list software using centrally managed Windows settings. Stopping it can interrupt those software changes.",
                "AppMgmt");
            Add(catalog, Keep, "Prepares Windows apps for a new user or after app changes. Stopping it can delay apps becoming ready to use.",
                "AppReadiness");
            Add(catalog, InUse, "Runs company apps delivered through Microsoft App-V, which can run without a normal local installation. Keep it if your organisation supplies apps this way.",
                "AppVClient");
            Add(catalog, InUse, "Keeps a kiosk PC restricted to its assigned app, such as a check-in screen. Stopping it may interrupt that setup.",
                "AssignedAccessManagerSvc");
            Add(catalog, InUse, "Lets some older organisation web apps install their required ActiveX components under administrator rules. Keep it if those apps still need it.",
                "AxInstSV");
            Add(catalog, Keep, "Checks licences for apps from the Microsoft Store. Stopping it can prevent some Store apps from opening or working properly.",
                "ClipSVC");
            Add(catalog, Keep, "Helps Windows sign in to online work or school accounts and enforce which organisations' resources you can access. Stopping it may interrupt managed access.",
                "cloudidsvc");
            Add(catalog, Keep, "Helps Windows programs find and run software components they share. Apps that use COM+ may lose those functions if it stops.",
                "COMSysApp");
            Add(catalog, Keep, "Shows permission prompts when apps request sensitive features such as location. Stopping it may prevent an app from asking for access.",
                "ConsentUxUserSvc");
            Add(catalog, Keep, "Sets up and manages the credentials Windows uses to identify you. Keep it while adding or changing sign-in credentials.",
                "CredentialEnrollmentManagerUserSvc");
            Add(catalog, Keep, "Lets an organisation set up this PC and apply managed settings. Stopping it can interrupt enrolment or leave new settings unapplied.",
                "dcsvc", "DmEnrollmentSvc", "dmwappushservice", "WManSvc");
            Add(catalog, InUse, "Lets developers install and debug packaged Windows apps on this PC from another computer. Keep it during remote testing.",
                "DeveloperToolsService");
            Add(catalog, InUse, "Starts Windows apps designed to run in the background using Embedded Mode. Stopping it may prevent those apps from running.",
                "embeddedmode");
            Add(catalog, Keep, "Lets your organisation manage which apps are installed and how they are configured. Stopping it can interrupt managed installations and policy changes.",
                "EntAppSvc");
            Add(catalog, Keep, "Checks sign-in credentials for Windows features using local Kerberos authentication. Stopping it can affect apps or sign-ins that rely on that check.",
                "LocalKdc");
            Add(catalog, Keep, "Installs and sets up additional display languages for Windows menus and settings. Keep it while adding or changing a language.",
                "LxpSvc");
            Add(catalog, Keep, "Installs, repairs and removes programs that use Windows Installer. Stopping it during one of those operations can interrupt the change.",
                "msiserver");
            Add(catalog, InUse, "Blocks selected keystrokes or shortcuts on managed PCs such as kiosks. Stopping it may prevent those keyboard restrictions from applying.",
                "MsKeyboardFilter");
            Add(catalog, InUse, "Helps Windows use signals such as a nearby Bluetooth phone, location or network for features like Dynamic Lock. Stopping it can affect rules that rely on those signals.",
                "NaturalAuthentication");
            Add(catalog, Keep, "Keeps the PC connected to your organisation's Windows sign-in server. Stopping it can affect domain sign-in and access to work resources.",
                "Netlogon");
            Add(catalog, InUse, "Manages user accounts and profiles on computers set up for several people to share. Keep it if Windows Shared PC mode is enabled.",
                "shpamsvc");
            Add(catalog, InUse, "Carries your Windows and app settings between organisation PCs you sign in to. Stopping it can interrupt that syncing.",
                "UevAgentService");
            Add(catalog, Keep, "Installs and removes Windows updates and optional Windows features. Stopping it can interrupt an update or feature change.",
                "TrustedInstaller");
            Add(catalog, Keep, "Keeps the PC clock in sync. Accurate time helps Windows sign in and make secure network connections.",
                "W32Time");
            Add(catalog, InUse, "Updates the Windows time zone automatically, for example when you travel. Stopping it can leave the time zone at its current setting.",
                "tzautoupdate");
            Add(catalog, InUse, "Helps manage Windows Insider membership and preview builds. Keep it if you use the Insider programme.",
                "wisvc");
            Add(catalog, Keep, "Supports Windows parental controls, such as family settings for a child's account. Stopping it can affect those controls.",
                "WpcMonSvc");

            // Connectivity, remote access and printing
            Add(catalog, InUse, "Lets some older network tools add special traffic handling when this PC shares its internet connection. Keep it if your sharing setup uses those add-ons.",
                "ALG");
            Add(catalog, InUse, "Sets your PC's clock using the mobile network. Keep it if the device relies on its cellular connection for time.",
                "autotimesvc");
            Add(catalog, InUse, "Helps your apps find nearby devices such as printers and other computers automatically. Stopping Bonjour can prevent that discovery.",
                "Bonjour Service");
            Add(catalog, InUse, "Lets someone use this computer remotely through Chrome Remote Desktop. Stopping it can disconnect the session or prevent a new connection.",
                "chromoting");
            Add(catalog, InUse, "Keeps local copies of shared network files so you can open them away from the network. Stopping it can interrupt Offline Files access and syncing.",
                "CscService");
            Add(catalog, InUse, "Helps Windows apps discover and pair with supported devices. Stopping it can interrupt new device pairing.",
                "DeviceAssociationBrokerSvc");
            Add(catalog, InUse, "Lets Windows apps show the list of devices you can connect to, such as a wireless display. Stopping it can interfere with selecting or connecting to a device.",
                "DevicePickerUserSvc");
            Add(catalog, Keep, "Helps Windows set up hardware and network devices. Stopping it can interrupt device or driver installation.",
                "DsmSvc", "NetSetupSvc");
            Add(catalog, InUse, "Signs this PC in to a secured wired network, such as a workplace network that checks each device before allowing access. Stopping it can disconnect such a network.",
                "dot3svc");
            Add(catalog, Keep, "Helps Windows prove your identity on secured Wi-Fi, wired networks and VPNs. Stopping it can prevent connections that require this extra sign-in step.",
                "EapHost");
            Add(catalog, InUse, "Runs small programs that supported Windows tools use to observe or filter network or system activity. Keep it while a tool using eBPF is running.",
                "ebpfsvc");
            Add(catalog, InUse, "Lets this PC share its internet connection with other devices through the Windows mobile hotspot. Stopping it can disconnect those devices.",
                "icssvc");
            Add(catalog, InUse, "Lets Windows translate between older and newer internet address formats, IPv4 and IPv6. Stopping it can break connections that depend on that translation.",
                "IpxlatCfgSvc");
            Add(catalog, InUse, "Builds a map of computers and devices on your local network. Stopping it can prevent Windows or other tools from showing a complete network map.",
                "lltdsvc");
            Add(catalog, InUse, "Manages settings for Windows mobile network hardware. Keep it if your PC connects through a cellular modem.",
                "McmSvc");
            Add(catalog, InUse, "Lets Windows set up and manage printers shared through your organisation's Microsoft cloud print service. Keep it while adding or changing those printers.",
                "McpManagementService");
            Add(catalog, InUse, "Provides the encrypted connection used by MEGA VPN. Stopping it can interrupt the VPN and any connections using it.",
                "MEGAVPNTunnel$mega");
            Add(catalog, InUse, "Connects to disks provided over the network so they appear as local drives. Stopping it can disconnect those disks.",
                "MSiSCSI");
            Add(catalog, InUse, "Shows the status of your organisation's automatic Windows DirectAccess connection. Stopping it can remove those connection status details.",
                "NcaSvc");
            Add(catalog, InUse, "Lets older Windows apps using Microsoft's WCF system share a network port. Stopping it can prevent those apps from accepting connections.",
                "NetTcpPortSharing");
            Add(catalog, InUse, "Lets Windows open files shared by features using the Plan 9 file protocol, such as supported WSL file sharing. Stopping it can interrupt that access.",
                "P9RdrService");
            Add(catalog, InUse, "Lets managed PCs share local copies of work content rather than download the same files repeatedly. Stopping it removes this bandwidth-saving feature.",
                "PeerDistSvc");
            Add(catalog, InUse, "Turns print jobs sent to the PDF24 virtual printer into PDF files. Stopping it can interrupt a PDF job.",
                "PDF24");
            Add(catalog, InUse, "Sets up printers that Windows reaches over the internet or through Microsoft's cloud printing service. Stopping it can cancel printer setup.",
                "PrintDeviceConfigurationService");
            Add(catalog, Keep, "Lets Windows safely carry out print and scan tasks that need extra permissions. Stopping it may affect some printer or scanner operations.",
                "PrintScanBrokerService");
            Add(catalog, InUse, "Starts a dial-up or VPN connection when an app tries to reach a remote network that needs it. Stopping it can prevent that automatic connection.",
                "RasAuto");
            Add(catalog, InUse, "Sets up and manages Windows VPN and dial-up connections. Stopping it may disrupt those connections.",
                "RasMan");
            Add(catalog, InUse, "Lets the PC route network traffic or accept remote connections through Windows Routing and Remote Access. Keep it if the PC provides one of those services.",
                "RemoteAccess");
            Add(catalog, InUse, "Lets authorised remote management tools read or change Windows registry settings on this PC. Stopping it prevents that remote access.",
                "RemoteRegistry");
            Add(catalog, InUse, "Supports Windows Remote Desktop sessions, including sign-in and access to local drives or printers from the session. Keep these services on while someone is connected.",
                "SessionEnv", "TermService", "UmRdpService");
            Add(catalog, InUse, "Receives status alerts from network equipment, such as routers or printers, for monitoring tools. Stopping it prevents those alerts from reaching the tool.",
                "SNMPTrap");
            Add(catalog, InUse, "Remembers the private keys you use to sign in to SSH servers. Stopping it can make new connections ask for a key again or prevent them from signing in.",
                "ssh-agent");
            Add(catalog, InUse, "Makes supported devices and services on this PC discoverable by nearby equipment. Stopping it may prevent other devices from finding them.",
                "upnphost");
            Add(catalog, InUse, "Helps set up Wi-Fi equipment through Windows Connect Now or Wi-Fi Protected Setup. Keep it during that setup.",
                "wcncsvc");
            Add(catalog, InUse, "Lets developers manage and inspect this PC through the Windows Device Portal in a browser. Stopping it can interrupt access to the portal.",
                "WebManagement");
            Add(catalog, InUse, "Windows labels this a web management service for a signed-in user. Its specific uses remain unconfirmed, so leave it to Windows.",
                "WebManagementUser");
            Add(catalog, InUse, "Collects Windows event logs that other computers send to this PC. Stopping it can interrupt central log collection.",
                "Wecsvc");
            Add(catalog, InUse, "Helps devices such as wireless displays, docks or printers connect directly over Wi-Fi without a router. Stopping it can affect those connections.",
                "WFDSConMgrSvc");
            Add(catalog, Keep, "Lets Windows find and connect to Wi-Fi networks and provide a Wi-Fi hotspot. Stopping it can disconnect Wi-Fi.",
                "WlanSvc");
            Add(catalog, InUse, "Manages Windows mobile broadband hardware and eSIM profiles for cellular data. Stopping it can interrupt mobile connections or eSIM setup.",
                "wlpasvc", "WwanSvc");
            Add(catalog, InUse, "Syncs a local copy of work documents with your organisation's Work Folders server. Stopping it pauses syncing.",
                "workfolderssvc");
            Add(catalog, Keep, "Helps a managed PC enforce which network destinations your organisation permits. Stopping this Windows Zero Trust DNS component can affect access under that policy.",
                "ZTHelper");

            // Windows security, device features and gaming
            Add(catalog, InUse, "Manages software-based audio inputs and outputs that Windows apps can use like microphones or speakers. Stopping it can cut audio through those virtual devices.",
                "ApxSvc");
            Add(catalog, Keep, "Reads certificates stored on a smart card and helps Windows set up the reader. Keep it if you use a smart card for sign-in or security.",
                "CertPropSvc");
            Add(catalog, Keep, "Lets Windows recognise you by fingerprint or face for features such as Windows Hello. Stopping it can prevent biometric sign-in.",
                "WbioSrvc");
            Add(catalog, InUse, "Records game clips and captures or broadcasts gameplay through Windows gaming features. Stopping it can interrupt a recording or broadcast.",
                "BcastDVRUserService");
            Add(catalog, InUse, "Lets Windows apps such as video calling programs use the camera and monitors whether that service is working. Stopping it can interrupt camera video.",
                "FrameServer", "FrameServerMonitor");
            Add(catalog, InUse, "Lets supported games and apps read input from controllers and other gaming devices. Stopping it can affect those controls.",
                "GameInputRedistService", "GameInputSvc");
            Add(catalog, InUse, "Provides Windows graphics performance measurements for tools that monitor video or gaming performance. Keep it during a measurement.",
                "GraphicsPerfSvc");
            Add(catalog, Keep, "Helps Hyper-V check that a host is trusted before it runs protected virtual machines. Keep it if your organisation uses shielded virtual machines.",
                "HgClientService");
            Add(catalog, Keep, "Monitors supported Windows updates that are applied without a restart and reports failures. Keep it while Windows applies those updates.",
                "hpatchmon");
            Add(catalog, Keep, "Supports Windows sessions that run apps in a separate, restricted environment. Leave these services to Windows so those apps remain isolated.",
                "IsolationSession", "IsoSessionCore");
            Add(catalog, InUse, "Lets apps open maps that Windows has downloaded for offline use. Stopping it can make those saved maps unavailable.",
                "MapsBroker");
            Add(catalog, InUse, "Lets Microsoft Copilot carry out tasks that require administrator permission. Keep it if you use a Copilot feature that relies on those tasks.",
                "MicrosoftCopilotElevationService");
            Add(catalog, InUse, "Supports features for a digital pen, such as pen input and pen-specific actions. Keep it if you use a Windows pen.",
                "PenService");
            Add(catalog, Keep, "Helps Windows communicate with Microsoft Pluton security hardware on supported Qualcomm devices. Keep it if your device uses this hardware protection.",
                "PlutonQcService");
            Add(catalog, InUse, "Lets Microsoft Store apps be sent to this PC for installation from elsewhere. Stopping it can interrupt remote installation.",
                "PushToInstall");
            Add(catalog, InUse, "Runs features used on Windows computers set up as shop-floor demonstration units. Keep it if the PC is in retail demo mode.",
                "RetailDemo");
            Add(catalog, InUse, "Helps some older apps find network services by name. Keep it if you rely on a legacy app that uses the former Windows RPC directory.",
                "RpcLocator");
            Add(catalog, Keep, "Helps Windows find smart card readers, sign in with a card and apply rules such as locking when the card is removed. Keep these services if you use a smart card.",
                "SCardSvr", "ScDeviceEnum", "SCPolicySvc");
            Add(catalog, InUse, "Supports payments and wallet features that use protected hardware, such as compatible contactless devices. Stopping it can affect those features.",
                "SEMgrSvc", "WalletService");
            Add(catalog, Keep, "Sends security activity from a managed PC to Microsoft Defender for Endpoint for monitoring. Stopping it can interrupt your organisation's security monitoring.",
                "Sense");
            Add(catalog, InUse, "Lets Windows and apps use device sensor readings, for example when adjusting brightness automatically. Stopping it can affect sensor-based features.",
                "SensorDataService", "SensrSvc");
            Add(catalog, InUse, "Helps Windows apps send or receive text messages or use telephone devices. Stopping it can disrupt those functions.",
                "SmsRouter", "TapiSrv");
            Add(catalog, InUse, "Lets Windows open a linked app when a scanner or camera sends an event. Stopping it can prevent the app from opening automatically.",
                "WiaRpc");
            Add(catalog, Keep, "Lets Windows use third-party encryption software when checking security rules for a connected mail account. Stopping it can interfere with those checks.",
                "WEPHOSTSVC");
            Add(catalog, InUse, "Helps Windows discover portable devices such as phones and cameras for transferring or syncing files. Stopping it can interrupt access to those devices.",
                "WPDBusEnum");
            Add(catalog, Keep, "Lets Windows software communicate with its AI Fabric component. The exact features that depend on it are unconfirmed.",
                "WSAIFabricSvc");
            Add(catalog, InUse, "Lets games and apps sign in to Xbox and connect to Xbox online features. Stopping these services can interrupt Xbox access.",
                "XblAuthManager", "XboxNetApiSvc");
            Add(catalog, InUse, "Syncs game saves for supported Xbox games. Stopping it can delay keeping saves up to date across devices.",
                "XblGameSave");
            Add(catalog, InUse, "Supports Xbox accessories such as controllers and their game-specific settings. Stopping these services can affect those device features.",
                "XboxGipSvc", "XboxService");

            // Storage, virtualisation, maintenance and diagnostics
            Add(catalog, InUse, "Windows lists this as its Aggregated Data Platform service. Its specific jobs and the effects of stopping it are unconfirmed.",
                "ADPSvc");
            Add(catalog, InUse, "Reads file contents for AnyTXT Searcher so you can look up words inside documents. Stopping it pauses index updates.",
                "ATService");
            Add(catalog, InUse, "Backs up and restores supported Windows apps and settings using online storage. Keep it during backup or recovery.",
                "CloudBackupRestoreSvc");
            Add(catalog, InUse, "Helps Codex run Windows commands in a restricted environment. Stopping it can interrupt Codex tasks that rely on that protection.",
                "CodexSandboxService.OpenAI.Codex");
            Add(catalog, InUse, "Lets Docker Desktop manage virtual machines for its Hyper-V backend and Windows containers. Close those workloads normally before stopping it.",
                "com.docker.service");
            Add(catalog, InUse, "Carries out Windows drive maintenance, such as optimising hard drives or SSDs. Stopping it can interrupt a maintenance pass.",
                "defragsvc");
            Add(catalog, InUse, "Helps Windows diagnose problems and run automatic troubleshooting or repair. Keep these services while Windows is checking or fixing an issue.",
                "diagsvc", "TroubleshootingSvc");
            Add(catalog, InUse, "Windows describes this as a service for blocking dialog boxes. The exact apps and features that rely on it are unconfirmed.",
                "DialogBlockingService");
            Add(catalog, InUse, "Keeps past copies of personal files through Windows File History. Stopping it pauses that backup.",
                "fhsvc");
            Add(catalog, InUse, "Helps apps keep changes in step when one operation involves multiple systems, such as two databases. Stopping these services can interrupt those operations.",
                "KtmRm", "MSDTC");
            Add(catalog, InUse, "Collects measurements such as processor or disk activity for monitoring and diagnostic tools. Keep these services while recording or checking performance.",
                "pla", "wmiApSrv");
            Add(catalog, InUse, "Saves storage space on compatible ReFS drives by compressing data or keeping a single copy of repeated data. Keep it while that work is running.",
                "refsdedupsvc");
            Add(catalog, InUse, "Checks a drive when Windows detects a possible file-system problem. Stopping it can interrupt the check.",
                "svsvc");
            Add(catalog, InUse, "Helps Windows manage groups of drives and move data between faster and slower storage. Keep these services during Storage Spaces management or optimisation.",
                "smphost", "TieringEngineService");
            Add(catalog, InUse, "Lets older Windows disk tools manage drives, partitions and storage arrays. Keep it while using a tool that needs this service.",
                "vds");
            Add(catalog, InUse, "Lets the main Hyper-V computer copy files directly into a virtual machine. Stopping it can prevent those transfers.",
                "vmicguestinterface");
            Add(catalog, InUse, "Tells the main Hyper-V computer whether a virtual machine is still responding. Stopping it can make that health status unavailable.",
                "vmicheartbeat");
            Add(catalog, InUse, "Lets a Hyper-V virtual machine share basic information, such as its Windows version, with the computer running it. Stopping it can interrupt that exchange.",
                "vmickvpexchange");
            Add(catalog, InUse, "Helps the main Hyper-V computer communicate with a virtual machine through enhanced Remote Desktop. Stopping it can affect that connection.",
                "vmicrdv");
            Add(catalog, InUse, "Lets the main Hyper-V computer ask a virtual machine to shut down cleanly. Stopping it can prevent a normal shutdown from the host controls.",
                "vmicshutdown");
            Add(catalog, InUse, "Keeps a virtual machine's clock in sync with the computer running it. Stopping it can let the virtual machine's time drift.",
                "vmictimesync");
            Add(catalog, InUse, "Lets an administrator use PowerShell to manage a Hyper-V virtual machine directly, even when the virtual machine has no network connection. Stopping it can interrupt that access.",
                "vmicvmsession");
            Add(catalog, InUse, "Helps Hyper-V back up a running virtual machine by taking a consistent Windows snapshot of its data. Stopping it can interrupt that backup.",
                "vmicvss");
            Add(catalog, InUse, "Helps some Windows apps draw Direct3D graphics in software instead of using a graphics card. Stopping it can affect those apps.",
                "WarpJITSvc");
            Add(catalog, InUse, "Runs Windows Backup and system recovery operations. Stopping it can interrupt a backup or restore.",
                "wbengine");
            Add(catalog, InUse, "Helps Windows collect, display and report information after an app crashes. Stopping these services can interrupt crash reporting.",
                "wercplsupport", "WerSvc");
            Add(catalog, InUse, "Summarises how Windows is used and how well it is working. Windows uses these summaries for automatic repair and optional personalised features.",
                "wuqisvc");

            // Installed vendor apps and game components
            Add(catalog, InUse, "Runs background tasks for CCleaner 7, such as scheduled work you have configured. Stopping it can interrupt that work.",
                "CCleaner7");
            Add(catalog, InUse, "Helps Razer Cortex organise and launch your games. Keep it if you start games through Cortex.",
                "CortexLauncherService");
            Add(catalog, Keep, "Keeps Microsoft Edge and its components up to date, including security fixes. Stopping it can interrupt an update.",
                "edgeupdate", "edgeupdatem");
            Add(catalog, InUse, "Lets Microsoft Edge perform operations that require administrator access, such as some install or update tasks. Keep it while those operations run.",
                "MicrosoftEdgeElevationService");
            Add(catalog, Keep, "Keeps the Epic Games Launcher up to date. Stopping it can interrupt a launcher update.",
                "EpicGamesUpdater");
            Add(catalog, InUse, "Supports online features in games and apps built on Epic Online Services. Stopping it can interfere with those features.",
                "EpicOnlineServices");
            Add(catalog, InUse, "Lets NVIDIA FrameView record gaming performance, such as frame rates. Keep it while measuring performance.",
                "FvSvc");
            Add(catalog, InUse, "Helps GOG Galaxy communicate with games and carry out installs, updates or other tasks that require extra permissions. Keep these services during those operations.",
                "GalaxyClientService", "GalaxyCommunication");
            Add(catalog, Keep, "Lets Google Chrome carry out certain recovery and protected-data operations that require administrator access. Keep it while Chrome uses those functions.",
                "GoogleChromeElevationService");
            Add(catalog, Keep, "Installs updates for Google software, including Chrome security fixes. Stopping these services can interrupt an update.",
                "GoogleUpdaterInternalService", "GoogleUpdaterService");
            Add(catalog, InUse, "Lets compatible games send vibration or tactile effects to supported Razer hardware. Stopping it can remove those effects.",
                "HapticService");
            Add(catalog, InUse, "Lets Firefox or Thunderbird install updates in the background. Stopping it can interrupt an update.",
                "MozillaMaintenance");
            Add(catalog, InUse, "Lets Muse Hub verify your account and your access to the software it manages. Stopping it can interrupt sign-in or authorisation.",
                "MuseAuthService");
            Add(catalog, InUse, "Installs updates for software managed by Muse Hub. Stopping it can interrupt an update.",
                "MuseHubUpdaterService");
            Add(catalog, Keep, "Updates the OneDrive application. Keep it while OneDrive checks for or installs an update.",
                "OneDrive Updater Service");
            Add(catalog, InUse, "Checks iLok licences for supported software, such as some audio plug-ins. Stopping it may prevent those apps or plug-ins from opening.",
                "PaceLicenseDServices");
            Add(catalog, InUse, "Lets PingPlotter record network connection measurements. Stopping it can interrupt a monitoring or recording session.",
                "PingPlotter5");
            Add(catalog, InUse, "Helps troubleshoot Razer Chroma lighting controls that games or desktop apps use. Keep it while diagnosing a lighting issue.",
                "Razer Chroma SDK Diagnostic Service");
            Add(catalog, InUse, "Lets supported games and desktop apps control Razer Chroma lighting. Stopping these services can interrupt lighting effects.",
                "Razer Chroma SDK Server", "Razer Chroma SDK Service");
            Add(catalog, InUse, "Lets supported streaming tools control Razer Chroma lighting. Stopping it can interrupt lighting tied to a stream.",
                "Razer Chroma Stream Server");
            Add(catalog, InUse, "Lets Razer software perform device or software setup that requires administrator access. Keep it during setup or configuration changes.",
                "Razer Elevation Service");
            Add(catalog, InUse, "Lets Razer software find and manage games installed on this PC. Stopping it can interfere with game discovery or management.",
                "Razer Game Manager Service 3");
            Add(catalog, InUse, "Supports audio controls and features provided by the Realtek driver, such as headphone or speaker settings. Stopping it can affect those controls.",
                "RtkAudioUniversalService");
            Add(catalog, InUse, "Helps Razer Central use online account features. Stopping it can interrupt Razer functions that rely on that connection.",
                "RzActionSvc");
            Add(catalog, InUse, "Lets Sonarworks SoundID Reference apply its speaker or headphone sound corrections in Windows. Stopping these services can interrupt those settings or the virtual audio device.",
                "Sonarworks Driver Interface", "SonarworksAPOConfigService", "SonarworksWDMDriverService");
            Add(catalog, InUse, "Supports Stardock Start11, which changes the appearance and behaviour of the Windows Start menu and taskbar. Stopping it may affect those customisations.",
                "Start11");
            Add(catalog, InUse, "Helps Steam carry out tasks that require administrator access, such as some installs or updates. Keep it during those operations.",
                "Steam Client Service");
            Add(catalog, InUse, "Helps UA Connect install or update software for Universal Audio equipment. Stopping it can interrupt an install or update.",
                "UAHelperService");
            Add(catalog, InUse, "Lets Ubisoft Connect install or update games when the operation requires administrator access. Keep it during those operations.",
                "UpcElevationService");
        }
    }
}
