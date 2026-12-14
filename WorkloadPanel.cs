using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace RamReclaim
{
    internal sealed class Workload
    {
        public string Key { get; set; }
        public string Kind { get; set; }
        public string Name { get; set; }
        public string State { get; set; }
        public string Memory { get; set; }
        public string Action { get; set; }
        public string Token { get; set; }
        public bool CanStop { get; set; }
        public bool CanStart { get; set; }
        public string StartToken { get; set; }
        public string StartAction { get; set; }
        public string ChoiceUnavailable { get; set; }
        internal bool CanChoose { get { return string.IsNullOrEmpty(ChoiceUnavailable); } }
    }

    internal sealed class Inventory
    {
        public List<Workload> Rows { get; set; }
        public List<string> Messages { get; set; }
    }

    internal sealed class WorkloadPanel : UserControl
    {
        private const double GiB = 1073741824.0;
        private const string WslShutdownKey = "wsl-host:shutdown";
        private const string HyperVShutdownKey = "vm:all";
        private readonly CloseProfile profile;
        private readonly string script;
        private readonly DataGridView grid = new DataGridView();
        private readonly KeepColumnSort keepSort;
        private readonly Label memory = new Label { AutoSize = true, Margin = Padding.Empty, Text = "Reading Windows RAM…" };
        private readonly TextBox status = new TextBox();
        private readonly TextBox choiceDetails = new TextBox { AccessibleName = "Selected workload details",
            Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical,
            BackColor = SystemColors.Window };
        private readonly Label selectionCount = new Label { AutoSize = true, AccessibleName = "Workload stop scope",
            Margin = new Padding(5, 7, 5, 0) };
        private readonly Button refresh = new Button { Text = "Refresh", AutoSize = true };
        private readonly Button keepAll = new Button { Text = "Keep all", AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink };
        private readonly Button clearKeep = new Button { Text = "Mark all", AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink };
        private readonly Button stop = new Button { Text = "Review and stop", AutoSize = true };
        private readonly Button start = new Button { Text = "Review and start", AutoSize = true };
        private readonly HyperVManagementPanel hyperVManagement = new HyperVManagementPanel();
        private bool busy;
        private bool changing;
        private bool loaded;
        private bool loading;

        internal WorkloadPanel(CloseProfile profile, string script)
        {
            this.profile = profile;
            this.script = script;
            Dock = DockStyle.Fill;
            var tips = new HelpTips(this);
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(10, 6, 10, 6),
                ColumnCount = 1, RowCount = 4 };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(layout);
            var memorySummary = new TableLayoutPanel { AutoSize = true, ColumnCount = 1, RowCount = 2 };
            memorySummary.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            memorySummary.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            memorySummary.Controls.Add(memory, 0, 0);
            memorySummary.Controls.Add(new Label { AutoSize = true, Margin = new Padding(0, 3, 0, 4),
                Text = "WSL shares RAM across distributions. Hyper-V shows assigned host RAM." }, 0, 1);
            layout.Controls.Add(InventoryVisuals.RefreshToolbar(memorySummary, refresh), 0, 0);
            tips.Set(memory, "Shows available and total physical RAM reported by Windows when the list is read.");

            grid.AccessibleName = "Strata models, WSL distributions, Docker and Hyper-V virtual machines";
            grid.Dock = DockStyle.Fill;
            grid.AllowUserToAddRows = false;
            grid.AllowUserToDeleteRows = false;
            grid.AllowUserToResizeRows = false;
            grid.MultiSelect = false;
            grid.RowHeadersVisible = false;
            grid.Columns.Add(new DataGridViewCheckBoxColumn { HeaderText = "Keep" });
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Type", ReadOnly = true });
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Workload", ReadOnly = true });
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "State", ReadOnly = true });
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Memory", ReadOnly = true });
            InventoryVisuals.AlignValues(grid.Columns[4]);
            keepSort = new KeepColumnSort(grid);
            tips.Set(grid, "Use arrow keys to choose a row and read its impact below. Press Space in a Keep box to mark or unmark it.");
            tips.Columns(grid, "Leave checked to keep this workload. Clear it to include eligible stops in the review. Click the heading or press Ctrl+K to sort.",
                "Shows the provider, including Windows Subsystem for Linux (WSL) and Hyper-V.",
                "Names the individual workload or a group that can be stopped together.",
                "Shows the state reported by the workload provider.",
                "Shows provider-reported memory. WSL shares a total and Hyper-V shows assigned RAM.");
            grid.CurrentCellDirtyStateChanged += delegate
            {
                if (grid.IsCurrentCellDirty) grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
            };
            grid.CellBeginEdit += delegate(object sender, DataGridViewCellCancelEventArgs args) { args.Cancel = busy; };
            grid.CellValueChanged += SaveChoice;
            grid.CurrentCellChanged += delegate
            {
                if (changing) return;
                ShowChoiceDetails();
                UpdateStartButton();
            };
            status.AccessibleName = "Workload status and actions";
            status.Multiline = true;
            status.ReadOnly = true;
            status.ScrollBars = ScrollBars.Vertical;
            status.Text = "Workload status will appear here after the inventory loads.";
            tips.Set(choiceDetails, "Shows what starting or stopping the selected workload would affect. Drag the divider to give it more room.");
            tips.Set(status, "Shows provider messages and results from recent actions.");
            var information = InventoryVisuals.DetailPair("Selected workload", choiceDetails, "Inventory and results", status);
            layout.Controls.Add(new ResizablePane("Resize workload information", grid, information, 83, 60), 0, 1);
            ShowChoiceDetails();

            var actions = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0, 3, 0, 0) };
            actions.Controls.Add(stop);
            actions.Controls.Add(selectionCount);
            actions.Controls.Add(start);
            actions.Controls.Add(clearKeep);
            actions.Controls.Add(keepAll);
            foreach (var button in actions.Controls.OfType<Button>()) button.Margin = new Padding(2, 3, 2, 3);
            actions.Controls.Add(InventoryColumns.AddResetButton(grid, 58, 95, 370, 120, 110));
            layout.Controls.Add(actions, 0, 2);
            tips.Set(keepAll, "Save Keep for all workloads with an available checkbox.");
            tips.Set(clearKeep, "Clear Keep for all workloads with an available checkbox. Check the stop list before confirming.");
            tips.Set(stop, "See which workloads are eligible to stop before confirming.");
            tips.Set(start, "Review starting the selected stopped workload if its provider supports it.");
            tips.Set(refresh, "Read current workload state, memory and Hyper-V management availability.");
            tips.Set(selectionCount, "Marked counts cleared Keep boxes. The review button counts eligible stop actions, with group stops counted once.");

            hyperVManagement.Dock = DockStyle.Fill;
            hyperVManagement.Margin = Padding.Empty;
            layout.Controls.Add(hyperVManagement, 0, 3);

            refresh.Click += async delegate { hyperVManagement.RefreshStatus(); await Reload(); };
            hyperVManagement.ManagementChanged += async delegate
            {
                if (!busy && !IsDisposed) await Reload();
            };
            keepAll.Click += delegate { SetAllChoices(true); };
            clearKeep.Click += delegate { SetAllChoices(false); };
            stop.Click += StopSelected;
            start.Click += StartSelected;
            UpdateButtons();
        }

        internal async void LoadOnFirstVisit()
        {
            if (busy) return;
            hyperVManagement.RefreshStatus();
            if (!loaded) await Reload();
        }

        private void SetBusy(bool value)
        {
            busy = value;
            refresh.Enabled = !value;
            UpdateButtons();
        }

        private void UpdateButtons()
        {
            var choices = ChoiceRows().Select(row => (Workload)row.Tag).ToList();
            int selected = choices.Count(item => profile.Closes(item.Key));
            int stoppable = Selection().Count();
            keepAll.Enabled = !busy && selected > 0;
            clearKeep.Enabled = !busy && selected < choices.Count;
            stop.Enabled = !busy && stoppable > 0;
            stop.Text = string.Format("Review and stop ({0})", stoppable);
            UpdateStartButton();
            selectionCount.Text = loading ? "Reading inventory…" : !loaded ? "No workload inventory" :
                selected == 0 && choices.Count > 0 ? "Clear Keep to mark" : string.Format("{0} marked", selected);
        }

        private IEnumerable<DataGridViewRow> ChoiceRows()
        {
            return grid.Rows.Cast<DataGridViewRow>()
                .Where(row => row.Tag is Workload && ((Workload)row.Tag).CanChoose);
        }

        private IEnumerable<Workload> Selection()
        {
            return StopActions(ChoiceRows().Select(row => (Workload)row.Tag)
                .Where(row => row.CanStop && profile.Closes(row.Key)).ToArray());
        }

        internal static IEnumerable<Workload> StopActions(Workload[] selected)
        {
            bool allWsl = selected.Any(row => row.Key == WslShutdownKey);
            bool allHyperV = selected.Any(row => row.Key == HyperVShutdownKey);
            return selected.Where(row => (!allWsl || !row.Key.StartsWith("wsl:", StringComparison.Ordinal))
                && (!allHyperV || row.Key == HyperVShutdownKey || !row.Key.StartsWith("vm:", StringComparison.Ordinal)))
                .OrderBy(row => allWsl && row.Key == "docker:desktop" ? 0 : 1);
        }

        private void ShowChoiceDetails()
        {
            var item = SelectedWorkload();
            if (item == null)
            {
                choiceDetails.Text = "Select a workload to see what starting or stopping it would affect.";
                return;
            }
            string message = item.CanStart ? item.StartAction : item.Action;
            if (item.CanChoose && !item.CanStop && !item.CanStart) message = "Stop is currently unavailable. " + message;
            if (item.Key == WslShutdownKey || item.Key == HyperVShutdownKey)
                message += " Selecting this group takes precedence over its individual choices.";
            string feature;
            switch (item.Kind)
            {
                case "WSL": feature = "The Windows Subsystem for Linux (WSL) runs Linux apps inside Windows."; break;
                case "Hyper-V": feature = "Hyper-V runs virtual computers on this PC."; break;
                case "Docker": feature = "Docker Desktop runs containers, which package apps with what they need to run."; break;
                case "Strata": feature = "Strata runs AI models locally on this PC."; break;
                default: feature = ""; break;
            }
            if (!string.IsNullOrEmpty(feature))
                message = string.IsNullOrEmpty(message) ? feature : feature + Environment.NewLine + message;
            choiceDetails.Text = message;
        }

        private Workload SelectedWorkload()
        {
            return grid.CurrentRow == null ? null : grid.CurrentRow.Tag as Workload;
        }

        private void UpdateStartButton()
        {
            var item = SelectedWorkload();
            start.Enabled = !busy && item != null && item.CanStart && !string.IsNullOrEmpty(item.StartToken);
        }

        private void SetAllChoices(bool keep)
        {
            if (busy) return;
            var rows = ChoiceRows().ToArray();
            try
            {
                profile.SetClose(rows.Select(row => ((Workload)row.Tag).Key), !keep);
                changing = true;
                try
                {
                    foreach (var row in rows) row.Cells[0].Value = keep;
                    keepSort.Apply();
                }
                finally { changing = false; }
                ShowChoiceDetails();
            }
            catch (Exception error) { status.Text = "Could not save choices. " + error.Message; }
            UpdateButtons();
        }

        private async Task Reload()
        {
            loading = true;
            SetBusy(true);
            RefreshMemorySummary();
            status.Text = loaded ? "Refreshing workload state. This can take a minute." :
                "Reading WSL, Hyper-V, Docker and Strata. This can take a minute.";
            try { await ReadAndDisplay(); }
            catch (Exception error)
            {
                if (IsDisposed) return;
                grid.Rows.Clear();
                status.Text = "Could not read workloads. Use Refresh to try again." + Environment.NewLine + error.Message;
                loaded = false;
            }
            finally
            {
                loading = false;
                if (!IsDisposed) SetBusy(false);
            }
        }

        private ulong RefreshMemorySummary()
        {
            ulong total;
            ulong available = Desktop.AvailablePhysicalMemory(out total);
            memory.Text = InventoryVisuals.WindowsRamSummary(available, total);
            return available;
        }

        private async Task ReadAndDisplay(string operationResult = null, ulong beforeStopping = 0)
        {
            var inventory = await Task.Run(() => ReadInventory());
            if (IsDisposed) return;
            changing = true;
            try
            {
                grid.Rows.Clear();
                foreach (var item in inventory.Rows)
                {
                    var row = grid.Rows[grid.Rows.Add(null, item.Kind, item.Name, item.State, item.Memory)];
                    row.Tag = item;
                    if (item.CanChoose) row.Cells[0].Value = !profile.Closes(item.Key);
                    else
                    {
                        row.Cells[0] = new DataGridViewTextBoxCell { Value = item.ChoiceUnavailable,
                            ToolTipText = item.Action,
                            Style = new DataGridViewCellStyle { Alignment = DataGridViewContentAlignment.MiddleCenter } };
                        row.Cells[0].ReadOnly = true;
                    }
                    string impact = item.CanStart ? item.StartAction : item.Action;
                    row.Cells[2].ToolTipText = string.IsNullOrEmpty(impact) ? item.Name : item.Name + Environment.NewLine + impact;
                }
                keepSort.Apply();
            }
            finally { changing = false; }
            ShowChoiceDetails();
            loaded = true;
            ulong available = RefreshMemorySummary();
            var message = new List<string>();
            if (inventory.Rows.Count == 0) message.Add("No workloads found.");
            if (beforeStopping > 0)
                message.Add(available > 0
                    ? string.Format("Windows available RAM: {0:F1} → {1:F1} GiB.", beforeStopping / GiB, available / GiB)
                    : string.Format("Before stopping: {0:F1} GiB available", beforeStopping / GiB));
            if (!string.IsNullOrEmpty(operationResult)) message.Add(operationResult);
            if (inventory.Messages.Count > 0) message.AddRange(inventory.Messages);
            status.Text = message.Count == 0 ? "Workload list refreshed." : string.Join(Environment.NewLine, message);
        }

        internal Inventory ReadInventory() { return Call<Inventory>("List"); }

        private void SaveChoice(object sender, DataGridViewCellEventArgs change)
        {
            if (changing || busy || change.RowIndex < 0 || change.ColumnIndex != 0) return;
            var row = grid.Rows[change.RowIndex];
            var item = (Workload)row.Tag;
            if (item == null || !item.CanChoose) return;
            try { profile.SetClose(item.Key, !(bool)row.Cells[0].Value); }
            catch (Exception error)
            {
                changing = true;
                row.Cells[0].Value = !profile.Closes(item.Key);
                changing = false;
                status.Text = "Could not save choice. " + error.Message;
            }
            UpdateButtons();
        }

        private async void StopSelected(object sender, EventArgs args)
        {
            var selected = Selection().ToArray();
            if (selected.Length == 0) return;
            var review = selected.Select(item => item.Kind + " · " + item.Name + Environment.NewLine + item.Action);
            if (!BackgroundPanel.ShowDetails(this, "Review workload shutdown", "Stop the workloads listed below?",
                string.Join(Environment.NewLine + Environment.NewLine, review), "Stop workloads")) return;
            SetBusy(true);
            hyperVManagement.Enabled = false;
            ulong before = Desktop.AvailablePhysicalMemory();
            var results = new List<string>();
            try
            {
                foreach (var item in selected)
                {
                    status.Text = "Stopping " + item.Name + "…";
                    try
                    {
                        string outcome = await Task.Run(() => Call<string>("Stop", item));
                        results.Add(item.Name + ": " + outcome);
                    }
                    catch (Exception error) { results.Add(item.Name + ": " + error.Message); }
                    if (IsDisposed) return;
                }
                await ReadAndDisplay(string.Join(Environment.NewLine, results), before);
            }
            catch (Exception error)
            {
                if (before > 0) results.Insert(0, string.Format("Before stopping: {0:F1} GiB available", before / GiB));
                grid.Rows.Clear();
                loaded = false;
                status.Text = string.Join(Environment.NewLine, results.Concat(new[] { error.Message }));
            }
            finally
            {
                if (!IsDisposed)
                {
                    SetBusy(false);
                    hyperVManagement.Enabled = true;
                    hyperVManagement.RefreshStatus();
                }
            }
        }

        private async void StartSelected(object sender, EventArgs args)
        {
            var item = SelectedWorkload();
            if (busy || item == null || !item.CanStart || string.IsNullOrEmpty(item.StartToken)) return;
            if (!BackgroundPanel.ShowDetails(this, "Review workload start", "Start the selected workload?",
                item.Kind + " · " + item.Name + Environment.NewLine + item.StartAction, "Start workload")) return;
            SetBusy(true);
            hyperVManagement.Enabled = false;
            try
            {
                status.Text = "Starting " + item.Name + "…";
                string outcome = await Task.Run(() => Call<string>("Start", item));
                if (!IsDisposed) await ReadAndDisplay(item.Name + ": " + outcome);
            }
            catch (Exception error)
            {
                if (!IsDisposed) status.Text = "Could not confirm the workload start. " + error.Message;
            }
            finally
            {
                if (!IsDisposed)
                {
                    SetBusy(false);
                    hyperVManagement.Enabled = true;
                    hyperVManagement.RefreshStatus();
                }
            }
        }

        private T Call<T>(string operation, Workload item = null)
        {
            string executable = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
            int timeout = operation == "List" ? 60000 : 150000;
            string token = item == null ? "" : operation == "Start" ? item.StartToken : item.Token;
            var json = new JavaScriptSerializer();
            if (WindowsPrivilege.IsAdministrator)
            {
                var request = json.Serialize(new { Action = operation, Key = item == null ? "" : item.Key,
                    Token = token });
                string worker = Path.Combine(Path.GetDirectoryName(script), "WorkloadWorker.ps1");
                return json.Deserialize<T>(StandardWorkloadProcess.Run(executable, worker, request, timeout));
            }

            var command = new StringBuilder("& ").Append(Literal(script)).Append(" -Action ").Append(operation);
            if (item != null)
                command.Append(" -Key ").Append(Literal(item.Key)).Append(" -Token ").Append(Literal(token));
            var start = new ProcessStartInfo(executable,
                "-NoLogo -NoProfile -NonInteractive -EncodedCommand "
                + Convert.ToBase64String(Encoding.Unicode.GetBytes(command.ToString())))
            {
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
            };
            using (var process = Process.Start(start))
            {
                var stdout = process.StandardOutput.ReadToEndAsync();
                var stderr = process.StandardError.ReadToEndAsync();
                if (!process.WaitForExit(timeout))
                {
                    // Let an in-progress provider request finish independently.
                    throw new TimeoutException("The provider has not confirmed an outcome. Refresh before trying again.");
                }
                if (process.ExitCode != 0)
                    throw new InvalidOperationException("The workload provider failed to return a result. Refresh and review its status.");
                return json.Deserialize<T>(stdout.GetAwaiter().GetResult());
            }
        }

        private static string Literal(string value)
        {
            return "'" + (value ?? "").Replace("'", "''") + "'";
        }
    }
}
