using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32.SafeHandles;

namespace RamReclaim
{
    internal sealed class HyperVManagementPanel : UserControl
    {
        private readonly Label status = new Label { AutoSize = true, Text = "Hyper-V management status pending." };
        private readonly Button stop = new Button { AutoSize = true, Text = "Stop Hyper-V management" };
        private readonly Button start = new Button { AutoSize = true, Text = "Start Hyper-V management" };
        private HyperVManagementService.Snapshot snapshot;
        private bool busy;
        internal event EventHandler ManagementChanged;

        internal HyperVManagementPanel()
        {
            AutoSize = true;
            Dock = DockStyle.Fill;
            var tips = new HelpTips(this);
            var layout = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Fill,
                ColumnCount = 1, RowCount = 2 };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.SizeChanged += delegate { status.MaximumSize = new Size(Math.Max(240, layout.ClientSize.Width - 12), 0); };
            Controls.Add(layout);
            layout.Controls.Add(status, 0, 0);

            var buttons = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill,
                Margin = Padding.Empty, WrapContents = false };
            buttons.Controls.Add(stop);
            buttons.Controls.Add(start);
            layout.Controls.Add(buttons, 0, 1);
            tips.Set(status, "Shows the management service state and whether local guests block stopping it.");
            tips.Set(stop, "Review stopping the management service after all local guests have shut down. Hyper-V consoles and commands will be unavailable until it starts again.");
            tips.Set(start, "Start the management service to restore Hyper-V consoles and commands.");
            stop.Click += delegate { Change(false); };
            start.Click += delegate { Change(true); };
            UpdateButtons();
        }

        internal async void RefreshStatus()
        {
            if (busy || IsDisposed) return;
            busy = true;
            UpdateButtons();
            try
            {
                snapshot = await Task.Run(() => HyperVManagementService.Read());
                if (!IsDisposed) status.Text = snapshot.Description;
            }
            catch (Exception error) { ShowError(error); }
            finally { busy = false; UpdateButtons(); }
        }

        private async void Change(bool starting)
        {
            if (busy || IsDisposed) return;
            busy = true;
            UpdateButtons();
            try
            {
                status.Text = "Checking Hyper-V management…";
                var review = await Task.Run(() => HyperVManagementService.Read());
                if (IsDisposed) return;
                snapshot = review;
                status.Text = review.Description;
                if (starting ? !review.CanStart : !review.CanStop) return;
                if (!starting && MessageBox.Show(this,
                    review.GuestSummary + Environment.NewLine + Environment.NewLine
                    + "Stop the local Hyper-V Virtual Machine Management service? "
                    + "Hyper-V consoles and commands will be unavailable until you start it again. "
                    + "Windows and the underlying hypervisor will stay running.",
                    "Review Hyper-V management stop", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning,
                    MessageBoxDefaultButton.Button2) != DialogResult.OK) return;
                if (IsDisposed) return;
                status.Text = starting ? "Starting Hyper-V management…" : "Stopping Hyper-V management…";
                bool verified = false;
                string result = await Task.Run(() => HyperVManagementService.Change(review, starting, out verified));
                if (IsDisposed) return;
                snapshot = await Task.Run(() => HyperVManagementService.Read());
                if (IsDisposed) return;
                status.Text = result + " " + snapshot.Description;
                var changed = ManagementChanged;
                if (verified && changed != null) changed(this, EventArgs.Empty);
            }
            catch (Exception error) { ShowError(error); }
            finally { busy = false; UpdateButtons(); }
        }

        private void ShowError(Exception error)
        {
            snapshot = null;
            if (!IsDisposed) status.Text = error.Message;
        }

        private void UpdateButtons()
        {
            if (IsDisposed) return;
            stop.Enabled = !busy && snapshot != null && snapshot.CanStop;
            start.Enabled = !busy && snapshot != null && snapshot.CanStart;
        }
    }

    internal static class HyperVManagementService
    {
        private const string ServiceName = "vmms";
        private const uint OwnProcess = 0x10;
        private const uint Disabled = 4;
        private const uint Running = 4;
        private const uint Stopped = 1;
        private const uint StopControl = 1;
        private const uint AcceptStop = 1;
        private const uint ActiveDependants = 1;
        private const uint Connect = 1;
        private const uint QueryConfig = 1;
        private const uint QueryStatus = 4;
        private const uint EnumerateDependants = 8;
        private const uint StartAccess = 0x10;
        private const uint StopAccess = 0x20;
        private const uint QueryLimitedProcess = 0x1000;
        private const int InsufficientBuffer = 122;
        private const int MoreData = 234;
        private const int NoSuchService = 1060;
        private static readonly string ExpectedExecutable = Path.Combine(Environment.SystemDirectory, "vmms.exe");

        internal sealed class Snapshot
        {
            internal string Description;
            internal string Identity;
            internal string GuestSummary;
            internal uint ProcessId;
            internal long ProcessStart;
            internal bool CanStop;
            internal bool CanStart;
        }

        internal sealed class GuestCheck
        {
            internal int Total;
            internal int NotOff;
            internal string Summary
            {
                get
                {
                    return NotOff == 0
                        ? "Verified " + Total.ToString(CultureInfo.InvariantCulture) + " Hyper-V guests are off."
                        : NotOff.ToString(CultureInfo.InvariantCulture)
                            + " Hyper-V guests are active, saved, transitioning or unconfirmed. "
                            + "Shut them down and wait for all guest operations to finish.";
                }
            }
        }

        internal static Snapshot Read()
        {
            using (var scm = OpenSCManager(null, null, Connect))
            {
                if (scm.IsInvalid) throw NativeError("Windows Service Control Manager is unavailable.");
                using (var service = OpenService(scm, ServiceName, QueryConfig | QueryStatus | EnumerateDependants))
                {
                    if (service.IsInvalid)
                    {
                        if (Marshal.GetLastWin32Error() == NoSuchService)
                            return new Snapshot { Description = "Hyper-V management is not installed." };
                        throw NativeError("Could not inspect the Hyper-V management service.");
                    }

                    ServiceConfig config;
                    string[] prerequisites;
                    string identity = ReadIdentity(service, out config, out prerequisites);
                    ServiceStatusProcess state = ReadStatus(service);
                    var row = new Snapshot { Identity = identity, ProcessId = state.ProcessId,
                        Description = "Hyper-V management: " + StateName(state.Status.State) + "." };
                    if (identity == null)
                    {
                        row.Description += " Windows could not verify the installed VMMS configuration.";
                        return row;
                    }
                    if (!WindowsPrivilege.IsAdministrator)
                    {
                        row.Description += " Administrator access is required to change this service.";
                        return row;
                    }

                    if (state.Status.State == Stopped)
                    {
                        if (config.StartType == Disabled) row.Description += " The service is disabled in Windows.";
                        else if (!PrerequisitesRunning(scm, prerequisites))
                            row.Description += " Windows prerequisites could not all be verified as running.";
                        else row.CanStart = true;
                    }
                    else if (state.Status.State == Running)
                    {
                        if (config.StartType == Disabled)
                        {
                            row.Description += " The service is disabled. Keep it running until Windows allows recovery.";
                            return row;
                        }
                        row.ProcessStart = ProcessStart(state.ProcessId);
                        if (row.ProcessStart == 0 || (state.Status.ControlsAccepted & AcceptStop) == 0)
                        {
                            row.Description += " The running service is not ready for a verified stop.";
                            return row;
                        }
                        if (!HasNoActiveDependants(service))
                        {
                            row.Description += " An active Windows service depends on it.";
                            return row;
                        }
                        GuestCheck guests;
                        try { guests = InspectGuests(); }
                        catch (Exception error)
                        {
                            if (!(error is ManagementException) && !(error is COMException)
                                && !(error is InvalidOperationException) && !(error is UnauthorizedAccessException)) throw;
                            row.Description += " Guest status could not be verified. " + error.Message;
                            return row;
                        }
                        row.GuestSummary = guests.Summary;
                        row.Description += " " + row.GuestSummary;
                        row.CanStop = guests.NotOff == 0;
                    }
                    return row;
                }
            }
        }

        internal static string Change(Snapshot review, bool starting, out bool verified)
        {
            verified = false;
            if (!WindowsPrivilege.IsAdministrator
                || review == null || (starting ? !review.CanStart : !review.CanStop))
                throw new InvalidOperationException("The Hyper-V management action has not been verified.");

            uint rights = QueryConfig | QueryStatus | (starting ? StartAccess : StopAccess | EnumerateDependants);
            using (var scm = OpenSCManager(null, null, Connect))
            {
                if (scm.IsInvalid) throw NativeError("Windows Service Control Manager is unavailable.");
                using (var service = OpenService(scm, ServiceName, rights))
                {
                    if (service.IsInvalid) throw NativeError("Could not access the Hyper-V management service.");
                    ConfirmService(scm, service, review, starting);
                    if (starting)
                    {
                        if (!StartService(service, 0, IntPtr.Zero)) throw NativeError("Windows declined to start Hyper-V management.");
                    }
                    else
                    {
                        // Re-read guests and the exact service after approval and just before the SCM stop.
                        var guests = InspectGuests();
                        if (guests.NotOff != 0) throw new InvalidOperationException(guests.Summary);
                        ConfirmService(scm, service, review, false);
                        if (!HasNoActiveDependants(service))
                            throw new InvalidOperationException("An active Windows service now depends on Hyper-V management.");

                        ServiceStatus response;
                        if (!ControlService(service, StopControl, out response))
                            throw NativeError("Windows did not confirm the Hyper-V management stop request.");
                    }

                    var clock = Stopwatch.StartNew();
                    while (clock.Elapsed < TimeSpan.FromSeconds(25))
                    {
                        uint state;
                        try { state = ReadStatus(service).Status.State; }
                        catch (Win32Exception) { return "Windows accepted the request. Its final outcome is unavailable. Refresh before retrying."; }
                        if (starting && state == Running)
                        {
                            verified = true;
                            return "Windows verified that Hyper-V management is running.";
                        }
                        if (!starting && state == Stopped)
                        {
                            verified = true;
                            return "Windows verified that Hyper-V management stopped.";
                        }
                        if (starting && state == Stopped) return "The start request did not leave Hyper-V management running.";
                        Thread.Sleep(350);
                    }
                    return "Windows accepted the request. The final service state still needs verification.";
                }
            }
        }

        private static void ConfirmService(ServiceHandle scm, ServiceHandle service, Snapshot review, bool starting)
        {
            ServiceConfig config;
            string[] prerequisites;
            var identity = ReadIdentity(service, out config, out prerequisites);
            var state = ReadStatus(service);
            if (identity == null || identity != review.Identity || config.StartType == Disabled
                || state.Status.State != (starting ? Stopped : Running))
                throw new InvalidOperationException("The Hyper-V management service changed since review. Refresh and try again.");

            if (!starting && ((state.Status.ControlsAccepted & AcceptStop) == 0
                || state.ProcessId != review.ProcessId || ProcessStart(state.ProcessId) != review.ProcessStart))
                throw new InvalidOperationException("The running Hyper-V management instance changed since review.");
            if (starting && !PrerequisitesRunning(scm, prerequisites))
                throw new InvalidOperationException("The Hyper-V management prerequisites must already be running.");
        }

        internal static GuestCheck InspectGuests()
        {
            var result = new GuestCheck();
            bool hostSeen = false;
            var query = new ObjectQuery("SELECT Name, EnabledState, RequestedState, TransitioningToState, OperationalStatus FROM Msvm_ComputerSystem");
            var options = new EnumerationOptions { ReturnImmediately = true, Rewindable = false, Timeout = TimeSpan.FromSeconds(5) };
            using (var search = new ManagementObjectSearcher(@"root\virtualization\v2", query.QueryString, options))
            using (var systems = search.Get())
            {
                foreach (ManagementBaseObject system in systems)
                using (system)
                {
                    string name = system["Name"] as string;
                    var enabled = system["EnabledState"] as ushort?;
                    var operation = system["OperationalStatus"] as ushort[];
                    if (string.Equals(name, Environment.MachineName, StringComparison.OrdinalIgnoreCase))
                    {
                        if (hostSeen || enabled != 2 || !Healthy(operation))
                            throw new InvalidOperationException("The local Hyper-V provider status could not be verified.");
                        hostSeen = true;
                        continue;
                    }
                    Guid guestId;
                    if (!Guid.TryParseExact(name, "D", out guestId))
                        throw new InvalidOperationException("The Hyper-V provider returned an unrecognised computer system.");
                    result.Total++;
                    if (!IsConfirmedOff(enabled, system["RequestedState"] as ushort?,
                        system["TransitioningToState"] as ushort?, operation)) result.NotOff++;
                }
            }
            if (!hostSeen) throw new InvalidOperationException("The Hyper-V provider did not identify this host.");
            return result;
        }

        internal static bool IsConfirmedOff(ushort? enabled, ushort? requested, ushort? transitioning, ushort[] operation)
        {
            // 3 is Off, 5 is No Change. Other reported states may still hold memory or represent a transition.
            return enabled == 3 && (requested == 3 || requested == 5)
                && !transitioning.HasValue && Healthy(operation);
        }

        private static bool Healthy(ushort[] operation)
        {
            return operation != null && operation.Length == 1 && operation[0] == 2;
        }

        internal static bool IsExpectedExecutable(string command)
        {
            if (string.IsNullOrWhiteSpace(command)) return false;
            string image = Environment.ExpandEnvironmentVariables(command.Trim());
            if (image.Length > 2 && image[0] == '"' && image[image.Length - 1] == '"')
                image = image.Substring(1, image.Length - 2);
            return string.Equals(image, ExpectedExecutable, StringComparison.OrdinalIgnoreCase);
        }

        private static string ReadIdentity(ServiceHandle service, out ServiceConfig config, out string[] prerequisites)
        {
            uint size;
            config = default(ServiceConfig);
            prerequisites = null;
            if (QueryServiceConfig(service, IntPtr.Zero, 0, out size)
                || Marshal.GetLastWin32Error() != InsufficientBuffer || size == 0 || size > 65536) return null;
            IntPtr buffer = Marshal.AllocHGlobal((int)size);
            try
            {
                uint required;
                if (!QueryServiceConfig(service, buffer, size, out required)) return null;
                config = (ServiceConfig)Marshal.PtrToStructure(buffer, typeof(ServiceConfig));
                string binary = Marshal.PtrToStringUni(config.BinaryPath);
                string account = Marshal.PtrToStringUni(config.StartName);
                if (config.Type != OwnProcess || !IsExpectedExecutable(binary) || !File.Exists(ExpectedExecutable)
                    || !(string.Equals(account, "LocalSystem", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(account, @"NT AUTHORITY\SYSTEM", StringComparison.OrdinalIgnoreCase))) return null;
                prerequisites = ReadPrerequisites(config.Dependencies, buffer, size);
                return prerequisites == null ? null : config.StartType + "|" + binary + "|" + account
                    + "|" + string.Join("|", prerequisites);
            }
            finally { Marshal.FreeHGlobal(buffer); }
        }

        private static string[] ReadPrerequisites(IntPtr address, IntPtr buffer, uint size)
        {
            if (address == IntPtr.Zero) return new string[0];
            long start = address.ToInt64() - buffer.ToInt64();
            if (start < 0 || start >= size || start % 2 != 0) return null;
            var prerequisites = new System.Collections.Generic.List<string>();
            var entry = new StringBuilder();
            for (int offset = (int)start; offset <= size - sizeof(char); offset += sizeof(char))
            {
                char c = (char)Marshal.ReadInt16(buffer, offset);
                if (c != '\0') entry.Append(c);
                else if (entry.Length == 0) return prerequisites.ToArray();
                else
                {
                    prerequisites.Add(entry.ToString());
                    entry.Clear();
                }
            }
            return null;
        }

        private static bool PrerequisitesRunning(ServiceHandle scm, string[] prerequisites)
        {
            foreach (string name in prerequisites)
            {
                // An SCM load-order group cannot be verified as a single running service.
                if (name[0] == '+') return false;
                using (var dependency = OpenService(scm, name, QueryStatus))
                    if (dependency.IsInvalid || ReadStatus(dependency).Status.State != Running) return false;
            }
            return true;
        }

        private static long ProcessStart(uint id)
        {
            if (id == 0) return 0;
            using (var process = OpenProcess(QueryLimitedProcess, false, id))
            {
                if (process.IsInvalid) return 0;
                var image = new StringBuilder(1024);
                int size = image.Capacity;
                long start, exit, kernel, user;
                return QueryFullProcessImageName(process, 0, image, ref size)
                    && IsExpectedExecutable(image.ToString()) && GetProcessTimes(process, out start, out exit, out kernel, out user)
                    ? start : 0;
            }
        }

        private static ServiceStatusProcess ReadStatus(ServiceHandle service)
        {
            ServiceStatusProcess status;
            uint size;
            if (!QueryServiceStatusEx(service, 0, out status, (uint)Marshal.SizeOf(typeof(ServiceStatusProcess)), out size))
                throw NativeError("Windows service status is unavailable.");
            return status;
        }

        private static bool HasNoActiveDependants(ServiceHandle service)
        {
            uint size, count;
            if (EnumDependentServices(service, ActiveDependants, IntPtr.Zero, 0, out size, out count)) return count == 0;
            if (Marshal.GetLastWin32Error() == MoreData) return false;
            throw NativeError("Windows service dependencies could not be verified.");
        }

        private static Win32Exception NativeError(string message)
        {
            int code = Marshal.GetLastWin32Error();
            return new Win32Exception(code, message + " " + new Win32Exception(code).Message);
        }

        private static string StateName(uint state)
        {
            switch (state)
            {
                case Stopped: return "Stopped";
                case 2: return "Starting";
                case 3: return "Stopping";
                case Running: return "Running";
                case 5: return "Resuming";
                case 6: return "Pausing";
                case 7: return "Paused";
                default: return "Unknown";
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ServiceConfig
        {
            internal uint Type, StartType, ErrorControl;
            internal IntPtr BinaryPath, LoadOrderGroup;
            internal uint Tag;
            internal IntPtr Dependencies, StartName, DisplayName;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ServiceStatus
        {
            internal uint Type, State, ControlsAccepted, Win32ExitCode, ServiceExitCode, CheckPoint, WaitHint;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ServiceStatusProcess
        {
            internal ServiceStatus Status;
            internal uint ProcessId, Flags;
        }

        private sealed class ServiceHandle : SafeHandleZeroOrMinusOneIsInvalid
        {
            private ServiceHandle() : base(true) { }
            protected override bool ReleaseHandle() { return CloseServiceHandle(handle); }
        }

        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern ServiceHandle OpenSCManager(string machine, string database, uint rights);
        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern ServiceHandle OpenService(ServiceHandle manager, string name, uint rights);
        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool CloseServiceHandle(IntPtr handle);
        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool QueryServiceConfig(ServiceHandle service, IntPtr buffer, uint size, out uint required);
        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool QueryServiceStatusEx(ServiceHandle service, int level, out ServiceStatusProcess status, uint size, out uint required);
        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool EnumDependentServices(ServiceHandle service, uint state, IntPtr buffer, uint size, out uint required, out uint count);
        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool ControlService(ServiceHandle service, uint control, out ServiceStatus status);
        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool StartService(ServiceHandle service, uint argumentCount, IntPtr arguments);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern SafeProcessHandle OpenProcess(uint access, bool inherit, uint id);
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool QueryFullProcessImageName(SafeProcessHandle process, uint flags, StringBuilder image, ref int size);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetProcessTimes(SafeProcessHandle process, out long start, out long exit, out long kernel, out long user);
    }
}
