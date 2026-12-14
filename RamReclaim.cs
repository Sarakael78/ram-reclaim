using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("RAM Reclaim")]

namespace RamReclaim
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            using (var instance = new Mutex(false, @"Local\RamReclaim"))
            {
                bool acquired;
                try { acquired = instance.WaitOne(0); }
                catch (AbandonedMutexException) { acquired = true; }
                if (!acquired)
                {
                    MessageBox.Show("RAM Reclaim is already open.", "RAM Reclaim");
                    return;
                }
                try
                {
                    Application.EnableVisualStyles();
                    Application.SetCompatibleTextRenderingDefault(false);
                    var profile = new CloseProfile(PreferencesPath());
                    Application.Run(new ReclaimForm(profile));
                }
                catch (Exception error)
                {
                    MessageBox.Show(error.Message, "RAM Reclaim", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
                finally { instance.ReleaseMutex(); }
            }
        }

        private static string PreferencesPath()
        {
            string directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RamReclaim");
            Directory.CreateDirectory(directory);
            return Path.Combine(directory, "close-apps.txt");
        }
    }

    internal static class WindowsPrivilege
    {
        private const int TokenElevation = 20;
        internal static readonly bool IsAdministrator = ReadAdministratorToken();

        private static bool ReadAdministratorToken()
        {
            try
            {
                using (var identity = System.Security.Principal.WindowsIdentity.GetCurrent())
                {
                    var principal = new System.Security.Principal.WindowsPrincipal(identity);
                    bool elevated;
                    return principal.IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator)
                        && TryReadElevation(identity.Token, out elevated) && elevated;
                }
            }
            catch (System.Security.SecurityException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
            catch (Win32Exception) { return false; }
        }

        internal static bool TryReadElevation(IntPtr token, out bool elevated)
        {
            int value, returned;
            bool known = GetTokenInformation(token, TokenElevation, out value, sizeof(int), out returned)
                && returned == sizeof(int);
            elevated = known && value != 0;
            return known;
        }

        [DllImport("advapi32.dll", SetLastError = true)] private static extern bool GetTokenInformation(
            IntPtr token, int informationClass, out int information, int length, out int returnedLength);
    }

    internal sealed class CloseProfile
    {
        private const string ReopenPrefix = "reopen-app:";
        private readonly string file;
        private readonly HashSet<string> paths;
        internal string DataDirectory { get { return Path.GetDirectoryName(file); } }

        internal CloseProfile(string file)
        {
            this.file = file;
            try { paths = new HashSet<string>(File.ReadAllLines(file), StringComparer.OrdinalIgnoreCase); }
            catch (FileNotFoundException) { paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase); }
        }

        internal bool Closes(string path) { return paths.Contains(path); }

        internal HashSet<string> SnapshotChoices()
        {
            return new HashSet<string>(paths, paths.Comparer);
        }

        internal IEnumerable<string> SavedDesktopExecutables()
        {
            return paths.Select(path => path.StartsWith(ReopenPrefix, StringComparison.OrdinalIgnoreCase)
                    ? path.Substring(ReopenPrefix.Length) : path)
                .Where(Desktop.CanReopenExecutable).Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(path => path, StringComparer.OrdinalIgnoreCase);
        }

        internal bool HasSavedDesktopExecutable(string path)
        {
            return Closes(path) || Closes(ReopenPrefix + path);
        }

        internal void RememberDesktopExecutables(IEnumerable<string> pathsToReopen)
        {
            SetClose(pathsToReopen.Select(path => ReopenPrefix + path), true);
        }

        internal void SetClose(string path, bool close)
        {
            SetClose(new[] { path }, close);
        }

        internal void SetClose(IEnumerable<string> targets, bool close)
        {
            var next = new HashSet<string>(paths, paths.Comparer);
            if (close) next.UnionWith(targets);
            else next.ExceptWith(targets);
            if (next.SetEquals(paths)) return;

            string temporary = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllLines(temporary, next.OrderBy(item => item, StringComparer.OrdinalIgnoreCase));
                if (File.Exists(file)) File.Replace(temporary, file, null);
                else File.Move(temporary, file);
                paths.Clear();
                paths.UnionWith(next);
            }
            finally
            {
                if (File.Exists(temporary)) File.Delete(temporary);
            }
        }
    }

    internal sealed class AppWindow
    {
        internal IntPtr Handle;
        internal uint ThreadId;
        internal int ProcessId;
        internal DateTime Started;
        internal string Path;
        internal string Caption;
        internal string WindowClass;
    }

    internal sealed class DesktopApp
    {
        internal string Name;
        internal string Path;
        internal long ResidentBytes;
        internal bool Protected;
        internal bool Closed;
        internal string ProtectionReason;
        internal readonly List<AppWindow> Windows = new List<AppWindow>();
    }

    internal sealed class DesktopSnapshot
    {
        internal readonly List<DesktopApp> Apps = new List<DesktopApp>();
        internal readonly HashSet<string> RunningPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        internal ulong AvailableBytes;
        internal ulong TotalBytes;
        internal long WslResidentBytes;
    }

    internal static class Desktop
    {
        private const uint QueryLimited = 0x1000;
        private const uint TokenQuery = 0x0008;
        private const int InsufficientBuffer = 122;
        private const uint WmClose = 0x0010;
        private const uint GetOwnerWindow = 4;
        private const int WindowStyle = -16;
        private const int ExtendedStyle = -20;
        private const int ChildWindow = 0x40000000;
        private const int SystemMenu = 0x00080000;
        private const int ResizeFrame = 0x00040000;
        private const int MinimizeButton = 0x00020000;
        private const int MaximizeButton = 0x00010000;
        private const int ToolWindow = 0x00000080;
        private const int AppWindowStyle = 0x00040000;
        private const int NoActivate = 0x08000000;
        private const int DwmCloaked = 14;
        private const int AppCloak = 1;
        private const int ShellCloak = 2;
        private static readonly string windowsDirectory =
            Environment.GetFolderPath(Environment.SpecialFolder.Windows).TrimEnd('\\') + "\\";
        private static readonly HashSet<string> protectedNames = new HashSet<string>(
            new[] { "ApplicationFrameHost", "bash", "cmd", "codex", "codex-app", "com.docker.backend",
                "conhost", "Docker Desktop", "OpenConsole", "powershell", "pwsh",
                "strata-desktop", "WindowsTerminal", "wt", "wsl", "wslhost", "WWAHost" },
            StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> shellWindowClasses = new HashSet<string>(
            new[] { "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd",
                "TaskListThumbnailWnd", "TaskListOverlayWnd", "Shell_InputSwitchTopLevelWindow",
                "MultitaskingViewFrame", "DesktopBackgroundClass" }, StringComparer.OrdinalIgnoreCase);
        private static readonly uint sessionId;
        private static readonly string ownPath;
        private static readonly System.Security.Principal.SecurityIdentifier currentUser;

        static Desktop()
        {
            using (var current = Process.GetCurrentProcess())
            {
                sessionId = (uint)current.SessionId;
                ownPath = current.MainModule.FileName;
            }
            using (var identity = System.Security.Principal.WindowsIdentity.GetCurrent())
                currentUser = identity.User;
        }

        internal static bool IsProtected(string path)
        {
            return ProtectedPathReason(path) != null;
        }

        internal static bool CanReopenExecutable(string path)
        {
            if (string.IsNullOrEmpty(path) || !path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return false;
            try
            {
                return Path.IsPathRooted(path)
                    && string.Equals(path, Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase)
                    && !IsProtected(path) && File.Exists(path);
            }
            catch (ArgumentException) { return false; }
            catch (IOException) { return false; }
            catch (NotSupportedException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        internal static void IncludeSavedApps(DesktopSnapshot snapshot, IEnumerable<string> savedExecutables)
        {
            RegisteredDesktopApps.IncludeWindowless(snapshot);
            var listed = new HashSet<string>(snapshot.Apps.Select(app => app.Path), StringComparer.OrdinalIgnoreCase);
            foreach (var path in savedExecutables)
                if (!snapshot.RunningPaths.Contains(path) && listed.Add(path))
                    snapshot.Apps.Add(new DesktopApp { Name = Path.GetFileNameWithoutExtension(path), Path = path, Closed = true });
        }

        private static string ProtectedPathReason(string path)
        {
            if (string.IsNullOrEmpty(path)) return "Executable unavailable";
            if (string.Equals(path, ownPath, StringComparison.OrdinalIgnoreCase)) return "RAM Reclaim";
            if (path.StartsWith(windowsDirectory, StringComparison.OrdinalIgnoreCase)) return "Windows-managed";
            string name = Path.GetFileNameWithoutExtension(path);
            if (string.Equals(name, "strata-desktop", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "Docker Desktop", StringComparison.OrdinalIgnoreCase))
                return "Manage in Workloads";
            return protectedNames.Contains(name) ? "Protected app" : null;
        }

        internal static ulong AvailablePhysicalMemory()
        {
            ulong total;
            return AvailablePhysicalMemory(out total);
        }

        internal static ulong AvailablePhysicalMemory(out ulong total)
        {
            var memory = new MemoryStatus { Length = (uint)Marshal.SizeOf(typeof(MemoryStatus)) };
            bool read = GlobalMemoryStatusEx(ref memory);
            total = read ? memory.TotalPhysical : 0;
            return read ? memory.AvailablePhysical : 0;
        }

        internal static DesktopSnapshot Capture()
        {
            var snapshot = new DesktopSnapshot();
            snapshot.AvailableBytes = AvailablePhysicalMemory(out snapshot.TotalBytes);

            // Inventory windows before reading process metadata so restricted processes still appear.
            var windows = new List<AppWindow>();
            EnumWindows(delegate(IntPtr window, IntPtr unused)
            {
                string windowClass = ClassName(window);
                if (!IsUserWindow(window, windowClass)) return true;
                int id;
                uint thread = GetWindowThreadProcessId(window, out id);
                if (thread != 0)
                    windows.Add(new AppWindow { Handle = window, ThreadId = thread, ProcessId = id,
                        Caption = WindowCaption(window), WindowClass = windowClass });
                return true;
            }, IntPtr.Zero);

            var processes = new Dictionary<int, ProcessRecord>();
            var residentByPath = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            var windowOwners = new HashSet<int>(windows.Select(window => window.ProcessId));
            foreach (var process in Process.GetProcesses())
            using (process)
            {
                var entry = ReadProcess(process, windowOwners.Contains(process.Id), snapshot);
                if (entry == null) continue;
                processes[process.Id] = entry;
                if (string.IsNullOrEmpty(entry.Path)) continue;
                snapshot.RunningPaths.Add(entry.Path);
                long previous;
                residentByPath.TryGetValue(entry.Path, out previous);
                residentByPath[entry.Path] = previous + entry.ResidentBytes;
            }

            var groups = new Dictionary<string, DesktopApp>(StringComparer.OrdinalIgnoreCase);
            foreach (var window in windows)
            {
                ProcessRecord owner;
                processes.TryGetValue(window.ProcessId, out owner);
                if (owner != null)
                {
                    window.Path = owner.Path;
                    window.Started = owner.Started;
                }

                bool hosted = IsHosted(window, owner);
                ProcessRecord appProcess = hosted ? FindHostedApp(window, processes) : owner;
                string path = appProcess == null ? null : appProcess.Path;
                string protection = hosted ? "Windows-hosted app"
                    : owner == null ? "Process identity unavailable" : owner.ProtectionReason;
                string key = !string.IsNullOrEmpty(path) ? path : hosted ? "hosted:" + window.Handle.ToInt64()
                    : "unknown:" + window.ProcessId;
                DesktopApp app;
                if (!groups.TryGetValue(key, out app))
                {
                    long residentBytes;
                    if (path == null || !residentByPath.TryGetValue(path, out residentBytes))
                        residentBytes = appProcess == null ? 0 : appProcess.ResidentBytes;
                    app = new DesktopApp { Name = AppName(window, appProcess, hosted), Path = path,
                        ResidentBytes = residentBytes };
                    groups.Add(key, app);
                }

                if (protection != null)
                {
                    app.Protected = true;
                    app.ProtectionReason = protection;
                }
                app.Windows.Add(window);
            }

            snapshot.Apps.AddRange(groups.Values.OrderByDescending(app => app.ResidentBytes).ThenBy(app => app.Name));
            return snapshot;
        }

        private sealed class ProcessRecord
        {
            internal string Name;
            internal string Path;
            internal DateTime Started;
            internal long ResidentBytes;
            internal string ProtectionReason;
        }

        private static ProcessRecord ReadProcess(Process process, bool checkWindowOwner, DesktopSnapshot snapshot)
        {
            try
            {
                if (process.ProcessName.Equals("vmmemWSL", StringComparison.OrdinalIgnoreCase))
                    snapshot.WslResidentBytes += ReadResidentMemory(process);

                uint session;
                if (!ProcessIdToSessionId(process.Id, out session) || session != sessionId) return null;

                var entry = new ProcessRecord { Name = process.ProcessName, ResidentBytes = ReadResidentMemory(process) };
                using (var handle = OpenProcess(QueryLimited, false, process.Id))
                {
                    entry.Path = ImagePath(handle);
                    if (checkWindowOwner)
                    {
                        entry.Started = CreationTime(handle);
                        entry.ProtectionReason = ProcessProtection(handle, entry.Path, entry.Started);
                    }
                }
                return entry;
            }
            catch (Win32Exception) { return null; }
            catch (InvalidOperationException) { return null; }
        }

        private static long ReadResidentMemory(Process process)
        {
            try { return process.WorkingSet64; }
            catch (Win32Exception) { return 0; }
            catch (InvalidOperationException) { return 0; }
        }

        private static bool IsHosted(AppWindow window, ProcessRecord owner)
        {
            return window.WindowClass.Equals("ApplicationFrameWindow", StringComparison.Ordinal)
                || (owner != null && (owner.Name.Equals("ApplicationFrameHost", StringComparison.OrdinalIgnoreCase)
                    || owner.Name.Equals("WWAHost", StringComparison.OrdinalIgnoreCase)));
        }

        private static ProcessRecord FindHostedApp(AppWindow window, Dictionary<int, ProcessRecord> processes)
        {
            ProcessRecord app = null;
            EnumChildWindows(window.Handle, delegate(IntPtr child, IntPtr unused)
            {
                if (!ClassName(child).Equals("Windows.UI.Core.CoreWindow", StringComparison.Ordinal)) return true;
                int childId;
                if (GetWindowThreadProcessId(child, out childId) == 0 || childId == window.ProcessId) return true;
                return !processes.TryGetValue(childId, out app);
            }, IntPtr.Zero);
            return app;
        }

        private static string AppName(AppWindow window, ProcessRecord app, bool hosted)
        {
            if (string.Equals(window.WindowClass, "CabinetWClass", StringComparison.Ordinal)) return "File Explorer";
            if (app != null && string.Equals(app.Path, ownPath, StringComparison.OrdinalIgnoreCase)) return "RAM Reclaim";
            if ((hosted || app == null || app.Path == null) && !string.IsNullOrWhiteSpace(window.Caption))
                return window.Caption;
            if (app != null)
                return app.Path == null ? app.Name : Path.GetFileNameWithoutExtension(app.Path);
            return "App window (PID " + window.ProcessId + ")";
        }

        internal static bool RequestClose(AppWindow window, CloseProfile profile)
        {
            if (IsProtected(window.Path) || !profile.Closes(window.Path)) return false;
            try
            {
                // Keep the exact process handle open while validating identity and sending the request.
                using (var handle = OpenProcess(QueryLimited, false, window.ProcessId))
                {
                    uint session;
                    if (handle.IsInvalid || !ProcessIdToSessionId(window.ProcessId, out session) || session != sessionId)
                        return false;

                    string path = ImagePath(handle);
                    DateTime started = CreationTime(handle);
                    if (started != window.Started
                        || !string.Equals(path, window.Path, StringComparison.OrdinalIgnoreCase)
                        || ProcessProtection(handle, path, started) != null)
                        return false;

                    int currentId;
                    string windowClass = ClassName(window.Handle);
                    uint currentThread = GetWindowThreadProcessId(window.Handle, out currentId);
                    return currentThread == window.ThreadId && currentId == window.ProcessId
                        && !IsHosted(window, null) && window.WindowClass == windowClass
                        && IsUserWindow(window.Handle, windowClass) && IsWindowEnabled(window.Handle)
                        && PostMessage(window.Handle, WmClose, IntPtr.Zero, IntPtr.Zero);
                }
            }
            catch (Win32Exception) { return false; }
            catch (InvalidOperationException) { return false; }
            catch (ArgumentException) { return false; }
        }

        private static string ProcessProtection(Microsoft.Win32.SafeHandles.SafeProcessHandle handle,
            string path, DateTime started)
        {
            string reason = ProtectedPathReason(path);
            if (reason != null) return reason;
            if (handle.IsInvalid || started == DateTime.MinValue) return "Process identity unavailable";

            bool critical;
            if (!IsProcessCritical(handle, out critical) || critical) return "Windows access restricted";

            Microsoft.Win32.SafeHandles.SafeAccessTokenHandle token;
            if (!OpenProcessToken(handle, TokenQuery, out token)) return "Process ownership unavailable";
            using (token)
            {
                try
                {
                    using (var identity = new System.Security.Principal.WindowsIdentity(token.DangerousGetHandle()))
                    {
                        if (currentUser == null || !currentUser.Equals(identity.User)) return "Different Windows account";
                    }
                }
                catch (System.Security.SecurityException) { return "Process ownership unavailable"; }
                catch (UnauthorizedAccessException) { return "Process ownership unavailable"; }

                bool elevated;
                if (!WindowsPrivilege.TryReadElevation(token.DangerousGetHandle(), out elevated))
                    return "Process permissions unavailable";
                if (elevated && !WindowsPrivilege.IsAdministrator) return "Running as administrator";
            }
            return null;
        }

        private static string ImagePath(Microsoft.Win32.SafeHandles.SafeProcessHandle handle)
        {
            if (handle.IsInvalid) return null;
            var buffer = new StringBuilder(1024);
            int length = buffer.Capacity;
            if (QueryFullProcessImageName(handle, 0, buffer, ref length)) return buffer.ToString();
            if (Marshal.GetLastWin32Error() != InsufficientBuffer) return null;
            buffer = new StringBuilder(32768);
            length = buffer.Capacity;
            return QueryFullProcessImageName(handle, 0, buffer, ref length) ? buffer.ToString() : null;
        }

        private static DateTime CreationTime(Microsoft.Win32.SafeHandles.SafeProcessHandle handle)
        {
            long started, ended, kernel, user;
            return !handle.IsInvalid && GetProcessTimes(handle, out started, out ended, out kernel, out user) && started > 0
                ? DateTime.FromFileTimeUtc(started) : DateTime.MinValue;
        }

        private static string ClassName(IntPtr window)
        {
            var buffer = new StringBuilder(256);
            return GetClassName(window, buffer, buffer.Capacity) > 0 ? buffer.ToString() : "";
        }

        private static string WindowCaption(IntPtr window)
        {
            var buffer = new StringBuilder(768);
            return GetWindowText(window, buffer, buffer.Capacity) > 0 ? buffer.ToString().Trim() : "";
        }

        private static bool IsUserWindow(IntPtr window, string windowClass)
        {
            if (shellWindowClasses.Contains(windowClass)) return false;
            int extended = GetWindowLong(window, ExtendedStyle);
            int style = GetWindowLong(window, WindowStyle);
            if ((style & ChildWindow) != 0) return false;

            bool explicitApp = (extended & AppWindowStyle) != 0;
            bool named = GetWindowTextLength(window) > 0;
            bool hasApplicationFrame = (style & SystemMenu) != 0
                && (style & (ResizeFrame | MinimizeButton | MaximizeButton)) != 0;
            if (!explicitApp && ((extended & (ToolWindow | NoActivate)) != 0
                || (!named && !hasApplicationFrame))) return false;

            if (!IsWindowVisible(window) && !IsIconic(window) && !IsOnAnotherVirtualDesktop(window))
                return false;
            if (explicitApp) return true;

            IntPtr owner = GetWindow(window, GetOwnerWindow);
            if (owner == IntPtr.Zero || !IsWindowVisible(owner)) return true;

            // A framed primary window may be owned by a window hosted in another process.
            int ownerId, windowId;
            return hasApplicationFrame && GetWindowThreadProcessId(owner, out ownerId) != 0
                && GetWindowThreadProcessId(window, out windowId) != 0 && ownerId != windowId;
        }

        private static bool IsOnAnotherVirtualDesktop(IntPtr window)
        {
            int cloak;
            // The shell can hide a window on another desktop. Ordinary app-hidden helper windows stay excluded.
            if (DwmGetWindowAttribute(window, DwmCloaked, out cloak, sizeof(int)) != 0
                || (cloak & ShellCloak) == 0 || (cloak & AppCloak) != 0)
                return false;

            object manager = null;
            try
            {
                var type = Type.GetTypeFromCLSID(new Guid("AA509086-5CA9-4C25-8F95-589D3C07B48A"), false);
                if (type == null) return false;
                manager = Activator.CreateInstance(type);
                bool onCurrent;
                return ((IVirtualDesktopManager)manager).IsWindowOnCurrentVirtualDesktop(window, out onCurrent) == 0
                    && !onCurrent;
            }
            catch (COMException) { return false; }
            catch (InvalidCastException) { return false; }
            finally { if (manager != null) Marshal.ReleaseComObject(manager); }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MemoryStatus
        {
            internal uint Length, Load;
            internal ulong TotalPhysical, AvailablePhysical, TotalPageFile, AvailablePageFile;
            internal ulong TotalVirtual, AvailableVirtual, AvailableExtendedVirtual;
        }

        private delegate bool WindowCallback(IntPtr window, IntPtr parameter);
        [ComImport, Guid("A5CD92FF-29BE-454C-8D04-D82879FB3F1B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IVirtualDesktopManager
        {
            [PreserveSig] int IsWindowOnCurrentVirtualDesktop(IntPtr window, [MarshalAs(UnmanagedType.Bool)] out bool onCurrent);
        }
        [DllImport("kernel32.dll")] private static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);
        [DllImport("kernel32.dll")] private static extern bool ProcessIdToSessionId(int id, out uint session);
        [DllImport("kernel32.dll")] private static extern Microsoft.Win32.SafeHandles.SafeProcessHandle OpenProcess(
            uint access, bool inherit, int id);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool QueryFullProcessImageName(Microsoft.Win32.SafeHandles.SafeProcessHandle process,
            uint flags, StringBuilder filename, ref int size);
        [DllImport("kernel32.dll")] private static extern bool GetProcessTimes(
            Microsoft.Win32.SafeHandles.SafeProcessHandle process, out long creation, out long exit, out long kernel, out long user);
        [DllImport("kernel32.dll")] private static extern bool IsProcessCritical(
            Microsoft.Win32.SafeHandles.SafeProcessHandle process, out bool critical);
        [DllImport("advapi32.dll")] private static extern bool OpenProcessToken(
            Microsoft.Win32.SafeHandles.SafeProcessHandle process, uint access,
            out Microsoft.Win32.SafeHandles.SafeAccessTokenHandle token);
        [DllImport("user32.dll")] private static extern bool EnumWindows(WindowCallback callback, IntPtr parameter);
        [DllImport("user32.dll")] private static extern bool EnumChildWindows(IntPtr parent, WindowCallback callback, IntPtr parameter);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr window);
        [DllImport("user32.dll")] private static extern bool IsWindowEnabled(IntPtr window);
        [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr window, int attribute,
            out int value, int size);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(
            IntPtr window, StringBuilder text, int length);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(
            IntPtr window, StringBuilder text, int length);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowTextLength(IntPtr window);
        [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr window, uint command);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowLong(IntPtr window, int index);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out int id);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool PostMessage(IntPtr window,
            uint message, IntPtr wParam, IntPtr lParam);
    }

    internal sealed class ReclaimForm : Form
    {
        private const double GiB = 1073741824.0;
        private readonly CloseProfile profile;
        private readonly KnowledgeStore knowledge;
        private readonly DataGridView apps = new DataGridView();
        private readonly KeepColumnSort keepSort;
        private readonly Label memory = new Label();
        private readonly TextBox desktopDetails = new TextBox { ReadOnly = true, Multiline = true,
            ScrollBars = ScrollBars.Vertical, AccessibleName = "Selected desktop app details",
            BackColor = SystemColors.Window };
        private readonly TextBox result = new TextBox();
        private readonly Button close = new Button { Text = "Review and close", AutoSize = true };
        private readonly Button reopen = new Button { Text = "Review and reopen", AutoSize = true };
        private readonly Button refresh = new Button { Text = "Refresh", AutoSize = true };
        private readonly Button stopWaiting = new Button { Text = "Stop waiting", AutoSize = true, Visible = false };
        private readonly Button export = new Button { Text = "Export all tabs", AutoSize = true };
        private readonly Button knowledgeMenu = new Button { Text = "Knowledge…", AutoSize = true };
        private readonly Button themeButton = new Button { AutoSize = true };
        private readonly Button paletteButton = new Button { Text = "Palette…", AutoSize = true };
        private readonly LinkLabel unknownCount = new LinkLabel { Text = "Checking unknown items…", AutoSize = true,
            LinkArea = new LinkArea(0, 0), TabStop = false, AccessibleRole = AccessibleRole.StaticText,
            Margin = new Padding(3, 8, 12, 0) };
        private readonly ToolStripStatusLabel exportStatus = new ToolStripStatusLabel { Spring = true,
            AccessibleName = "Application status", TextAlign = ContentAlignment.MiddleLeft };
        private readonly ToolStripMenuItem reloadKnowledge = new ToolStripMenuItem("Reload knowledge");
        private readonly ToolStripMenuItem scanResearch = new ToolStripMenuItem("Refresh unknown count");
        private readonly ToolStripMenuItem copyResearch = new ToolStripMenuItem("Copy research prompt") { Enabled = false };
        internal InventoryVisuals Visuals { get; private set; }
        private ResearchItems researchItems;
        private bool researchBusy;
        private bool knowledgeUsable;
        private bool desktopReading;
        private bool desktopAvailable;
        private CancellationTokenSource desktopClose;
        private bool filling;

        internal ReclaimForm(CloseProfile profile, bool? dark = null)
        {
            this.profile = profile;
            knowledge = new KnowledgeStore(Path.Combine(profile.DataDirectory, "knowledge.json"));
            Text = WindowsPrivilege.IsAdministrator ? "RAM Reclaim (Administrator)" : "RAM Reclaim";
            using (var icon = typeof(ReclaimForm).Assembly.GetManifestResourceStream("RamReclaim.WindowIcon.ico"))
                if (icon != null) Icon = new Icon(icon);
            Font = SystemFonts.MessageBoxFont;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(900, 560);
            MinimumSize = new Size(600, 440);
            AutoScaleMode = AutoScaleMode.Dpi;
            var tips = new HelpTips(this);
            Visuals = InventoryVisuals.LoadPreference(profile.DataDirectory, dark);
            themeButton.Text = Visuals.DarkMode ? "Light mode" : "Dark mode";
            themeButton.Enabled = !SystemInformation.HighContrast;
            paletteButton.Enabled = themeButton.Enabled;

            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(10),
                ColumnCount = 1, RowCount = 4 };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            var tabs = new InventoryTabs { Dock = DockStyle.Fill, ShowToolTips = true };
            var workloadsPage = new TabPage("Workloads");
            var desktopPage = new TabPage("Desktop apps");
            var backgroundPage = new TabPage("Background processes");
            var servicesPage = new TabPage("Services");
            var workloads = new WorkloadPanel(profile, Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Workloads.ps1"));
            var background = new BackgroundPanel(profile, knowledge) { Dock = DockStyle.Fill };
            var services = new ServicesPanel(profile, knowledge) { Dock = DockStyle.Fill };
            workloadsPage.Controls.Add(workloads);
            desktopPage.Controls.Add(layout);
            backgroundPage.Controls.Add(background);
            servicesPage.Controls.Add(services);
            tabs.TabPages.AddRange(new[] { workloadsPage, desktopPage, backgroundPage, servicesPage });
            workloadsPage.ToolTipText = "Review WSL, Hyper-V, Docker and Strata workloads.";
            desktopPage.ToolTipText = "Review windowed apps to close or reopen.";
            backgroundPage.ToolTipText = "Inspect background processes and review candidates to end.";
            servicesPage.ToolTipText = "Read Windows service advice and review services to stop or start.";
            tips.Set(tabs, "Choose an inventory tab. The tabs have their own controls and advice.");
            tabs.SelectedIndexChanged += delegate
            {
                if (tabs.SelectedTab == workloadsPage) workloads.LoadOnFirstVisit();
                if (tabs.SelectedTab == desktopPage) RefreshDesktopInventory();
                if (tabs.SelectedTab == backgroundPage) background.RefreshInventory();
                if (tabs.SelectedTab == servicesPage) services.RefreshInventory();
            };
            Controls.Add(tabs);
            var utilities = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(9, 4, 9, 4), TabIndex = 1 };
            tabs.TabIndex = 0;
            utilities.Controls.Add(knowledgeMenu);
            utilities.Controls.Add(unknownCount);
            utilities.Controls.Add(export);
            utilities.Controls.Add(themeButton);
            utilities.Controls.Add(paletteButton);
            var refreshInterface = new Button { Text = "Refresh Windows interface…", AutoSize = true };
            var interfaceRecovery = new WindowsInterfaceRecovery(profile.DataDirectory);
            utilities.Controls.Add(refreshInterface);
            tips.Set(refreshInterface, "Review a System Health Monitor-style recovery profile for Start, search, Explorer and other shell helpers.");
            refreshInterface.Click += async delegate
            {
                string selectedProfile;
                var targets = interfaceRecovery.Review(this, out selectedProfile);
                if (targets == null) return;
                refreshInterface.Enabled = false;
                tabs.Enabled = false;
                exportStatus.Text = "Running " + selectedProfile + "…";
                try
                {
                    string report = await Task.Run(() => WindowsInterfaceRecovery.Run(targets));
                    if (IsDisposed || Disposing) return;
                    exportStatus.Text = selectedProfile + " finished. Check the results for details.";
                    BackgroundPanel.ShowDetails(this, "Windows interface results", selectedProfile, report, null);
                    if (tabs.SelectedTab == desktopPage) RefreshDesktopInventory();
                    if (tabs.SelectedTab == backgroundPage) background.RefreshInventory();
                }
                catch (Exception error)
                {
                    if (!IsDisposed && !Disposing) exportStatus.Text = "Windows interface refresh could not finish: " + error.Message;
                }
                finally
                {
                    if (!IsDisposed && !Disposing) { tabs.Enabled = true; refreshInterface.Enabled = true; }
                }
            };
            Controls.Add(utilities);
            var footer = new StatusStrip { SizingGrip = false, TabStop = false, ShowItemToolTips = true,
                Padding = new Padding(8, 0, 10, 0), TabIndex = 2 };
            footer.Items.Add(exportStatus);
            footer.Items.Add(new ToolStripStatusLabel { TextAlign = ContentAlignment.MiddleRight,
                AccessibleName = "Application version", ToolTipText = "The version of RAM Reclaim currently running.",
                Text = "Version " + typeof(ReclaimForm).Assembly.GetName().Version.ToString(3) });
            Controls.Add(footer);
            exportStatus.TextChanged += delegate { exportStatus.ToolTipText = exportStatus.Text; };
            export.Click += async delegate { await ExportAllTabs(workloads); };
            var menu = new ContextMenuStrip { ShowItemToolTips = true };
            var openKnowledge = new ToolStripMenuItem("Open knowledge file");
            openKnowledge.ToolTipText = "Edit your local process and service knowledge JSON.";
            reloadKnowledge.ToolTipText = "Apply saved changes and count any remaining unknown names.";
            scanResearch.ToolTipText = "Check the current process and service names again.";
            copyResearch.ToolTipText = "Copy a prompt for researching the unknown names.";
            menu.Items.AddRange(new ToolStripItem[] { openKnowledge, reloadKnowledge, scanResearch, copyResearch });
            Visuals.ApplyMenu(menu);
            var paletteMenu = new ContextMenuStrip { AccessibleName = "Colour palettes", ShowCheckMargin = true };
            foreach (var family in InventoryPaletteFamily.Options)
            {
                var option = new ToolStripMenuItem(family.LightName + " / " + family.DarkName)
                    { Tag = family, Checked = family == Visuals.Family };
                option.Click += delegate
                {
                    if (family == Visuals.Family) return;
                    Visuals.SetFamily(family);
                    ApplyAppearanceAndSave(menu, paletteMenu);
                };
                paletteMenu.Items.Add(option);
            }
            Visuals.ApplyMenu(paletteMenu);
            paletteButton.ContextMenuStrip = paletteMenu;
            paletteButton.Click += delegate { paletteMenu.Show(paletteButton, new Point(0, paletteButton.Height)); };
            paletteButton.Disposed += delegate { paletteMenu.Dispose(); };
            themeButton.Click += delegate
            {
                Visuals.SetMode(!Visuals.DarkMode);
                ApplyAppearanceAndSave(menu, paletteMenu);
            };
            knowledgeMenu.Click += delegate { menu.Show(knowledgeMenu, new Point(0, knowledgeMenu.Height)); };
            knowledgeMenu.Disposed += delegate { menu.Dispose(); };
            openKnowledge.Click += delegate
            {
                try
                {
                    knowledge.EnsureFile();
                    StandardWorkloadProcess.OpenTextFile(knowledge.FilePath);
                    exportStatus.Text = "Save the JSON, then choose Reload knowledge.";
                }
                catch (Exception error) { exportStatus.Text = "Could not open the knowledge file. " + error.Message; }
            };
            reloadKnowledge.Click += async delegate
            {
                if (!ReadKnowledge(true))
                {
                    UpdateResearchAvailability();
                    return;
                }
                researchItems = null;
                if (tabs.SelectedTab == backgroundPage) background.RefreshInventory();
                if (tabs.SelectedTab == servicesPage) services.RefreshInventory();
                if (tabs.SelectedTab == desktopPage) ShowDesktopDetails();
                await ScanResearchInventory(false);
            };
            scanResearch.Click += async delegate { await ScanResearchInventory(false); };
            copyResearch.Click += async delegate { await ScanResearchInventory(true); };
            unknownCount.LinkClicked += async delegate
            {
                if (!researchBusy && researchItems != null && ShowUnknownItems(researchItems))
                    await ScanResearchInventory(true);
            };
            background.InventoryRefreshed += delegate
            {
                if (!researchBusy && researchItems != null && knowledgeUsable)
                    SetResearchItems(AdviceResearchPrompt.FromNames(background.UnidentifiedNames, researchItems.ServiceNames));
            };
            services.InventoryRefreshed += delegate
            {
                if (!researchBusy && researchItems != null && knowledgeUsable)
                    SetResearchItems(AdviceResearchPrompt.FromNames(researchItems.ProcessNames, services.UnidentifiedNames));
            };
            Activated += delegate
            {
                if (tabs.SelectedTab == desktopPage && refresh.Enabled) RefreshDesktopInventory();
            };

            memory.AutoSize = true;
            memory.TextAlign = ContentAlignment.MiddleLeft;
            layout.Controls.Add(InventoryVisuals.RefreshToolbar(memory, refresh), 0, 0);
            var instruction = new Label { AutoSize = true, Margin = new Padding(0, 2, 0, 8),
                Text = "Clear Keep to mark apps. Review the list before closing anything." };
            layout.Controls.Add(instruction, 0, 1);

            apps.Dock = DockStyle.Fill;
            apps.AccessibleName = "Running and previously selected desktop apps";
            apps.BackgroundColor = SystemColors.Window;
            apps.AllowUserToAddRows = false;
            apps.AllowUserToDeleteRows = false;
            apps.AllowUserToResizeRows = false;
            apps.RowHeadersVisible = false;
            apps.MultiSelect = false;
            apps.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCellsExceptHeaders;
            apps.Columns.Add(new DataGridViewCheckBoxColumn { HeaderText = "Keep" });
            apps.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "App", ReadOnly = true });
            apps.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "RAM estimate", ReadOnly = true });
            apps.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Action", ReadOnly = true });
            apps.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Windows", ReadOnly = true });
            InventoryVisuals.AlignValues(apps.Columns[2]);
            InventoryVisuals.AlignValues(apps.Columns[4]);
            foreach (DataGridViewColumn column in apps.Columns)
                column.SortMode = DataGridViewColumnSortMode.NotSortable;
            keepSort = new KeepColumnSort(apps);

            apps.CurrentCellDirtyStateChanged += delegate
            {
                if (apps.IsCurrentCellDirty) apps.CommitEdit(DataGridViewDataErrorContexts.Commit);
            };
            apps.CellValueChanged += SaveChoice;
            apps.CurrentCellChanged += delegate { if (!filling) ShowDesktopDetails(); };
            var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
            buttons.Controls.Add(close);
            buttons.Controls.Add(reopen);
            buttons.Controls.Add(stopWaiting);
            buttons.Controls.Add(InventoryColumns.AddResetButton(apps, 58, 320, 120, 120, 85));
            result.AccessibleName = "Reclaim result";
            result.Multiline = true;
            result.ReadOnly = true;
            result.ScrollBars = ScrollBars.Vertical;
            var desktopInfo = InventoryVisuals.DetailPair("Selected app", desktopDetails, "Results", result, hideEmptyStatus: true);
            layout.Controls.Add(new ResizablePane("Resize desktop app list and results", apps, desktopInfo, 102), 0, 2);
            desktopDetails.Text = "Select an app to see what closing or reopening it would affect.";
            layout.Controls.Add(buttons, 0, 3);
            tips.Set(export, "Save every tab as CSV files in a single ZIP, including rows hidden by filters.");
            tips.Set(themeButton, themeButton.Enabled
                ? "Switch RAM Reclaim's appearance. Your choice is saved for the next launch."
                : "Windows high contrast controls the app's appearance.");
            tips.Set(paletteButton, paletteButton.Enabled
                ? "Choose a pair of light and dark colours. The current pair has a check mark."
                : "Windows high contrast controls the app's appearance.");
            tips.Set(knowledgeMenu, "Open or reload the knowledge file, refresh the unknown count or copy the research prompt.");
            tips.Set(unknownCount, "Show the process and service names included in this count.");
            tips.Set(memory, "Shows Windows available and total physical RAM, and WSL resident RAM when available.");
            tips.Set(instruction, "Changing Keep saves a choice. Use Review and close to apply it.");
            tips.Set(desktopDetails, "Explains the selected app's purpose when known and what closing or reopening it can affect.");
            tips.Set(result, "Shows close or reopen progress, outcomes and any measured change in available Windows RAM.");
            tips.Set(close, "Review apps marked to close and their related background processes before confirming.");
            tips.Set(reopen, "Review and relaunch the selected closed app.");
            tips.Set(refresh, "Read the current list of open and previously selected desktop apps again.");
            tips.Set(stopWaiting, "Stop waiting for the current close request. Apps that have already closed stay closed.");
            tips.Columns(apps, "Clear Keep to mark this app for the close review. Click the heading or press Ctrl+K to sort.",
                "The name of the desktop app. Move the pointer over a row for its executable path.",
                "Estimated resident RAM for processes sharing this app's executable. RAM may stay in use if a process keeps running.",
                "What the app will do during a close review or why it can only be viewed.",
                "The number of desktop windows grouped under this app.");

            close.Click += ReviewAndClose;
            reopen.Click += ReopenSelected;
            refresh.Click += delegate { RefreshDesktopInventory(); };
            stopWaiting.Click += delegate { if (desktopClose != null) desktopClose.Cancel(); };
            Shown += async delegate
            {
                if (tabs.SelectedTab == workloadsPage) workloads.LoadOnFirstVisit();
                await ScanResearchInventory(false);
            };
            FormClosed += delegate { if (desktopClose != null) desktopClose.Cancel(); };
            ReadKnowledge(false);
            Visuals.Apply(this);
        }

        private void ApplyAppearanceAndSave(ContextMenuStrip knowledgeMenu, ContextMenuStrip paletteMenu)
        {
            const string saveFailure = "Appearance changed for this session. The choice could not be saved.";
            themeButton.Text = Visuals.DarkMode ? "Light mode" : "Dark mode";
            foreach (ToolStripMenuItem item in paletteMenu.Items)
                item.Checked = ReferenceEquals(item.Tag, Visuals.Family);
            Visuals.Apply(this);
            Visuals.ApplyMenu(knowledgeMenu);
            Visuals.ApplyMenu(paletteMenu);
            try
            {
                Visuals.SavePreference(profile.DataDirectory);
                if (exportStatus.Text == saveFailure) exportStatus.Text = "";
            }
            catch (IOException) { exportStatus.Text = saveFailure; }
            catch (UnauthorizedAccessException) { exportStatus.Text = saveFailure; }
        }

        private bool ShowUnknownItems(ResearchItems items)
        {
            bool hasItems = items.Count > 0;
            using (var dialog = new Form
            {
                Text = "Unknown items", Icon = Icon, StartPosition = FormStartPosition.CenterParent, ShowInTaskbar = false,
                MinimizeBox = false, MaximizeBox = false, Font = Font, AutoScaleMode = AutoScaleMode.Dpi,
                ClientSize = new Size(520, hasItems ? 320 : 114), MinimumSize = new Size(385, hasItems ? 220 : 150)
            })
            {
                var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(12), ColumnCount = 1, RowCount = 3 };
                layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
                layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                var summary = new Label { AutoSize = true, Margin = new Padding(0, 0, 0, 10),
                    Text = hasItems ? string.Format("Processes ({0}) · Services ({1})", items.ProcessCount, items.ServiceCount)
                                    : "No unknown process or service names were found." };
                layout.Controls.Add(summary, 0, 0);
                var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft,
                    AutoSize = true, Margin = new Padding(0, 5, 0, 0) };
                var dismiss = new Button { Text = "Close", DialogResult = DialogResult.Cancel, AutoSize = true };
                actions.Controls.Add(dismiss);
                if (hasItems)
                    actions.Controls.Add(new Button { Text = "Copy research prompt", DialogResult = DialogResult.OK,
                        AutoSize = true, Enabled = copyResearch.Enabled });
                layout.Controls.Add(actions, 0, 2);
                dialog.CancelButton = dismiss;
                dialog.Controls.Add(layout);
                if (hasItems)
                {
                    var names = new DataGridView { AccessibleName = "Unknown process and service names", Dock = DockStyle.Fill,
                        AllowUserToAddRows = false, AllowUserToDeleteRows = false, AllowUserToResizeRows = false,
                        ReadOnly = true, RowHeadersVisible = false, MultiSelect = false };
                    names.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Type",
                        SortMode = DataGridViewColumnSortMode.NotSortable });
                    names.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Name",
                        SortMode = DataGridViewColumnSortMode.NotSortable });
                    actions.Controls.Add(InventoryColumns.AddResetButton(names, 90, 365));
                    foreach (string name in items.ProcessNames) names.Rows.Add("Process", name);
                    foreach (string name in items.ServiceNames) names.Rows.Add("Service", name);
                    layout.Controls.Add(names, 0, 1);
                }
                Visuals.Apply(dialog);
                dialog.ActiveControl = dismiss;
                return dialog.ShowDialog(this) == DialogResult.OK;
            }
        }

        private bool ReadKnowledge(bool announce)
        {
            try
            {
                knowledge.EnsureFile();
                knowledge.Reload();
                knowledgeUsable = true;
                if (announce) exportStatus.Text = string.Format("Knowledge file loaded ({0} entries).", knowledge.Current.Count);
                return true;
            }
            catch (Exception error)
            {
                knowledgeUsable = false;
                exportStatus.Text = "Could not load the knowledge file. The last usable advice remains available. " + error.Message;
                return false;
            }
        }

        private async Task ScanResearchInventory(bool copy)
        {
            if (researchBusy) return;
            if (copy && !ReadKnowledge(false))
            {
                UpdateResearchAvailability();
                return;
            }
            researchBusy = true;
            UpdateResearchAvailability();
            try
            {
                var snapshot = knowledge.Current;
                var processes = Task.Run(() => BackgroundProcess.Capture(snapshot));
                var services = Task.Run(() => LocalService.Capture(snapshot));
                await Task.WhenAll(processes, services);
                if (IsDisposed || Disposing) return;
                researchItems = AdviceResearchPrompt.Collect(await processes, await services);
                if (copy)
                {
                    string prompt = researchItems.BuildPrompt(knowledge.FilePath);
                    if (prompt == null) exportStatus.Text = "No unknown names remain to research.";
                    else
                    {
                        try
                        {
                            Clipboard.SetText(prompt);
                            exportStatus.Text = "Prompt copied. Paste into your agent, then reload the saved knowledge file.";
                        }
                        catch (ExternalException)
                        {
                            exportStatus.Text = "Windows could not use the clipboard. Select Copy research prompt to retry.";
                        }
                    }
                }
            }
            catch (Exception error)
            {
                researchItems = null;
                if (!IsDisposed && !Disposing)
                    exportStatus.Text = "Unknown count unavailable. Choose Knowledge → Refresh unknown count to retry. " + error.Message;
            }
            finally
            {
                researchBusy = false;
                if (!IsDisposed && !Disposing) UpdateResearchAvailability();
            }
        }

        private void SetResearchItems(ResearchItems items)
        {
            researchItems = items;
            UpdateResearchAvailability();
        }

        private void UpdateResearchAvailability()
        {
            unknownCount.Text = researchBusy ? "Checking unknown items…" : researchItems == null
                ? "Unknown count unavailable" : string.Format("{0} unknown {1}", researchItems.Count, researchItems.Count == 1 ? "item" : "items");
            bool canShowNames = !researchBusy && researchItems != null;
            unknownCount.LinkArea = new LinkArea(0, canShowNames ? unknownCount.Text.Length : 0);
            unknownCount.TabStop = canShowNames;
            unknownCount.AccessibleRole = canShowNames ? AccessibleRole.Link : AccessibleRole.StaticText;
            unknownCount.AccessibleDescription = canShowNames ? "Show the process and service names included in this count." : null;
            copyResearch.Enabled = !researchBusy && knowledgeUsable && researchItems != null && researchItems.Count > 0;
            reloadKnowledge.Enabled = !researchBusy;
            scanResearch.Enabled = !researchBusy;
        }

        private async void RefreshDesktopInventory()
        {
            if (desktopReading || !refresh.Enabled) return;
            desktopReading = true;
            refresh.Enabled = false;
            memory.Text = "Reading desktop apps…";
            UpdateButton();
            try
            {
                var snapshot = await Task.Run(() => Desktop.Capture());
                if (IsDisposed || Disposing) return;
                desktopAvailable = true;
                Display(snapshot);
            }
            catch (Exception error)
            {
                desktopAvailable = false;
                if (!IsDisposed && !Disposing)
                    memory.Text = "Could not read desktop apps. Select Refresh to retry. " + error.Message;
            }
            finally
            {
                desktopReading = false;
                if (!IsDisposed && !Disposing)
                {
                    refresh.Enabled = true;
                    ShowDesktopDetails();
                    UpdateButton();
                }
            }
        }

        private void Display(DesktopSnapshot snapshot)
        {
            Desktop.IncludeSavedApps(snapshot, profile.SavedDesktopExecutables());
            memory.Text = InventoryVisuals.WindowsRamSummary(snapshot.AvailableBytes, snapshot.TotalBytes);
            if (snapshot.WslResidentBytes > 0)
                memory.Text += string.Format("     WSL · {0:F1} GiB resident", snapshot.WslResidentBytes / GiB);

            var previous = apps.CurrentRow == null ? null : apps.CurrentRow.Tag as DesktopApp;
            filling = true;
            try
            {
                apps.Rows.Clear();
                foreach (var app in snapshot.Apps)
                {
                    bool keep = app.Protected || !profile.Closes(app.Path);
                    string ram = app.ResidentBytes > 0 ? string.Format("{0:N0} MiB", app.ResidentBytes / 1048576.0) : "—";
                    var row = apps.Rows[apps.Rows.Add(null, app.Name, ram,
                        app.Closed ? "Closed" : app.Protected ? "View only" : keep ? "Keep running" : "Close", app.Windows.Count)];
                    row.Tag = app;
                    if (app.Protected || app.Closed)
                    {
                        row.Cells[0] = new DataGridViewTextBoxCell { Value = "—", ToolTipText = app.ProtectionReason,
                            Style = new DataGridViewCellStyle { Alignment = DataGridViewContentAlignment.MiddleCenter } };
                        row.Cells[0].ReadOnly = true;
                    }
                    else row.Cells[0].Value = keep;
                    row.Cells[1].ToolTipText = app.Path;
                    row.Cells[3].ToolTipText = app.ProtectionReason;
                }
                keepSort.Apply();
                if (previous != null)
                {
                    var same = apps.Rows.Cast<DataGridViewRow>().FirstOrDefault(row =>
                    {
                        var item = (DesktopApp)row.Tag;
                        return string.Equals(item.Path, previous.Path, StringComparison.OrdinalIgnoreCase) && item.Name == previous.Name;
                    });
                    if (same != null) apps.CurrentCell = same.Cells[1];
                }
            }
            finally { filling = false; }
            ShowDesktopDetails();
            UpdateButton();
        }

        private async Task ExportAllTabs(WorkloadPanel workloads)
        {
            if (!export.Enabled) return;
            string destination;
            using (var dialog = new SaveFileDialog
            {
                Title = "Export all tabs",
                Filter = "ZIP archive (*.zip)|*.zip",
                DefaultExt = "zip",
                AddExtension = true,
                OverwritePrompt = false,
                CheckPathExists = true,
                FileName = "RAM-Reclaim-" + DateTimeOffset.Now.ToString("yyyyMMdd-HHmmss") + ".zip"
            })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                destination = dialog.FileName;
            }
            if (!destination.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                exportStatus.Text = "Choose a filename ending in .zip.";
                return;
            }

            export.Enabled = false;
            try
            {
                var reviewedFile = new FileInfo(destination);
                bool replace = reviewedFile.Exists;
                if (replace && MessageBox.Show(this, "Replace this export archive?" + Environment.NewLine + Environment.NewLine + destination,
                    "Replace archive", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.OK)
                    return;

                exportStatus.Text = "Reading all four tabs…";
                var bundle = await TabInventoryExport.CaptureAsync(profile.SnapshotChoices(),
                    profile.SavedDesktopExecutables().ToArray(), workloads.ReadInventory, knowledge.Current);
                if (IsDisposed || Disposing) return;
                await Task.Run(() =>
                {
                    if (replace) TabExport.Write(destination, bundle.Tables, reviewedFile);
                    else TabExport.Write(destination, bundle.Tables);
                });
                if (!IsDisposed && !Disposing)
                    exportStatus.Text = bundle.HasNotes ? "Export saved with inventory notes in Summary.csv." :
                        "Export saved: " + Path.GetFileName(destination);
            }
            catch (Exception error)
            {
                if (!IsDisposed && !Disposing) exportStatus.Text = "Could not save the export. " + error.Message;
            }
            finally
            {
                if (!IsDisposed && !Disposing) export.Enabled = true;
            }
        }

        private void ShowDesktopDetails()
        {
            var item = SelectedDesktopApp();
            if (item == null) desktopDetails.Text = "Select an app to see what closing or reopening it would affect.";
            else
            {
                string name = Path.GetFileNameWithoutExtension(item.Path);
                var advice = ProcessAdvice.For(name, item.Path);
                var personal = advice == null ? knowledge.Current.FindProcess(name) : null;
                string action = item.Closed ? "This app is closed. Review reopening it to launch it again." :
                    item.Protected ? item.ProtectionReason :
                    "Closing sends the app a normal close request. Save any work before closing it.";
                string guidance = advice != null ? advice.Guidance : personal != null ? personal.Guidance : null;
                desktopDetails.Text = guidance == null ? action : guidance + Environment.NewLine + Environment.NewLine + action;
            }
            reopen.Enabled = desktopAvailable && refresh.Enabled && item != null && item.Closed;
        }

        private DesktopApp SelectedDesktopApp()
        {
            return apps.CurrentRow == null ? null : apps.CurrentRow.Tag as DesktopApp;
        }

        private void UpdateButton()
        {
            int marked = apps.Rows.Cast<DataGridViewRow>().Count(row => Equals(row.Cells[0].Value, false));
            close.Text = "Review and close (" + marked + ")";
            close.Enabled = desktopAvailable && refresh.Enabled && marked > 0;
            var selection = SelectedDesktopApp();
            reopen.Enabled = refresh.Enabled && selection != null && selection.Closed;
        }

        private void SaveChoice(object sender, DataGridViewCellEventArgs change)
        {
            if (filling || change.RowIndex < 0 || change.ColumnIndex != 0) return;
            var row = apps.Rows[change.RowIndex];
            var app = (DesktopApp)row.Tag;
            if (app.Protected || app.Closed) return;
            bool keep = (bool)row.Cells[0].Value;
            try
            {
                profile.SetClose(app.Path, !keep);
                row.Cells[3].Value = keep ? "Keep running" : "Close";
            }
            catch (Exception error)
            {
                filling = true;
                row.Cells[0].Value = !profile.Closes(app.Path);
                filling = false;
                result.Text = "Could not save your choice. " + error.Message;
            }
            UpdateButton();
        }

        private async void ReopenSelected(object sender, EventArgs args)
        {
            var app = SelectedDesktopApp();
            if (!refresh.Enabled || app == null || !app.Closed) return;
            if (!BackgroundPanel.ShowDetails(this, "Review app to reopen",
                "Open this app using its normal Windows launcher?",
                app.Name + Environment.NewLine + app.Path, "Reopen app")) return;

            refresh.Enabled = false;
            apps.Enabled = false;
            UpdateButton();
            string outcome;
            DesktopSnapshot current = null;
            try
            {
                current = Desktop.Capture();
                if (current.RunningPaths.Contains(app.Path)) outcome = app.Name + " is already running.";
                else if (!profile.HasSavedDesktopExecutable(app.Path) || !Desktop.CanReopenExecutable(app.Path))
                    outcome = "The saved app executable is unavailable. Refresh and check the app installation.";
                else
                {
                    result.Text = "Opening " + app.Name + "…";
                    await Task.Run(() => StandardWorkloadProcess.OpenDesktopApp(app.Path));
                    await Task.Delay(1600);
                    current = Desktop.Capture();
                    outcome = current.RunningPaths.Contains(app.Path)
                        ? app.Name + " is running."
                        : "Windows received the launch request. The app process was not visible yet.";
                }
            }
            catch (Exception error) { outcome = "Could not reopen " + app.Name + ". " + error.Message; }
            if (IsDisposed || Disposing) return;
            refresh.Enabled = true;
            apps.Enabled = true;
            if (current != null) Display(current);
            else UpdateButton();
            result.Text = outcome;
        }

        private async void ReviewAndClose(object sender, EventArgs e)
        {
            var shownPaths = new HashSet<string>(apps.Rows.Cast<DataGridViewRow>()
                .Where(row => Equals(row.Cells[0].Value, false))
                .Select(row => ((DesktopApp)row.Tag).Path), StringComparer.OrdinalIgnoreCase);
            var before = Desktop.Capture();
            var targets = before.Apps.Where(app => shownPaths.Contains(app.Path)
                && !app.Protected && profile.Closes(app.Path)).ToList();
            if (targets.Count == 0)
            {
                Display(before);
                result.Text = "None of the selected apps are open.";
                return;
            }

            var cleanup = BackgroundProcess.PlanDesktopCleanup(targets);
            var summary = new StringBuilder();
            foreach (var app in targets)
            {
                summary.AppendLine(app.Name + " · " + app.Windows.Count + (app.Windows.Count == 1 ? " window" : " windows"));
                foreach (var process in cleanup[app])
                    summary.AppendLine("  End if still running: " + process.Name + " (PID " + process.Id + ")");
                summary.AppendLine();
            }
            if (!BackgroundPanel.ShowDetails(this, "Review apps to close",
                "Send a normal close request. After the windows close, end the listed processes that are still running.",
                summary.ToString(), "Close apps and helpers"))
                return;

            refresh.Enabled = false;
            apps.Enabled = false;
            stopWaiting.Visible = true;
            UpdateButton();
            desktopClose = new CancellationTokenSource();
            var cancellation = desktopClose.Token;
            var pending = new HashSet<DesktopApp>();
            var output = new StringBuilder();
            var withoutWindowsSince = new Dictionary<DesktopApp, TimeSpan>();
            var clock = Stopwatch.StartNew();
            try
            {
                foreach (var app in targets)
                {
                    if (app.Windows.Count(window => Desktop.RequestClose(window, profile)) > 0) pending.Add(app);
                    else output.AppendLine(app.Name + ": close request could not be sent.");
                }

                while (pending.Count > 0 && clock.Elapsed < TimeSpan.FromMinutes(1))
                {
                    result.Text = output.ToString() + "Waiting for windows to close. Respond to any save prompts.";
                    await Task.Delay(1250, cancellation);
                    var current = Desktop.Capture();
                    foreach (var app in pending.ToArray())
                    {
                        bool windowsOpen = current.Apps.Any(candidate => candidate.Windows.Count > 0
                            && string.Equals(candidate.Path, app.Path, StringComparison.OrdinalIgnoreCase));
                        if (windowsOpen)
                        {
                            withoutWindowsSince.Remove(app);
                            continue;
                        }

                        TimeSpan closedAt;
                        if (!withoutWindowsSince.TryGetValue(app, out closedAt))
                        {
                            withoutWindowsSince.Add(app, clock.Elapsed);
                            continue;
                        }
                        if (clock.Elapsed - closedAt < TimeSpan.FromSeconds(2)) continue;

                        output.AppendLine(app.Name + ": windows closed.");
                        foreach (var process in cleanup[app])
                        {
                            cancellation.ThrowIfCancellationRequested();
                            string outcome = await Task.Run(() => process.EndAfterDesktopClose(), cancellation);
                            output.AppendLine("  " + process.Name + " (PID " + process.Id + "): " + outcome);
                        }
                        pending.Remove(app);
                    }
                }
                foreach (var app in pending)
                    output.AppendLine(app.Name + ": windows still open or closing. Background processes were kept.");
            }
            catch (OperationCanceledException) { output.AppendLine("Stopped waiting. No further cleanup requests were sent."); }
            catch (Exception error) { output.AppendLine("Unable to verify app cleanup. " + error.Message); }
            finally
            {
                desktopClose.Dispose();
                desktopClose = null;
            }

            if (!IsDisposed && !Disposing)
            {
                var after = Desktop.Capture();
                if (before.TotalBytes > 0 && after.TotalBytes > 0)
                    output.Insert(0, string.Format("Windows available RAM: {0:F1} → {1:F1} GiB.{2}",
                        before.AvailableBytes / GiB, after.AvailableBytes / GiB, Environment.NewLine));
                refresh.Enabled = true;
                apps.Enabled = true;
                stopWaiting.Visible = false;
                Display(after);
                result.Text = output.ToString();
            }
        }
    }
}
