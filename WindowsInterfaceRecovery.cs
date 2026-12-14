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
using System.Windows.Forms;
using Microsoft.Win32.SafeHandles;

namespace RamReclaim
{
    internal sealed class WindowsInterfaceRecovery
    {
        internal static readonly string[] ProfileNames = {
            "Light shell refresh", "Standard shell recovery", "Intensive shell recovery", "Emergency full recovery" };
        private static readonly string[] Light = { "TextInputHost", "Widgets", "PhoneExperienceHost" };
        private static readonly string[] Standard = { "StartMenuExperienceHost", "SearchHost", "SearchApp", "ShellExperienceHost" };
        private static readonly string[] Intensive = { "explorer", "RuntimeBroker", "ApplicationFrameHost" };
        private static readonly string[] External = { "OneDrive", "OneDrive.Sync.Service", "GoogleDriveFS", "Dropbox", "MEGAsync",
            "Docker Desktop", "com.docker.backend" };
        private static readonly string[] Approved = Intensive.Concat(Standard).Concat(Light).Concat(External).ToArray();
        private static readonly string Windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        private static readonly string Explorer = Path.Combine(Windows, "explorer.exe");
        private static readonly string WindowsApps = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "WindowsApps");
        private readonly string settings;
        private readonly string[][] profiles = Enumerable.Range(0, ProfileNames.Length).Select(DefaultTargets).ToArray();
        private int selected = 1;

        internal WindowsInterfaceRecovery(string directory)
        {
            settings = Path.Combine(directory, "shell-recovery-profiles.txt");
            try
            {
                var lines = File.ReadAllLines(settings);
                if (lines.Length != profiles.Length) return;
                for (int i = 0; i < lines.Length; i++) profiles[i] = ApprovedTargets(lines[i].Split('|'));
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        internal static string[] DefaultTargets(int index)
        {
            if (index == 0) return Light.ToArray();
            var standard = Standard.Concat(Light);
            if (index == 1) return standard.ToArray();
            var intensive = new[] { "explorer" }.Concat(standard).Concat(Intensive.Skip(1));
            return (index == 2 ? intensive : intensive.Concat(External)).ToArray();
        }

        internal static string[] ApprovedTargets(IEnumerable<string> names)
        {
            return names.Select(name => Approved.FirstOrDefault(approved => approved.Equals(name, StringComparison.OrdinalIgnoreCase)))
                .Where(name => name != null).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        }

        internal string[] Review(ReclaimForm owner, out string profileName)
        {
            profileName = null;
            using (var dialog = new Form { Text = "Refresh Windows interface", StartPosition = FormStartPosition.CenterParent,
                ShowInTaskbar = false, MinimizeBox = false, MaximizeBox = false, Font = owner.Font,
                AutoScaleMode = AutoScaleMode.Dpi, ClientSize = new Size(540, 445), MinimumSize = new Size(450, 375) })
            {
                var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(12), ColumnCount = 1, RowCount = 5 };
                layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
                layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                var picker = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill,
                    AccessibleName = "Recovery profile" };
                picker.Items.AddRange(ProfileNames);
                var summary = new Label { AutoSize = true, Margin = new Padding(3, 5, 3, 5) };
                var checklist = new CheckedListBox { Dock = DockStyle.Fill, CheckOnClick = true,
                    AccessibleName = "Approved recovery processes" };
                var notice = new Label { AutoSize = true };
                var buttons = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill };
                var defaults = new Button { Text = "Reset this profile", AutoSize = true };
                var save = new Button { Text = "Save profile", AutoSize = true };
                var review = new Button { Text = "Review and refresh…", AutoSize = true };
                var cancel = new Button { Text = "Cancel", AutoSize = true, DialogResult = DialogResult.Cancel };
                buttons.Controls.AddRange(new Control[] { defaults, save, review, cancel });
                layout.Controls.Add(picker, 0, 0);
                layout.Controls.Add(summary, 0, 1);
                layout.Controls.Add(checklist, 0, 2);
                layout.Controls.Add(notice, 0, 3);
                layout.Controls.Add(buttons, 0, 4);
                dialog.Controls.Add(layout);
                dialog.CancelButton = cancel;

                Action<string[]> show = targets =>
                {
                    checklist.Items.Clear();
                    foreach (var name in Approved) checklist.Items.Add(name, targets.Contains(name));
                };
                Func<string[]> checkedTargets = () => ApprovedTargets(checklist.CheckedItems.Cast<string>());
                picker.SelectedIndexChanged += delegate
                {
                    selected = picker.SelectedIndex;
                    summary.Text = new[] { "For minor input, widget or phone integration issues.",
                        "For persistent Start, search, input or shell problems.",
                        "For broader shell problems when restarting Explorer is acceptable.",
                        "For severe slowdowns. May interrupt syncing and Docker workloads." }[selected];
                    show(profiles[selected]);
                    notice.Text = "You can edit the allowlist for this profile.";
                };
                picker.SelectedIndex = selected;
                defaults.Click += delegate { show(DefaultTargets(selected)); notice.Text = "Defaults restored. Save to keep them."; };
                save.Click += delegate
                {
                    var copy = (string[][])profiles.Clone();
                    copy[selected] = checkedTargets();
                    try
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(settings));
                        File.WriteAllLines(settings, copy.Select(targets => string.Join("|", targets)));
                        profiles[selected] = copy[selected];
                        notice.Text = "Profile saved.";
                    }
                    catch (IOException error) { notice.Text = "Could not save the profile: " + error.Message; }
                    catch (UnauthorizedAccessException error) { notice.Text = "Could not save the profile: " + error.Message; }
                };
                string[] confirmed = null;
                review.Click += delegate
                {
                    var targets = checkedTargets();
                    if (targets.Length == 0) { notice.Text = "Choose at least one process."; return; }
                    // Refresh the desktop shell last so its controls remain available during earlier requests.
                    targets = targets.OrderBy(name => name == "explorer" ? 2 : External.Contains(name) ? 1 : 0).ToArray();
                    string message = "Only the listed processes in your current Windows session will be considered. "
                        + "Windows normally relaunches shell helpers on demand.";
                    if (targets.Contains("explorer")) message += " The taskbar may disappear temporarily and File Explorer windows can close.";
                    if (targets.Any(External.Contains)) message += " Syncing and local workloads may be interrupted.";
                    if (!BackgroundPanel.ShowDetails(dialog, "Confirm " + ProfileNames[selected], message,
                        string.Join(Environment.NewLine, targets.Select(name => name + ".exe")), "Refresh interface")) return;
                    confirmed = targets;
                    dialog.DialogResult = DialogResult.OK;
                };
                owner.Visuals.Apply(dialog);
                if (dialog.ShowDialog(owner) != DialogResult.OK) return null;
                profileName = ProfileNames[selected];
                return confirmed;
            }
        }

        internal static string Run(string[] confirmed)
        {
            var reports = new List<string>();
            var stopped = new Dictionary<string, int>();
            var restarts = new Dictionary<string, Tuple<string, SafeAccessTokenHandle>>();
            uint ownSession;
            using (var current = Process.GetCurrentProcess()) ownSession = (uint)current.SessionId;
            try
            {
                foreach (string name in ApprovedTargets(confirmed))
                {
                    string restartPath = null;
                    SafeAccessTokenHandle restartToken = null;
                    try
                    {
                        foreach (var process in Process.GetProcessesByName(name))
                        using (process)
                        {
                            int pid = process.Id;
                            uint session;
                            if (!BackgroundProcess.ProcessIdToSessionId(pid, out session) || session != ownSession) continue;
                            using (var handle = BackgroundProcess.OpenProcess(BackgroundProcess.Query | BackgroundProcess.Terminate
                                | BackgroundProcess.Synchronize, false, pid))
                            {
                                try
                                {
                                    if (handle.IsInvalid) throw new Win32Exception(Marshal.GetLastWin32Error());
                                    string path = BackgroundProcess.ImagePath(handle);
                                    if (!MatchesTarget(name, path) || !BackgroundProcess.OwnedByCurrentUser(handle))
                                        throw new InvalidOperationException("Could not verify the executable and its account.");
                                    string restriction = BackgroundProcess.EndRestriction(handle, pid, path, BackgroundProcess.ReadServiceHosts());
                                    if (restriction != null) throw new InvalidOperationException(restriction + ".");
                                    // Cache an original standard token before ending any task that we must explicitly relaunch.
                                    if (name == "explorer" || External.Contains(name))
                                    {
                                        using (var token = ReadStandardToken(handle))
                                            if (restartToken == null)
                                            {
                                                restartToken = DuplicatePrimaryToken(token);
                                                restartPath = path;
                                            }
                                        if (!string.Equals(path, restartPath, StringComparison.OrdinalIgnoreCase))
                                            throw new InvalidOperationException("Multiple installations found. This instance was left running.");
                                    }
                                    if (BackgroundProcess.WaitForSingleObject(handle, 0) == BackgroundProcess.WaitObject0) continue;
                                    if (!BackgroundProcess.TerminateProcess(handle, 1)) throw new Win32Exception(Marshal.GetLastWin32Error());
                                    if (BackgroundProcess.WaitForSingleObject(handle, 3000) != BackgroundProcess.WaitObject0)
                                    {
                                        reports.Add(name + " (PID " + pid + "): stop requested, but exit was not confirmed.");
                                        continue;
                                    }
                                    int count;
                                    stopped.TryGetValue(name, out count);
                                    stopped[name] = count + 1;
                                }
                                catch (Win32Exception error) { reports.Add(name + " (PID " + pid + "): " + error.Message); }
                                catch (InvalidOperationException error) { reports.Add(name + " (PID " + pid + "): " + error.Message); }
                                catch (UnauthorizedAccessException error) { reports.Add(name + " (PID " + pid + "): " + error.Message); }
                            }
                        }
                        if (stopped.ContainsKey(name) && restartToken != null)
                        {
                            restarts.Add(name, Tuple.Create(restartPath, restartToken));
                            restartToken = null;
                        }
                    }
                    catch (Win32Exception error) { reports.Add(name + ": " + error.Message); }
                    catch (InvalidOperationException error) { reports.Add(name + ": " + error.Message); }
                    finally { if (restartToken != null) restartToken.Dispose(); }
                }

                if (restarts.Count > 0) Thread.Sleep(750);
                foreach (var entry in restarts.OrderBy(item => item.Key == "explorer" ? 0 : 1))
                {
                    string name = entry.Key;
                    if ((name == "com.docker.backend" && restarts.ContainsKey("Docker Desktop"))
                        || (name == "OneDrive.Sync.Service" && restarts.ContainsKey("OneDrive")))
                    {
                        reports.Add(name + ": letting its parent app handle the restart.");
                        continue;
                    }
                    try
                    {
                        if (!IsRunning(name, ownSession))
                        {
                            Relaunch(entry.Value.Item1, entry.Value.Item2);
                            reports.Add(name + ": start requested.");
                        }
                    }
                    catch (Win32Exception error) { reports.Add(name + ": " + error.Message); }
                    catch (InvalidOperationException error) { reports.Add(name + ": " + error.Message); }
                }
            }
            finally
            {
                foreach (var entry in restarts.Values) entry.Item2.Dispose();
            }
            if (stopped.Count > 0) Thread.Sleep(1250);
            foreach (var entry in stopped)
                reports.Add(entry.Key + ": ended " + entry.Value + (entry.Value == 1 ? " instance; " : " instances; ")
                    + (IsRunning(entry.Key, ownSession) ? "a matching process is now running."
                        : (entry.Key == "explorer" || External.Contains(entry.Key) ? "restart not yet verified." : "Windows can relaunch it on demand.")));
            if (reports.Count == 0) reports.Add("No matching processes were running in this session.");
            return string.Join(Environment.NewLine, reports);
        }

        private static bool MatchesTarget(string name, string path)
        {
            if (path == null || !string.Equals(Path.GetFileName(path), name + ".exe", StringComparison.OrdinalIgnoreCase)) return false;
            if (name == "explorer") return string.Equals(path, Explorer, StringComparison.OrdinalIgnoreCase);
            return External.Contains(name) || path.StartsWith(Windows + "\\", StringComparison.OrdinalIgnoreCase)
                || path.StartsWith(WindowsApps + "\\", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsRunning(string name, uint session)
        {
            bool found = false;
            int explorerShellId = 0;
            if (name == "explorer" && GetWindowThreadProcessId(GetShellWindow(), out explorerShellId) == 0) return false;
            foreach (var process in Process.GetProcessesByName(name))
            using (process)
            {
                if (name == "explorer" && process.Id != explorerShellId) continue;
                uint other;
                if (!BackgroundProcess.ProcessIdToSessionId(process.Id, out other) || other != session) continue;
                using (var handle = BackgroundProcess.OpenProcess(BackgroundProcess.Query, false, process.Id))
                    if (!handle.IsInvalid && MatchesTarget(name, BackgroundProcess.ImagePath(handle))
                        && BackgroundProcess.OwnedByCurrentUser(handle)) found = true;
            }
            return found;
        }

        private static SafeAccessTokenHandle ReadStandardToken(SafeProcessHandle process)
        {
            SafeAccessTokenHandle token;
            if (!OpenProcessToken(process, 0x000A, out token)) throw new Win32Exception(Marshal.GetLastWin32Error());
            bool elevated;
            if (WindowsPrivilege.TryReadElevation(token.DangerousGetHandle(), out elevated) && !elevated) return token;
            token.Dispose();
            throw new InvalidOperationException("A standard-user token was not available for relaunch. This process was left running.");
        }

        private static SafeAccessTokenHandle DuplicatePrimaryToken(SafeAccessTokenHandle token)
        {
            SafeAccessTokenHandle duplicate;
            if (!DuplicateTokenEx(token, 0x000B, IntPtr.Zero, 2, 1, out duplicate))
                throw new Win32Exception(Marshal.GetLastWin32Error());
            return duplicate;
        }

        private static void Relaunch(string path, SafeAccessTokenHandle token)
        {
            var startup = new StartupInfo { Size = Marshal.SizeOf(typeof(StartupInfo)), Desktop = @"winsta0\default" };
            ProcessInfo process;
            if (!CreateProcessWithTokenW(token, 0, path, new StringBuilder("\"" + path + "\""), 0, IntPtr.Zero,
                Path.GetDirectoryName(path), ref startup, out process))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not relaunch " + Path.GetFileName(path) + " with standard permissions: "
                    + new Win32Exception(Marshal.GetLastWin32Error()).Message);
            CloseHandle(process.Thread);
            CloseHandle(process.Process);
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct StartupInfo
        {
            internal int Size;
            internal string Reserved, Desktop, Title;
            internal int X, Y, XSize, YSize, XChars, YChars, Fill, Flags;
            internal short Show, ReservedSize;
            internal IntPtr ReservedData, StdIn, StdOut, StdErr;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ProcessInfo
        {
            internal IntPtr Process, Thread;
            internal int ProcessId, ThreadId;
        }

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool OpenProcessToken(SafeProcessHandle process, uint access, out SafeAccessTokenHandle token);
        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool DuplicateTokenEx(SafeAccessTokenHandle token, uint access, IntPtr attributes,
            int impersonationLevel, int tokenType, out SafeAccessTokenHandle duplicate);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        private static extern bool CreateProcessWithTokenW(SafeAccessTokenHandle token, uint logonFlags, string application,
            StringBuilder commandLine, uint flags, IntPtr environment, string directory, ref StartupInfo startup, out ProcessInfo process);
        [DllImport("user32.dll")] private static extern IntPtr GetShellWindow();
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out int processId);
        [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
    }
}
