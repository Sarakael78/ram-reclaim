using System.Collections.Generic;

namespace RamReclaim
{
    internal sealed partial class ServiceAdvice
    {
        private static void AddRunningServiceAdvice(Dictionary<string, ServiceAdvice> catalog)
        {
            // Match SCM service names. Descriptions are based on installed Windows service data and Microsoft Learn.
            // https://learn.microsoft.com/windows/iot/iot-enterprise/optimize/services
            // https://learn.microsoft.com/windows/application-management/per-user-services-in-windows
            Add(catalog, Keep, "Windows uses this to set up new hardware and install its drivers. Stopping it can prevent a device such as a new printer or USB accessory from working.",
                "DeviceInstall");
            Add(catalog, Keep, "Windows uses this to configure monitors and remote displays. Stopping it can interfere with changes such as connecting another screen.",
                "DispBrokerDesktopSvc");
            Add(catalog, Keep, "This manages display features such as brightness on supported screens. Stopping it can interfere with those adjustments.",
                "DisplayEnhancementService");
            Add(catalog, Keep, "Windows sends events such as signing in or out to apps through these services. Stopping them can prevent apps from reacting to those changes.",
                "EventSystem", "SENS");
            Add(catalog, Keep, "This saves information about fonts so apps can show text more quickly. Apps may take longer to load fonts while it is stopped.",
                "FontCache");
            Add(catalog, Keep, "Windows applies settings set by an administrator through Group Policy. Stopping it can prevent workplace policies, such as required security settings, from being applied.",
                "gpsvc");
            Add(catalog, Keep, "Windows uses this for special buttons on devices such as a keyboard or remote control. Volume or similar buttons may stop responding.",
                "hidserv");
            Add(catalog, Keep, "Windows uses these services to secure network traffic through IPsec. Stopping them can disrupt an IPsec VPN or a network that requires those security rules.",
                "IKEEXT", "PolicyAgent");
            Add(catalog, Keep, "Windows uses this for storage settings and for adding external storage. Those settings or storage setup features can be affected while it is stopped.",
                "StorSvc");
            Add(catalog, Keep, "Windows uses this to help frequently used apps load faster. Some apps may take longer to start while it is stopped.",
                "SysMain");
            Add(catalog, Keep, "Windows uses these services to let installed apps run work in the background. An app may stop carrying out its background tasks.",
                "SystemEventsBroker", "TimeBrokerSvc");
            Add(catalog, Keep, "Windows uses this for the touch keyboard, handwriting and input methods for different writing systems. Those ways of entering text may stop working.",
                "TextInputManagementService");
            Add(catalog, Keep, "Windows says this service coordinates parts of its desktop interface. Let Windows manage it because the specific features that rely on it are unconfirmed.",
                "UdkUserSvc");
            Add(catalog, Keep, "Windows uses this to check product activation and software licences. Stopping it can interfere with activation or licence checks.",
                "sppsvc");
            Add(catalog, Keep, "This lets you sign in to Windows with a Microsoft account. Stopping it can prevent a new Microsoft account sign-in.",
                "wlidsvc");
            Add(catalog, Keep, "Windows uses this to sign you in to apps or online services with an account you have already added. Stopping it can interrupt those sign-ins.",
                "TokenBroker");

            Add(catalog, InUse, "Windows uses this to install, update or remove packaged apps, such as apps from the Microsoft Store. Stopping it can interrupt those changes.",
                "AppXSvc");
            Add(catalog, InUse, "Windows uses this to check whether an app has permission to use something like your camera, microphone or location. Stopping it can prevent apps accessing those features.",
                "camsvc");
            Add(catalog, InUse, "This lets apps look for connected devices in the background. An app may miss a device it would normally find automatically.",
                "DevQueryBroker");
            Add(catalog, InUse, "Windows troubleshooting tools use these services to detect and diagnose problems, such as a connection fault. Some checks may fail while they are stopped.",
                "DPS", "WdiServiceHost", "WdiSystemHost");
            Add(catalog, InUse, "Windows uses this to pass data between apps. Stopping it can interrupt functions where one app hands information to another.",
                "DsSvc");
            Add(catalog, InUse, "Windows uses this to count network data usage and apply data limits. Its usage totals or data-limit features may be affected while it is stopped.",
                "DusmSvc");
            Add(catalog, InUse, "Windows uses this to look for devices and resources on the local network, such as discoverable printers. Stopping it can prevent automatic discovery.",
                "fdPHost");
            Add(catalog, InUse, "This makes your PC and the resources it publishes visible under Network in File Explorer on other PCs. Stopping it can make them harder for those devices to discover.",
                "FDResPub");
            Add(catalog, InUse, "Microsoft Store uses this to install and update apps. Stopping it can interrupt an installation or update from the Store.",
                "InstallService");
            Add(catalog, InUse, "Windows uses this to check licences for Microsoft Store apps and content. Some Store apps may fail to open or unlock features if it cannot check the licence.",
                "LicenseManager");
            Add(catalog, InUse, "This supports specialised network connections, for example forwarding traffic to another address with Windows Port Proxy. Stopping it may break those connections.",
                "IpHlpSvc");
            Add(catalog, InUse, "Windows uses this to find older network devices by name. Stopping it may make some older file shares, printers or network sign-ins unavailable.",
                "lmhosts");
            Add(catalog, InUse, "Some packaged Windows apps use this to connect to the internet and receive alerts. Notifications such as a new message may be delayed or missing.",
                "NcbService");
            Add(catalog, InUse, "Windows uses this to show and manage network connections. Stopping it can interfere with viewing or changing connection settings.",
                "Netman");
            Add(catalog, InUse, "This runs parts of the NVIDIA graphics software. Stopping it may interrupt NVIDIA utilities or driver features that depend on it.",
                "NvContainerLocalSystem");
            // NVIDIA identifies the display container in its Windows vGPU licensing support guidance.
            // https://nvidia.custhelp.com/app/answers/detail/a_id/4687
            Add(catalog, InUse, "This runs parts of the NVIDIA display software. Stopping it may make NVIDIA Control Panel or some display settings unavailable.",
                "NVDisplay.ContainerLocalSystem");
            Add(catalog, InUse, "Windows uses this to manage wireless radios and airplane mode. Stopping it can interfere with switching those features on or off.",
                "RmSvc");
            Add(catalog, InUse, "Windows uses this when you start a program with someone else's Windows account, for example Run as different user. That action may fail while it is stopped.",
                "seclogon");
            Add(catalog, InUse, "This supports Windows VPN connections that use the SSTP protocol. Stopping it can prevent connecting through that type of VPN.",
                "SstpSvc");
            Add(catalog, InUse, "Windows uses this to apply desktop and accessibility themes. Appearance settings such as colours may not apply correctly while it is stopped.",
                "Themes");
            // The installed description identifies device monitoring for Windows experiences.
            Add(catalog, InUse, "Windows uses this to look for device performance problems. Stopping it pauses that monitoring. Its specific app dependencies are unconfirmed.",
                "whesvc");
            Add(catalog, InUse, "Some apps use this to discover the web proxy on a network. Stopping it can interrupt those apps' internet access where automatic proxy setup is required.",
                "WinHttpAutoProxySvc");

            Add(catalog, Review, "Windows can use this to find and set up compatible devices on your local network, such as a network scanner. Stopping it pauses automatic setup.",
                "NcdAutoSetup");
            Add(catalog, Review, "Windows uses this to detect some known problems when older apps install or run. Stopping it can prevent compatibility prompts or fixes from appearing.",
                "PcaSvc");
            Add(catalog, Review, "This helps supported apps give audio or video traffic priority on your home network. Stopping it may make those streams less reliable on a busy connection.",
                "QWAVE");
            Add(catalog, Review, "Windows uses sensors for features such as automatically rotating the screen. Those features may stop updating while it is stopped.",
                "SensorService");
            Add(catalog, Review, "Windows uses this to show AutoPlay choices when you connect a device or insert media. Those prompts may no longer appear.",
                "ShellHWDetection");
            Add(catalog, Review, "Windows uses this to keep shortcuts working when linked files move on supported Windows drives or shares. Shortcuts may break after a move while it is stopped.",
                "TrkWks");
        }
    }
}
