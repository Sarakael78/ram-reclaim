using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32.SafeHandles;

namespace RamReclaim
{
    internal sealed class BackgroundPanel : UserControl
    {
        private const string EndGuide = "Review every process marked for ending, including any hidden by the filter. The app rechecks them before ending them.";
        private readonly CloseProfile profile;
        private readonly KnowledgeStore knowledge;
        private readonly TextBox filter = new TextBox { Width = 173, AccessibleName = "Filter processes" };
        private readonly Button clearFilter = new Button { Text = "Clear filter", AutoSize = true };
        private readonly Button refresh = new Button { Text = "Refresh", AutoSize = true };
        private readonly CheckBox candidates = new CheckBox { Text = "Show end candidates", AutoSize = true,
            Margin = new Padding(8, 6, 0, 0),
            AccessibleDescription = "Show known optional processes that can be ended from this tab." };
        private readonly DataGridView grid = new DataGridView();
        private readonly KeepColumnSort keepSort;
        private readonly TextBox adviceDetails = new TextBox { ReadOnly = true, Multiline = true,
            Dock = DockStyle.Fill, ScrollBars = ScrollBars.Vertical, AccessibleName = "Selected process advice",
            BackColor = SystemColors.Window };
        private readonly GroupBox adviceBox = new GroupBox { Text = "Process advice", Dock = DockStyle.Fill,
            Padding = new Padding(6, 3, 6, 5) };
        private readonly Button searchWeb = new Button { Text = "Search web", AutoSize = true,
            AccessibleDescription = "Search for the selected process name in your browser." };
        private readonly Label status = new Label { AutoSize = true };
        private readonly Button keepShown = new Button { Text = "Keep all shown", AutoSize = true };
        private readonly Button clearShown = new Button { Text = "Clear Keep for shown", AutoSize = true };
        private readonly Button end = new Button { Text = "Review and end (0)", AutoSize = true };
        private readonly CheckBox technicalDetails = new CheckBox { Text = "Technical details", AutoSize = true,
            Margin = new Padding(8, 6, 0, 0) };
        private List<BackgroundProcess> inventory = new List<BackgroundProcess>();
        private string readError;
        private string saveError;
        private bool hasInventory;
        private bool rebuilding;
        private bool running;
        internal event EventHandler InventoryRefreshed;

        internal IEnumerable<string> UnidentifiedNames
        {
            get { return inventory.Where(item => !item.HasKnowledge && item.HasSearchName).Select(item => item.SearchName).ToArray(); }
        }

        internal BackgroundPanel(CloseProfile profile, KnowledgeStore knowledge = null)
        {
            this.profile = profile;
            this.knowledge = knowledge;
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(12),
                RowCount = 4, ColumnCount = 1 };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(layout);

            var search = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = false };
            var filterLabel = new Label { Text = "Filter", AutoSize = true, Margin = new Padding(0, 7, 4, 0) };
            search.Controls.Add(filterLabel);
            search.Controls.Add(filter);
            search.Controls.Add(clearFilter);
            search.Controls.Add(candidates);
            layout.Controls.Add(InventoryVisuals.RefreshToolbar(search, refresh), 0, 0);

            grid.Dock = DockStyle.Fill;
            grid.AllowUserToAddRows = false;
            grid.AllowUserToDeleteRows = false;
            grid.AllowUserToResizeRows = false;
            grid.RowHeadersVisible = false;
            grid.MultiSelect = false;
            grid.SelectionMode = DataGridViewSelectionMode.CellSelect;
            grid.BackgroundColor = SystemColors.Window;
            grid.AccessibleName = "Windows process inventory";
            grid.Columns.Add(new DataGridViewCheckBoxColumn { HeaderText = "Keep" });
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Process", ReadOnly = true });
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "PID",
                ValueType = typeof(int), ReadOnly = true });
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "RAM (MiB)",
                ValueType = typeof(long), ReadOnly = true });
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Action", ReadOnly = true });
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Advice", ReadOnly = true });
            InventoryVisuals.AlignValues(grid.Columns[2]);
            InventoryVisuals.AlignValues(grid.Columns[3]);
            keepSort = new KeepColumnSort(grid);
            adviceBox.Controls.Add(adviceDetails);
            layout.Controls.Add(new ResizablePane("Resize process list and advice", grid, adviceBox, 90), 0, 1);

            var actions = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill };
            actions.Controls.Add(end);
            actions.Controls.Add(keepShown);
            actions.Controls.Add(clearShown);
            actions.Controls.Add(searchWeb);
            actions.Controls.Add(technicalDetails);
            actions.Controls.Add(InventoryColumns.AddResetButton(grid, 58, 215, 65, 92, 200, 120));
            layout.Controls.Add(actions, 0, 2);
            layout.Controls.Add(status, 0, 3);

            var tips = new HelpTips(this);
            tips.Set(filterLabel, "Narrow the displayed list without changing saved Keep choices.");
            tips.Set(filter, "Filter by process name, ID, executable path, parent process or advice category.");
            tips.Set(clearFilter, "Remove the text filter and include processes that are not end candidates. Saved Keep choices remain in effect.");
            tips.Set(refresh, "Read the current Windows processes and their measured RAM use.");
            tips.Set(candidates, "Show known optional processes that can be ended from this tab.");
            tips.Set(grid, "Select a process for advice, or use Keep to choose which processes to review for ending.");
            tips.Columns(grid, "Clear Keep to include this process in an end review. Click the heading or press Ctrl+K to sort.",
                "Process executable name. Hover over a row's name to see its path when available.",
                "Process identifier for this running instance.",
                "Resident memory measured in MiB. The RAM reclaimed can differ.",
                "Shows what the app can do with this process and whether it is marked for review.",
                "Guidance on what the process does and what ending it may affect.");
            tips.Set(adviceBox, "Drag the divider above this panel to show more advice.");
            tips.Set(adviceDetails, "Read or copy what the process does, the effect of ending it and its RAM use.");
            tips.Set(end, EndGuide);
            tips.Set(keepShown, "Save Keep for eligible processes in the current filtered list.");
            tips.Set(clearShown, "Mark routine processes in the filtered list. Higher-impact processes must be marked individually.");
            tips.Set(searchWeb, "Look up the selected process name in your browser.");
            tips.Set(technicalDetails, "Show the file details, parent process and user knowledge source when available.");
            tips.Set(status, "Shows progress, filter notices and the outcome of process actions.");

            layout.SizeChanged += delegate { status.MaximumSize = new Size(Math.Max(250, layout.ClientSize.Width - 28), 0); };
            refresh.Click += delegate { RefreshInventory(); };
            filter.TextChanged += delegate { if (!running && !rebuilding) Display(); };
            candidates.CheckedChanged += delegate { if (!running && !rebuilding) Display(); };
            clearFilter.Click += delegate
            {
                rebuilding = true;
                try { filter.Clear(); candidates.Checked = false; }
                finally { rebuilding = false; }
                Display();
            };
            technicalDetails.CheckedChanged += delegate { ShowAdvice(); };
            grid.CurrentCellDirtyStateChanged += delegate
            {
                if (grid.IsCurrentCellDirty && grid.CurrentCell is DataGridViewCheckBoxCell)
                    grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
            };
            grid.CellBeginEdit += delegate(object sender, DataGridViewCellCancelEventArgs args) { args.Cancel = readError != null; };
            grid.CellValueChanged += KeepChanged;
            grid.CurrentCellChanged += delegate { if (!rebuilding) ShowAdvice(); };
            grid.SizeChanged += delegate
            {
                if (!Disposing && !IsDisposed && grid.IsHandleCreated)
                    grid.BeginInvoke((MethodInvoker)KeepCurrentRowVisible);
            };
            searchWeb.Click += delegate
            {
                var selected = SelectedProcess();
                if (selected == null || !selected.HasSearchName) return;
                try { InventoryWebSearch.Open(selected.SearchName, "Windows process"); }
                catch (Exception error) { status.Text = "Could not open the web search. " + error.Message; }
            };
            keepShown.Click += delegate { SetShown(true); };
            clearShown.Click += delegate { SetShown(false); };
            end.Click += ReviewAndEnd;
            UpdateButtons();
        }

        internal async void RefreshInventory()
        {
            if (running || IsDisposed || Disposing) return;
            SetBusy(true);
            status.Text = "Reading background processes…";
            try { await CaptureAndDisplayAsync(); }
            catch (Exception error) { DisplayError(error); }
            finally { if (!IsDisposed && !Disposing) SetBusy(false); }
        }

        private async Task CaptureAndDisplayAsync()
        {
            var snapshot = knowledge == null ? null : knowledge.Current;
            var rows = await Task.Run(() => BackgroundProcess.Capture(snapshot));
            if (IsDisposed || Disposing) return;
            if (knowledge != null && snapshot != knowledge.Current)
                foreach (var row in rows) row.ApplyKnowledge(knowledge.Current);
            inventory = rows;
            hasInventory = true;
            readError = null;
            Display();
            var refreshed = InventoryRefreshed;
            if (refreshed != null) refreshed(this, EventArgs.Empty);
        }

        private void SetBusy(bool value)
        {
            running = value;
            grid.Enabled = !value;
            filter.Enabled = !value;
            candidates.Enabled = !value;
            refresh.Enabled = !value;
            UpdateButtons();
        }

        private void DisplayError(Exception error)
        {
            if (IsDisposed || Disposing) return;
            readError = "Could not read background processes. Choose Refresh to try again. " + error.Message;
            status.Text = readError;
        }

        private bool IsFiltered { get { return filter.TextLength > 0 || candidates.Checked; } }

        private void KeepCurrentRowVisible()
        {
            if (IsDisposed || Disposing || !grid.Visible) return;
            var row = grid.CurrentRow;
            if (row == null || !row.Visible || grid.DisplayedRowCount(true) == 0) return;
            if (!row.Displayed || grid.GetRowDisplayRectangle(row.Index, true).Height < row.Height)
                grid.FirstDisplayedScrollingRowIndex = row.Index;
        }

        private void Display()
        {
            string query = filter.Text.Trim();
            var previouslySelected = SelectedProcess();
            DataGridViewRow selectedRow = null;
            rebuilding = true;
            grid.SuspendLayout();
            try
            {
                grid.Rows.Clear();
                foreach (var item in inventory)
                {
                    if (candidates.Checked && !item.IsEndCandidate) continue;
                    if (query.Length > 0 && !Matches(item.Name, query) && !Matches(item.Path, query)
                        && !Matches(item.Disposition, query) && !Matches(item.Id.ToString(), query)
                        && !Matches(item.AdviceCategory, query) && !Matches(item.Description, query)
                        && !Matches(item.ParentProcess, query))
                        continue;
                    bool keep = !Marked(item);
                    string action = item.CanEnd ? (keep ? "Keep running" : "End on review") : item.Disposition;
                    var row = grid.Rows[grid.Rows.Add(keep, item.Name, item.Id, item.ResidentMiB, action, item.AdviceCategory)];
                    row.Tag = item;
                    if (!item.CanEnd)
                    {
                        row.Cells[0] = new DataGridViewTextBoxCell { Value = "—", ValueType = typeof(string),
                            ToolTipText = item.Disposition };
                        row.Cells[0].ReadOnly = true;
                    }
                    else if (item.PreferenceKey == item.InstancePreferenceKey)
                        row.Cells[0].ToolTipText = "This saved choice applies while this process instance is running.";
                    else
                        row.Cells[0].ToolTipText = "This choice is saved for matching launches of this executable.";
                    row.Cells[1].ToolTipText = item.Path ?? item.Name;
                    row.Cells[2].ToolTipText = "Process ID: " + item.Id.ToString(CultureInfo.InvariantCulture);
                    row.Cells[3].ToolTipText = item.ResidentMiB.HasValue
                        ? item.ResidentMiB.Value.ToString("N0", CultureInfo.CurrentCulture) + " MiB resident RAM."
                        : "Windows did not report resident RAM for this process.";
                    row.Cells[4].ToolTipText = action;
                    row.Cells[5].ToolTipText = item.AdviceText;
                    if (previouslySelected != null && item.Identity != null && item.Identity.Equals(previouslySelected.Identity))
                        selectedRow = row;
                }
                keepSort.Apply();
                grid.ClearSelection();
                grid.CurrentCell = null;
                if (selectedRow != null) grid.CurrentCell = selectedRow.Cells[1];
            }
            finally
            {
                rebuilding = false;
                grid.ResumeLayout();
            }
            KeepCurrentRowVisible();
            UpdateButtons();
        }

        private BackgroundProcess SelectedProcess()
        {
            return grid.CurrentRow == null ? null : grid.CurrentRow.Tag as BackgroundProcess;
        }

        private void ShowAdvice()
        {
            var item = SelectedProcess();
            searchWeb.Enabled = !running && item != null && item.HasSearchName;
            if (item == null)
            {
                adviceBox.Text = "Process advice";
                adviceDetails.Text = "Select a process for advice. Show end candidates lists known optional processes to review if unused.";
                return;
            }

            adviceBox.Text = "Advice for " + item.Name.Replace("&", "&&");
            var details = new StringBuilder();
            string guidance = item.Guidance;
            if (guidance == null && !string.IsNullOrWhiteSpace(item.Description))
                details.Append("File description: ").AppendLine(item.Description);
            details.AppendLine(guidance ?? item.AdviceText).AppendLine();
            if (item.ResidentMiB.HasValue)
                details.Append("Process RAM: ").Append(item.ResidentMiB.Value.ToString("N0", CultureInfo.CurrentCulture)).Append(" MiB.");
            else
                details.Append("Process RAM unavailable.");
            if (item.CanEnd)
                details.AppendLine().Append(item.ManualEndOnly
                    ? "Can end this instance after review. Mark it individually. Prefer closing the app or using its normal controls first."
                    : "Can end after review.");
            else if (guidance != null)
                details.AppendLine().Append(item.EndRoute);

            if (technicalDetails.Checked)
            {
                string description = guidance == null ? null : item.Description;
                if (item.Advice != null && string.IsNullOrWhiteSpace(description) && !string.IsNullOrWhiteSpace(item.Path))
                    description = BackgroundProcess.ReadExecutableDescription(item.Path);
                string source = item.HasPersonalKnowledge ? item.PersonalKnowledge.Source : null;
                if (!string.IsNullOrWhiteSpace(description) || !string.IsNullOrWhiteSpace(item.ParentProcess)
                    || !string.IsNullOrWhiteSpace(item.Path) || !string.IsNullOrWhiteSpace(source))
                    details.AppendLine();
                if (!string.IsNullOrWhiteSpace(description))
                    details.AppendLine().Append("File description: ").Append(description);
                if (!string.IsNullOrWhiteSpace(item.ParentProcess))
                    details.AppendLine().Append("Parent process: ").Append(item.ParentProcess);
                if (!string.IsNullOrWhiteSpace(item.Path))
                    details.AppendLine().Append("File path: ").Append(item.Path);
                if (!string.IsNullOrWhiteSpace(source))
                    details.AppendLine().Append("User knowledge source: ").Append(source);
            }

            adviceDetails.Text = details.ToString();
        }

        private static bool Matches(string value, string query)
        {
            return value != null && value.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private void KeepChanged(object sender, DataGridViewCellEventArgs args)
        {
            if (rebuilding || running || readError != null || args.RowIndex < 0 || args.ColumnIndex != 0) return;
            var row = grid.Rows[args.RowIndex];
            var item = row.Tag as BackgroundProcess;
            if (item == null || !item.CanEnd) return;

            if (!(row.Cells[0].Value is bool)) return;
            SaveKeep(new[] { item }, (bool)row.Cells[0].Value);
        }

        private bool Marked(BackgroundProcess item)
        {
            return item.CanEnd && (profile.Closes(item.PreferenceKey) || profile.Closes(item.InstancePreferenceKey));
        }

        private void SaveKeep(IEnumerable<BackgroundProcess> items, bool keep)
        {
            try
            {
                var chosenKeys = new HashSet<string>(items.Select(item => item.PreferenceKey), StringComparer.Ordinal);
                var keys = keep
                    ? inventory.Where(item => item.CanEnd && chosenKeys.Contains(item.PreferenceKey))
                        .SelectMany(item => new[] { item.PreferenceKey, item.InstancePreferenceKey })
                    : chosenKeys;
                profile.SetClose(keys, !keep);
                saveError = null;
            }
            catch (Exception error) { saveError = "Could not save choices. " + error.Message; }

            rebuilding = true;
            try
            {
                foreach (DataGridViewRow row in grid.Rows)
                {
                    var item = (BackgroundProcess)row.Tag;
                    if (!item.CanEnd) continue;
                    bool marked = Marked(item);
                    row.Cells[0].Value = !marked;
                    row.Cells[4].Value = marked ? "End on review" : "Keep running";
                }
            }
            finally { rebuilding = false; }
            UpdateButtons();
        }

        private IEnumerable<BackgroundProcess> ShownEligible()
        {
            return grid.Rows.Cast<DataGridViewRow>().Select(row => (BackgroundProcess)row.Tag)
                .Where(item => item.CanEnd);
        }

        private IEnumerable<BackgroundProcess> PendingTargets()
        {
            return inventory.Where(Marked);
        }

        private void SetShown(bool keep)
        {
            if (running || readError != null) return;
            SaveKeep(ShownEligible().Where(item => keep || !item.ManualEndOnly), keep);
        }

        private void UpdateButtons()
        {
            var shown = ShownEligible().ToList();
            int count = PendingTargets().Count();
            int hidden = count - shown.Count(Marked);
            bool current = !running && readError == null;
            keepShown.Enabled = current && shown.Any(Marked);
            clearShown.Enabled = current && shown.Any(item => !item.ManualEndOnly && !Marked(item));
            end.Enabled = current && count > 0;
            end.Text = string.Format(CultureInfo.CurrentCulture, "Review and end ({0})", count);
            clearFilter.Enabled = !running && IsFiltered;
            end.AccessibleDescription = hidden > 0 ? EndGuide + " " +
                string.Format(CultureInfo.CurrentCulture, "{0} marked {1} hidden by the filter.", hidden, hidden == 1 ? "process is" : "processes are") : EndGuide;
            if (!running)
            {
                status.Text = readError ?? saveError ?? (!hasInventory ? "Reading background processes when this tab opens…" :
                    grid.Rows.Count == 0
                        ? IsFiltered ? "No processes match. Choose Clear filter to see all processes." : "No processes reported. Choose Refresh to try again."
                        : "Clear Keep to mark. Review before ending.");
                if (hidden > 0 && readError == null && hasInventory)
                    status.Text += string.Format(CultureInfo.CurrentCulture,
                        " Review includes {0} marked {1} hidden by the filter.", hidden, hidden == 1 ? "process" : "processes");
            }
            ShowAdvice();
        }

        private async void ReviewAndEnd(object sender, EventArgs args)
        {
            if (running || readError != null || IsDisposed || Disposing) return;
            SetBusy(true);
            status.Text = "Checking marked background processes…";
            string actionError = null;
            try
            {
                await CaptureAndDisplayAsync();
                if (IsDisposed || Disposing) return;
                var targets = PendingTargets().ToList();
                if (targets.Count == 0)
                {
                    actionError = "No marked processes are available to end.";
                    return;
                }
                string list = string.Join(Environment.NewLine + Environment.NewLine,
                    targets.Select(item => string.Format("{0} (PID {1})\r\n{2}\r\n{3}{4}",
                        item.Name, item.Id, item.Path, item.HasPersonalKnowledge ? "User knowledge: " : "", item.AdviceText)));
                string message = string.Format("End {0} marked background {1} immediately? Unsaved work, transfers, desktop controls or workloads can be interrupted.",
                    targets.Count, targets.Count == 1 ? "process" : "processes");
                if (!ShowDetails(this, "Review background processes", message, list, "End processes")) return;

                status.Text = "Rechecking each process and waiting for it to exit.";
                try { await EndConfirmedAsync(targets); }
                catch (Exception error) { actionError = "Could not complete the end request. " + error.Message; }
                if (!IsDisposed && !Disposing)
                {
                    status.Text = "Reading background processes…";
                    await CaptureAndDisplayAsync();
                }
            }
            catch (Exception error) { DisplayError(error); }
            finally
            {
                if (!IsDisposed && !Disposing)
                {
                    SetBusy(false);
                    if (actionError != null)
                        status.Text = readError == null ? actionError : actionError + " " + readError;
                }
            }
        }

        private async Task EndConfirmedAsync(IList<BackgroundProcess> targets)
        {
            var exited = new List<string>();
            string results = await Task.Run(() => string.Join(Environment.NewLine + Environment.NewLine,
                targets.Select(item =>
                {
                    bool ended;
                    string outcome = item.End(out ended);
                    if (ended) exited.Add(item.Path);
                    return string.Format("{0} (PID {1})\r\n{2}", item.Name, item.Id, outcome);
                })));
            if (IsDisposed || Disposing) return;
            try { profile.RememberDesktopExecutables(exited.Where(RegisteredDesktopApps.HasLauncher)); }
            catch (Exception error)
            {
                results += Environment.NewLine + Environment.NewLine
                    + "Could not save reopened app choices. " + error.Message;
            }
            ShowDetails(this, "Background process results", "Results for the confirmed processes.", results, null);
        }

        internal static bool ShowDetails(Control owner, string title, string message, string details, string action)
        {
            using (var dialog = new Form { Text = title, StartPosition = FormStartPosition.CenterParent,
                ClientSize = new Size(600, 340), MinimizeBox = false, MaximizeBox = false, ShowInTaskbar = false,
                MinimumSize = new Size(480, 280), Font = owner.Font, AutoScaleMode = AutoScaleMode.Dpi })
            {
                var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(12),
                    RowCount = 3, ColumnCount = 1 };
                layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
                layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                dialog.Controls.Add(layout);
                var summary = new Label { Text = message, AutoSize = true, Margin = new Padding(0, 0, 0, 8) };
                layout.SizeChanged += delegate
                {
                    summary.MaximumSize = new Size(Math.Max(1, layout.ClientSize.Width - layout.Padding.Horizontal), 0);
                };
                var information = new TextBox { Text = details, ReadOnly = true, Multiline = true, Dock = DockStyle.Fill,
                    Margin = Padding.Empty, ScrollBars = ScrollBars.Vertical,
                    AccessibleName = action == null ? "Detailed results" : "Targets and conditions for this action" };
                layout.Controls.Add(summary, 0, 0);
                layout.Controls.Add(information, 0, 1);
                var buttons = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft };
                var cancel = new Button { Text = action == null ? "Close" : "Cancel", AutoSize = true,
                    DialogResult = DialogResult.Cancel };
                var tips = new HelpTips(dialog);
                tips.Set(summary, action == null ? "Overview of the reported results." : "Summary of the action awaiting confirmation.");
                tips.Set(information, action == null ? "Read or copy the detailed results." : "Check the listed targets and any conditions before confirming.");
                tips.Set(cancel, action == null ? "Dismiss this report." : "Dismiss the review without applying the action.");
                buttons.Controls.Add(cancel);
                dialog.CancelButton = cancel;
                dialog.AcceptButton = cancel;
                if (action != null)
                {
                    var confirm = new Button { Text = action, AutoSize = true, DialogResult = DialogResult.OK };
                    tips.Set(confirm, "Confirm the action for the listed targets.");
                    buttons.Controls.Add(confirm);
                }
                layout.Controls.Add(buttons, 0, 2);
                var form = owner.FindForm() as ReclaimForm;
                (form == null ? new InventoryVisuals(InventoryVisuals.WindowsUsesDarkApps()) : form.Visuals).Apply(dialog);
                dialog.ActiveControl = cancel;
                return dialog.ShowDialog(owner) == DialogResult.OK;
            }
        }
    }

    internal sealed class BackgroundProcess
    {
        internal const uint Query = 0x1000;
        internal const uint Terminate = 0x0001;
        internal const uint Synchronize = 0x00100000;
        private const uint TokenQuery = 0x0008;
        private const uint SnapshotProcesses = 0x00000002;
        private const int NoMoreFiles = 18;
        private const int InsufficientBuffer = 122;
        internal const uint WaitObject0 = 0;
        private static readonly SecurityIdentifier CurrentUser;
        private static readonly int OwnId;
        private static readonly uint InteractiveSession;
        private static readonly string WindowsDirectory =
            Environment.GetFolderPath(Environment.SpecialFolder.Windows).TrimEnd('\\') + "\\";
        private static readonly HashSet<string> ProtectedImages = new HashSet<string>(new[]
        {
            "ApplicationFrameHost", "bash", "ChatGPT", "cmd", "conhost", "OpenConsole",
            "powershell", "pwsh", "RuntimeBroker", "ShellExperienceHost", "sihost", "StartMenuExperienceHost",
            "taskhostw", "WindowsTerminal", "wt"
        }, StringComparer.OrdinalIgnoreCase);
        private static readonly string[] ManagedPrefixes =
            { "codex", "strata", "Docker", "com.docker", "wsl", "lxss", "vmcompute", "vmms", "vmmem", "vmwp" };
        private static readonly HashSet<string> ProtectedHosts = new HashSet<string>(new[]
        {
            "ChatGPT", "bash", "cmd", "conhost", "OpenConsole", "powershell", "pwsh", "WindowsTerminal", "wt"
        }, StringComparer.OrdinalIgnoreCase);

        internal int Id;
        internal string Name;
        internal string Path;
        internal long? ResidentMiB;
        internal string Disposition;
        internal bool CanEnd;
        internal bool ManualEndOnly;
        internal string Description;
        internal string ParentProcess;
        internal ProcessAdvice Advice { get; private set; }
        internal KnowledgeEntry PersonalKnowledge { get; private set; }
        internal bool HasPersonalKnowledge { get { return PersonalKnowledge != null; } }
        internal bool HasKnowledge { get { return Advice != null || HasPersonalKnowledge; } }
        private long started;
        private int desktopRoot;
        private long desktopRootStarted;
        internal Tuple<int, long> Identity { get { return started == 0 ? null : Tuple.Create(Id, started); } }
        internal string PreferenceKey { get; private set; }
        internal string InstancePreferenceKey { get; private set; }

        internal bool IsEndCandidate { get { return CanEnd && !ManualEndOnly && Advice != null && Advice.IsCandidate; } }

        internal string AdviceCategory
        {
            get
            {
                if (CanEnd)
                {
                    if (Advice != null) return Advice.Category;
                    return HasPersonalKnowledge ? "User knowledge" : "Check purpose";
                }
                switch (Disposition)
                {
                    case "Close through Desktop apps": return "Use Desktop apps";
                    case "Shut down WSL in Workloads": return "Use Workloads";
                    case "Windows service or other session": return "View only";
                    case "Protected Windows process":
                    case "Protected app or workload helper":
                    case "RAM Reclaim": return "Keep running";
                    default: return "View only";
                }
            }
        }

        internal string AdviceText
        {
            get
            {
                if (CanEnd)
                    return Guidance ?? "Check which app or feature uses this process before ending it. Its effect is unconfirmed.";
                string guidance = Guidance;
                return string.IsNullOrEmpty(guidance) ? EndRoute : EndRoute + " " + guidance;
            }
        }

        internal string Guidance
        {
            get
            {
                if (Advice != null) return Advice.Guidance;
                return HasPersonalKnowledge ? PersonalKnowledge.Guidance : null;
            }
        }

        internal string EndRoute
        {
            get
            {
                switch (Disposition)
                {
                    case "Close through Desktop apps":
                        return "Use Desktop apps to close its window and review its related processes.";
                    case "Shut down WSL in Workloads":
                        return "Use Workloads to shut down WSL. This stops running Linux distributions and their tasks.";
                    case "Use Services for service hosts":
                        return "Manage Windows services through Services. Ending a shared host could bypass stop protection for other services.";
                    case "Protected Windows process":
                        return "Windows or its desktop features use this process.";
                    case "Protected app or workload helper":
                        return "An app or managed workload uses this process. Close or stop the owning app or workload when you are finished.";
                    case "RAM Reclaim": return "This process is the RAM Reclaim app.";
                    default: return Disposition + ".";
                }
            }
        }

        internal bool HasSearchName { get { return InventoryWebSearch.CanSearch(SearchName); } }

        internal string SearchName
        {
            get
            {
                string fileName = string.IsNullOrEmpty(Path) ? "" : System.IO.Path.GetFileName(Path);
                return string.Equals(fileName, Name + ".exe", StringComparison.OrdinalIgnoreCase) ? fileName : Name;
            }
        }

        static BackgroundProcess()
        {
            using (var identity = WindowsIdentity.GetCurrent()) CurrentUser = identity.User;
            using (var process = Process.GetCurrentProcess())
            {
                OwnId = process.Id;
                InteractiveSession = (uint)process.SessionId;
            }
        }

        internal void ApplyKnowledge(KnowledgeSnapshot knowledge)
        {
            if (Advice == null && knowledge != null
                && (Path != null || !string.Equals(Name, "Unknown", StringComparison.OrdinalIgnoreCase)))
                PersonalKnowledge = knowledge.FindProcess(Name);
        }

        internal static List<BackgroundProcess> Capture(KnowledgeSnapshot knowledge = null)
        {
            var processes = ProcessTree();
            var windows = VisibleOwners();
            var serviceHosts = ReadServiceHosts();
            var rows = new List<BackgroundProcess>();
            var verified = new Dictionary<int, BackgroundProcess>();
            var pinned = new List<SafeProcessHandle>();
            try
            {
                foreach (var process in Process.GetProcesses())
                using (process)
                {
                    var row = CaptureProcess(process, processes, windows, serviceHosts, pinned);
                    rows.Add(row);
                    if (row.CanEnd && !row.ManualEndOnly) verified.Add(row.Id, row);
                }
                ReadLaunchKeys(verified);
                var descriptions = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var row in rows)
                {
                    ProcessEntry entry;
                    int parentId = processes != null && processes.TryGetValue(row.Id, out entry) ? entry.ParentId : -1;
                    row.Advice = ProcessAdvice.For(row.Name, row.Path, row.Id, parentId);
                    row.ApplyKnowledge(knowledge);
                    string path = row.Path;
                    if (row.Advice == null && !string.IsNullOrEmpty(path))
                    {
                        string description;
                        if (!descriptions.TryGetValue(path, out description))
                            descriptions[path] = description = ReadExecutableDescription(path);
                        row.Description = description;
                    }
                    if (row.CanEnd) row.ParentProcess = row.ReadParentProcess(processes);
                }
            }
            finally
            {
                foreach (var handle in pinned) handle.Dispose();
            }
            return rows.OrderByDescending(row => row.ResidentMiB).ThenBy(row => row.Name).ToList();
        }

        internal static string ReadExecutableDescription(string path)
        {
            try
            {
                string root = System.IO.Path.GetPathRoot(path);
                if (root == null || root.Length != 3 || root[1] != ':' || new DriveInfo(root).DriveType != DriveType.Fixed)
                    return null;
                var details = FileVersionInfo.GetVersionInfo(path);
                return string.IsNullOrWhiteSpace(details.FileDescription) ? details.ProductName : details.FileDescription;
            }
            catch (ArgumentException) { return null; }
            catch (IOException) { return null; }
            catch (Win32Exception) { return null; }
            catch (UnauthorizedAccessException) { return null; }
            catch (System.Security.SecurityException) { return null; }
        }

        private string ReadParentProcess(Dictionary<int, ProcessEntry> processes)
        {
            ProcessEntry child;
            if (processes == null || started <= 0 || !processes.TryGetValue(Id, out child)) return null;
            string ownExecutable = System.IO.Path.GetFileName(Path);
            long childStarted = started;
            var seen = new HashSet<int> { Id };
            while (child.ParentId > 0 && seen.Add(child.ParentId))
            {
                ProcessEntry parent;
                if (!processes.TryGetValue(child.ParentId, out parent)) return null;
                using (var handle = OpenProcess(Query, false, parent.ProcessId))
                {
                    long parentStarted;
                    if (handle.IsInvalid || !StartTime(handle, out parentStarted) || parentStarted >= childStarted) return null;
                    string image = ImagePath(handle);
                    if (image == null) return null;
                    string parentExecutable = System.IO.Path.GetFileName(image);
                    if (!string.Equals(ownExecutable, parentExecutable, StringComparison.OrdinalIgnoreCase)) return parentExecutable;
                    childStarted = parentStarted;
                }
                child = parent;
            }
            return null;
        }

        private static BackgroundProcess CaptureProcess(Process process, Dictionary<int, ProcessEntry> processes,
            HashSet<int> windows, HashSet<int> serviceHosts, List<SafeProcessHandle> pinned)
        {
            var row = new BackgroundProcess { Id = process.Id, Disposition = "Access restricted" };
            try
            {
                try { row.Name = process.ProcessName; }
                catch (Win32Exception) { }
                catch (InvalidOperationException) { }
                try { row.ResidentMiB = (long)Math.Round(process.WorkingSet64 / 1048576.0); }
                catch (Win32Exception) { }
                catch (InvalidOperationException) { }
                var handle = OpenProcess(Query | Terminate | Synchronize, false, row.Id);
                if (handle.IsInvalid)
                {
                    handle.Dispose();
                    using (var query = OpenProcess(Query, false, row.Id)) row.Path = ImagePath(query);
                    row.Disposition = "Windows denied end access";
                    if (row.Name == null) row.Name = row.Path == null ? "Unknown" : System.IO.Path.GetFileNameWithoutExtension(row.Path);
                    return row;
                }
                try
                {
                    row.Path = ImagePath(handle);
                    if (row.Name == null && row.Path != null) row.Name = System.IO.Path.GetFileNameWithoutExtension(row.Path);
                    row.Disposition = EndRestriction(handle, row.Id, row.Path, serviceHosts);
                    if (row.Disposition == null)
                        row.ManualEndOnly = RoutineRestriction(handle, row.Id, row.Path, processes, windows) != null;
                    long start;
                    if (!handle.IsInvalid && StartTime(handle, out start)) row.started = start;
                    if (row.Disposition == null && row.started <= 0) row.Disposition = "Identity unavailable";
                    if (row.Disposition == null)
                    {
                        row.Disposition = "Preference identity unavailable";
                        row.InstancePreferenceKey = row.BuildInstanceKey();
                        row.PreferenceKey = row.InstancePreferenceKey;
                        // Keep the verified same-user process object open until WMI returns its launch details.
                        if (!row.ManualEndOnly)
                        {
                            pinned.Add(handle);
                            handle = null;
                        }
                        row.CanEnd = true;
                        row.Disposition = row.ManualEndOnly ? "Mark individually" : "Can end process";
                    }
                }
                finally { if (handle != null) handle.Dispose(); }
            }
            catch (Win32Exception) { }
            catch (InvalidOperationException) { }
            catch (System.Security.Cryptography.CryptographicException) { }
            if (row.Name == null) row.Name = "Unknown";
            return row;
        }

        private static void ReadLaunchKeys(Dictionary<int, BackgroundProcess> verified)
        {
            const int batchSize = 64;
            var ids = verified.Keys.ToArray();
            for (int offset = 0; offset < ids.Length; offset += batchSize)
            {
                string where = string.Join(" OR ", ids.Skip(offset).Take(batchSize).Select(id =>
                    "ProcessId = " + id.ToString(CultureInfo.InvariantCulture)));
                string query = "SELECT ProcessId, CreationDate, CommandLine FROM Win32_Process WHERE SessionId = "
                    + InteractiveSession.ToString(CultureInfo.InvariantCulture) + " AND (" + where + ")";
                try
                {
                    var options = new System.Management.EnumerationOptions { ReturnImmediately = true,
                        Rewindable = false, BlockSize = 32, Timeout = TimeSpan.FromMilliseconds(650) };
                    using (var search = new System.Management.ManagementObjectSearcher(@"root\CIMV2", query, options))
                    using (var matches = search.Get())
                    {
                        foreach (System.Management.ManagementBaseObject match in matches)
                        using (match)
                        {
                            var id = match["ProcessId"] as uint?;
                            BackgroundProcess row;
                            if (!id.HasValue || id.Value > int.MaxValue
                                || !verified.TryGetValue((int)id.Value, out row)
                                || !row.MatchesCreationTime(match["CreationDate"] as string)) continue;

                            string commandLine = match["CommandLine"] as string;
                            if (!string.IsNullOrWhiteSpace(commandLine))
                                row.PreferenceKey = HashPreference("launch", CurrentUser.Value, row.Path, commandLine);
                        }
                    }
                }
                catch (System.Management.ManagementException) { return; }
                catch (COMException) { return; }
                catch (UnauthorizedAccessException) { return; }
                catch (System.Security.SecurityException) { return; }
                catch (System.Security.Cryptography.CryptographicException) { return; }
            }
        }

        private bool MatchesCreationTime(string creationDate)
        {
            if (string.IsNullOrWhiteSpace(creationDate)) return false;
            try
            {
                long wmiCreation = System.Management.ManagementDateTimeConverter.ToDateTime(creationDate)
                    .ToUniversalTime().ToFileTimeUtc();
                // WMI creation timestamps have microsecond precision. FILETIME has 100 ns precision.
                return wmiCreation / 10 == started / 10;
            }
            catch (ArgumentException) { return false; }
            catch (FormatException) { return false; }
        }

        private string BuildInstanceKey()
        {
            return HashPreference("instance", CurrentUser.Value, Path, Id.ToString(CultureInfo.InvariantCulture),
                started.ToString(CultureInfo.InvariantCulture));
        }

        private static string HashPreference(string kind, params string[] parts)
        {
            using (var hash = System.Security.Cryptography.SHA256.Create())
            using (var stream = new System.Security.Cryptography.CryptoStream(Stream.Null, hash,
                System.Security.Cryptography.CryptoStreamMode.Write))
            using (var writer = new BinaryWriter(stream, Encoding.UTF8, true))
            {
                writer.Write(kind);
                foreach (string part in parts)
                {
                    writer.Write(part.Length);
                    foreach (char value in part) writer.Write((ushort)value);
                }
                writer.Flush();
                stream.FlushFinalBlock();
                return "background:" + kind + ":" + BitConverter.ToString(hash.Hash).Replace("-", "").ToLowerInvariant();
            }
        }

        internal static Dictionary<DesktopApp, List<BackgroundProcess>> PlanDesktopCleanup(IList<DesktopApp> apps)
        {
            var result = apps.ToDictionary(app => app, app => new List<BackgroundProcess>());
            var processes = ProcessTree();
            var visible = VisibleOwners();
            if (processes == null || visible == null) return result;

            var roots = new Dictionary<int, Tuple<DesktopApp, AppWindow>>();
            foreach (var app in apps)
                foreach (var window in app.Windows)
                    if (window.Started != DateTime.MinValue && string.Equals(app.Path, window.Path, StringComparison.OrdinalIgnoreCase))
                        roots[window.ProcessId] = Tuple.Create(app, window);

            // Confirmed app windows are expected at plan time. Other windows still protect their processes.
            visible.ExceptWith(roots.Keys);
            var starts = new Dictionary<int, long>();
            foreach (var entry in processes.Values)
            {
                Tuple<DesktopApp, AppWindow> root;
                var chain = new List<int>();
                int id = entry.ProcessId;
                ProcessEntry current;
                while (!roots.TryGetValue(id, out root) && processes.TryGetValue(id, out current)
                    && !visible.Contains(id) && !chain.Contains(id))
                {
                    chain.Add(id);
                    id = current.ParentId;
                }
                if (root == null) continue;
                chain.Add(id);
                if (!VerifiedChain(chain, root.Item2.Started.ToFileTimeUtc(), starts)) continue;

                using (var handle = OpenProcess(Query, false, entry.ProcessId))
                {
                    long start;
                    if (handle.IsInvalid || !StartTime(handle, out start) || start != starts[entry.ProcessId]) continue;
                    string path = ImagePath(handle);
                    int ownerId = root.Item2.ProcessId;
                    if (RoutineRestriction(handle, entry.ProcessId, path, processes, visible, ownerId) != null
                        || HasVisibleDescendant(entry.ProcessId, processes, visible)) continue;

                    result[root.Item1].Add(new BackgroundProcess { Id = entry.ProcessId, Path = path,
                        Name = System.IO.Path.GetFileNameWithoutExtension(path), started = start, CanEnd = true,
                        desktopRoot = ownerId, desktopRootStarted = root.Item2.Started.ToFileTimeUtc() });
                }
            }

            // End established helpers before an app's own windowless parent process.
            foreach (var list in result.Values) list.Sort((left, right) => right.started.CompareTo(left.started));
            return result;
        }

        private static bool VerifiedChain(List<int> chain, long expectedRoot, Dictionary<int, long> starts)
        {
            long earlier = long.MaxValue;
            foreach (int id in chain)
            {
                long start;
                if (!starts.TryGetValue(id, out start))
                {
                    using (var handle = OpenProcess(Query, false, id))
                        if (handle.IsInvalid || !StartTime(handle, out start)) start = 0;
                    starts.Add(id, start);
                }
                if (start == 0 || start > earlier) return false;
                earlier = start;
            }
            return earlier == expectedRoot;
        }

        private static bool HasVisibleDescendant(int processId, Dictionary<int, ProcessEntry> processes, HashSet<int> visible)
        {
            foreach (int owner in visible)
            {
                var visited = new HashSet<int>();
                int id = owner;
                ProcessEntry entry;
                while (visited.Add(id) && processes.TryGetValue(id, out entry))
                {
                    if (entry.ParentId == processId) return true;
                    id = entry.ParentId;
                }
            }
            return false;
        }

        internal string End(out bool ended) { return End(false, out ended); }

        internal string EndAfterDesktopClose()
        {
            bool ended;
            return End(true, out ended);
        }

        private string End(bool desktopCleanup, out bool ended)
        {
            ended = false;
            if (!CanEnd) return "Ending is unavailable: " + Disposition + ".";

            try
            {
                using (var handle = OpenProcess(Query | Terminate | Synchronize, false, Id))
                {
                    if (handle.IsInvalid)
                        return Marshal.GetLastWin32Error() == 87 ? "Already exited." :
                            "Could not open the confirmed process. It may have exited or require additional access.";
                    string image = ImagePath(handle);
                    long currentStart;
                    if (!string.Equals(image, Path, StringComparison.OrdinalIgnoreCase)
                        || !StartTime(handle, out currentStart) || currentStart != started)
                        return "The process changed after selection. Refresh and review it again.";

                    if (WaitForSingleObject(handle, 0) == WaitObject0) return "Already exited.";
                    string restriction = EndRestriction(handle, Id, image, ReadServiceHosts());
                    if (restriction != null) return "Process kept running. " + restriction + ".";
                    if (desktopCleanup)
                    {
                        var processes = ProcessTree();
                        var visible = VisibleOwners();
                        int boundary = 0;
                        using (var root = OpenProcess(Query, false, desktopRoot))
                        {
                            long rootStart;
                            if (!root.IsInvalid && StartTime(root, out rootStart) && rootStart == desktopRootStarted)
                                boundary = desktopRoot;
                        }
                        restriction = RoutineRestriction(handle, Id, image, processes, visible, boundary);
                        if (restriction != null) return "Process kept running. " + restriction + ".";
                        if (HasVisibleDescendant(Id, processes, visible))
                            return "Process kept running because another window depends on it.";
                    }

                    if (!desktopCleanup && !ManualEndOnly
                        && RoutineRestriction(handle, Id, image, ProcessTree(), VisibleOwners()) != null)
                        return "The process now needs individual review. Refresh and mark it again.";

                    if (!TerminateProcess(handle, 1))
                        return "Windows declined the end request: " + new Win32Exception(Marshal.GetLastWin32Error()).Message;
                    if (WaitForSingleObject(handle, 3000) != WaitObject0)
                        return "End requested. Windows has yet to confirm the process exited.";

                    ended = true;
                    return Name + " (PID " + Id.ToString(CultureInfo.InvariantCulture) + ") ended.";
                }
            }
            catch (Win32Exception error) { return "Process could not be ended. " + error.Message; }
            catch (UnauthorizedAccessException) { return "Access restricted. The process was kept running."; }
        }

        internal static HashSet<int> ReadServiceHosts()
        {
            try { return LocalService.ReadServiceHostIds(); }
            catch (Win32Exception) { return null; }
            catch (InvalidOperationException) { return null; }
        }

        internal static bool InCurrentDesktop(uint session, uint currentSession, bool sameAccount)
        {
            return session != 0 && session == currentSession && sameAccount;
        }

        internal static string EndRestriction(SafeProcessHandle handle, int id, string path, HashSet<int> serviceHosts)
        {
            if (id == OwnId) return "RAM Reclaim";
            bool critical;
            if (!IsProcessCritical(handle, out critical)) return "Critical status unavailable";
            if (critical) return "Critical Windows process";
            uint session;
            if (!ProcessIdToSessionId(id, out session)) return "Session unavailable";
            if (session == 0 || (serviceHosts != null && serviceHosts.Contains(id))) return "Use Services for service hosts";
            if (serviceHosts == null) return "Service host check unavailable";
            if (!InCurrentDesktop(session, InteractiveSession, OwnedByCurrentUser(handle)))
                return "Other account, other session or access restricted";
            if (string.IsNullOrEmpty(path)) return "Executable path unavailable";
            return null;
        }

        private static string RoutineRestriction(SafeProcessHandle handle, int id, string path,
            Dictionary<int, ProcessEntry> processes, HashSet<int> windows, int desktopBoundary = 0)
        {
            if (id == OwnId) return "RAM Reclaim";
            uint session;
            if (!ProcessIdToSessionId(id, out session) || session == 0 || session != InteractiveSession)
                return "Windows service or other session";
            if (string.IsNullOrEmpty(path)) return "Executable path unavailable";
            if (path.StartsWith(WindowsDirectory, StringComparison.OrdinalIgnoreCase))
                return "Protected Windows process";
            if (processes == null || windows == null) return "Process safety check unavailable";

            int shellId;
            var shell = GetShellWindow();
            if (shell == IntPtr.Zero || GetWindowThreadProcessId(shell, out shellId) == 0) shellId = 0;
            int ancestor = id;
            var visited = new HashSet<int>();
            ProcessEntry entry;
            if (!processes.ContainsKey(id)) return "Process identity unavailable";
            while (visited.Add(ancestor) && processes.TryGetValue(ancestor, out entry))
            {
                string name = System.IO.Path.GetFileNameWithoutExtension(entry.Executable);
                if (IsManaged(name) || (ancestor == id && ProtectedImages.Contains(name))
                    || (ancestor != id && ProtectedHosts.Contains(name)))
                    return "Protected app or workload helper";
                // The desktop shell launches ordinary apps; its own window doesn't make its descendants windowed.
                if (windows.Contains(ancestor) && (ancestor == id || ancestor != shellId))
                    return "Close through Desktop apps";
                if (ancestor == desktopBoundary) break;
                ancestor = entry.ParentId;
            }

            if (path.IndexOf(@"\Strata\", StringComparison.OrdinalIgnoreCase) >= 0
                || path.IndexOf(@"\Docker\", StringComparison.OrdinalIgnoreCase) >= 0
                || path.IndexOf(@"\Codex\", StringComparison.OrdinalIgnoreCase) >= 0)
                return "Protected app or workload helper";
            if (handle.IsInvalid || !OwnedByCurrentUser(handle)) return "Other account or access restricted";

            bool critical;
            return !IsProcessCritical(handle, out critical) || critical ? "Critical or access restricted" : null;
        }

        private static bool IsManaged(string name)
        {
            return name != null && ManagedPrefixes.Any(prefix => name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
        }

        private static Dictionary<int, ProcessEntry> ProcessTree()
        {
            using (var snapshot = CreateToolhelp32Snapshot(SnapshotProcesses, 0))
            {
                if (snapshot.IsInvalid) return null;
                var result = new Dictionary<int, ProcessEntry>();
                var entry = new ProcessEntry { Size = (uint)Marshal.SizeOf(typeof(ProcessEntry)) };
                if (!Process32First(snapshot, ref entry)) return null;
                do { result[entry.ProcessId] = entry; }
                while (Process32Next(snapshot, ref entry));
                return Marshal.GetLastWin32Error() == NoMoreFiles ? result : null;
            }
        }

        [DllImport("user32.dll")]
        private static extern IntPtr GetShellWindow();

        private static HashSet<int> VisibleOwners()
        {
            var owners = new HashSet<int>();
            bool completed = EnumWindows(delegate(IntPtr window, IntPtr unused)
            {
                if (IsWindowVisible(window))
                {
                    int id;
                    if (GetWindowThreadProcessId(window, out id) != 0) owners.Add(id);
                }
                return true;
            }, IntPtr.Zero);
            return completed ? owners : null;
        }

        internal static string ImagePath(SafeProcessHandle handle)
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

        private static bool StartTime(SafeProcessHandle handle, out long creationTime)
        {
            long exitTime, kernelTime, userTime;
            return GetProcessTimes(handle, out creationTime, out exitTime, out kernelTime, out userTime);
        }

        internal static bool OwnedByCurrentUser(SafeProcessHandle handle)
        {
            SafeAccessTokenHandle token;
            if (!OpenProcessToken(handle, TokenQuery, out token)) return false;
            using (token)
            using (var identity = new WindowsIdentity(token.DangerousGetHandle()))
                return CurrentUser != null && CurrentUser.Equals(identity.User);
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct ProcessEntry
        {
            internal uint Size;
            internal uint Usage;
            internal int ProcessId;
            internal UIntPtr DefaultHeap;
            internal uint ModuleId;
            internal uint Threads;
            internal int ParentId;
            internal int Priority;
            internal uint Flags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
            internal string Executable;
        }

        private delegate bool WindowCallback(IntPtr window, IntPtr parameter);
        [DllImport("user32.dll")] private static extern bool EnumWindows(WindowCallback callback, IntPtr parameter);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out int id);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern SafeFileHandle CreateToolhelp32Snapshot(uint flags, uint processId);
        [DllImport("kernel32.dll", EntryPoint = "Process32FirstW", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool Process32First(SafeFileHandle snapshot, ref ProcessEntry entry);
        [DllImport("kernel32.dll", EntryPoint = "Process32NextW", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool Process32Next(SafeFileHandle snapshot, ref ProcessEntry entry);
        [DllImport("kernel32.dll", SetLastError = true)]
        internal static extern SafeProcessHandle OpenProcess(uint access, bool inherit, int processId);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool QueryFullProcessImageName(SafeProcessHandle process, uint flags,
            StringBuilder filename, ref int size);
        [DllImport("kernel32.dll", SetLastError = true)]
        internal static extern bool ProcessIdToSessionId(int processId, out uint sessionId);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetProcessTimes(SafeProcessHandle process, out long creationTime,
            out long exitTime, out long kernelTime, out long userTime);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool IsProcessCritical(SafeProcessHandle process, out bool critical);
        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool OpenProcessToken(SafeProcessHandle process, uint access, out SafeAccessTokenHandle token);
        [DllImport("kernel32.dll", SetLastError = true)]
        internal static extern bool TerminateProcess(SafeProcessHandle process, uint exitCode);
        [DllImport("kernel32.dll", SetLastError = true)]
        internal static extern uint WaitForSingleObject(SafeProcessHandle handle, uint milliseconds);
    }
}
