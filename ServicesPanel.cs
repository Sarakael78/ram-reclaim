using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32.SafeHandles;

namespace RamReclaim
{
    internal sealed class ServicesPanel : UserControl
    {
        private readonly CloseProfile profile;
        private readonly KnowledgeStore knowledge;
        private readonly DataGridView grid = new DataGridView();
        private readonly KeepColumnSort keepSort;
        private readonly TextBox search = new TextBox { Width = 173, AccessibleName = "Filter services" };
        private readonly Button clearFilter = new Button { Text = "Clear filter", AutoSize = true };
        private readonly CheckBox candidates = new CheckBox { Text = "Show stop candidates", AutoSize = true,
            Margin = new Padding(8, 6, 0, 0),
            AccessibleDescription = "Show running services with optional features and no active dependant services reported by Windows." };
        private readonly Label status = new Label { AutoSize = true };
        private readonly TextBox adviceDetails = new TextBox { ReadOnly = true, Multiline = true,
            Dock = DockStyle.Fill, ScrollBars = ScrollBars.Vertical, AccessibleName = "Selected service advice",
            BackColor = SystemColors.Window };
        private readonly GroupBox adviceBox = new GroupBox { Text = "Service advice", Dock = DockStyle.Fill,
            Padding = new Padding(6, 3, 6, 5) };
        private readonly Button refresh = new Button { AutoSize = true, Text = "Refresh" };
        private readonly Button review = new Button { AutoSize = true, Text = "Review and stop (0)" };
        private readonly Button start = new Button { AutoSize = true, Text = "Review and start" };
        private readonly Button searchWeb = new Button { AutoSize = true, Text = "Search web",
            AccessibleDescription = "Search for the selected service name in your browser." };
        private readonly CheckBox technicalDetails = new CheckBox { Text = "Technical details", AutoSize = true,
            Margin = new Padding(8, 6, 0, 0) };
        private List<LocalService> inventory = new List<LocalService>();
        private string readError;
        private bool busy;
        private bool rebuilding;
        internal event EventHandler InventoryRefreshed;

        internal IEnumerable<string> UnidentifiedNames
        {
            get { return inventory.Where(service => !service.HasKnowledge).Select(service => service.WebSearchName)
                    .Where(InventoryWebSearch.CanSearch).ToArray(); }
        }

        internal ServicesPanel(CloseProfile profile, KnowledgeStore knowledge = null)
        {
            this.profile = profile;
            this.knowledge = knowledge;
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(10),
                ColumnCount = 1, RowCount = 4 };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(layout);

            var filterRow = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = false };
            var filterLabel = new Label { AutoSize = true, Text = "Filter", Margin = new Padding(0, 7, 4, 0) };
            filterRow.Controls.Add(filterLabel);
            filterRow.Controls.Add(search);
            filterRow.Controls.Add(clearFilter);
            filterRow.Controls.Add(candidates);
            layout.Controls.Add(InventoryVisuals.RefreshToolbar(filterRow, refresh), 0, 0);

            grid.Dock = DockStyle.Fill;
            grid.AccessibleName = "Windows services";
            grid.BackgroundColor = SystemColors.Window;
            grid.AllowUserToAddRows = false;
            grid.AllowUserToDeleteRows = false;
            grid.AllowUserToResizeRows = false;
            grid.RowHeadersVisible = false;
            grid.MultiSelect = false;
            grid.Columns.Add(new DataGridViewCheckBoxColumn { HeaderText = "Keep" });
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Service", ReadOnly = true });
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "State", ReadOnly = true });
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Stop access", ReadOnly = true });
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Advice", ReadOnly = true });
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "RAM (MiB)", ReadOnly = true,
                ValueType = typeof(double), DefaultCellStyle = new DataGridViewCellStyle { Format = "N1" } });
            InventoryVisuals.AlignValues(grid.Columns[5]);
            keepSort = new KeepColumnSort(grid);
            grid.CurrentCellDirtyStateChanged += delegate
            {
                if (grid.IsCurrentCellDirty) grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
            };
            grid.CellValueChanged += SaveKeep;
            grid.CellFormatting += delegate(object sender, DataGridViewCellFormattingEventArgs args)
            {
                if (args.ColumnIndex != 5 || args.RowIndex < 0) return;
                var service = grid.Rows[args.RowIndex].Tag as LocalService;
                if (service == null || !service.HostRamMiB.HasValue) return;
                args.Value = service.HostRamMiB.Value.ToString("N1") + (service.HostServiceCount > 1 ? " (shared)" : "");
                args.FormattingApplied = true;
            };
            grid.CellBeginEdit += delegate(object sender, DataGridViewCellCancelEventArgs args) { args.Cancel = readError != null; };
            grid.CurrentCellChanged += delegate { if (!rebuilding) UpdateButtons(); };
            grid.SizeChanged += delegate
            {
                if (!Disposing && !IsDisposed && grid.IsHandleCreated)
                    grid.BeginInvoke((MethodInvoker)KeepCurrentRowVisible);
            };
            adviceBox.Controls.Add(adviceDetails);
            layout.Controls.Add(new ResizablePane("Resize service list and advice", grid, adviceBox, 90), 0, 1);

            var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
            actions.Controls.Add(review);
            actions.Controls.Add(start);
            actions.Controls.Add(searchWeb);
            actions.Controls.Add(technicalDetails);
            actions.Controls.Add(InventoryColumns.AddResetButton(grid, 58, 285, 105, 125, 115, 95));
            layout.Controls.Add(actions, 0, 2);
            layout.Controls.Add(status, 0, 3);
            layout.SizeChanged += delegate { status.MaximumSize = new Size(Math.Max(250, layout.ClientSize.Width - 25), 0); };
            status.Text = "Reading Windows services when this tab opens…";

            var tips = new HelpTips(this);
            tips.Set(filterLabel, "Narrow the displayed list without changing saved Keep choices.");
            tips.Set(search, "Filter by service name, state, stop availability or advice category.");
            tips.Set(clearFilter, "Remove the text filter and include services that are not stop candidates. Saved Keep choices remain in effect.");
            tips.Set(refresh, "Read the current service states, stop availability and host RAM from Windows.");
            tips.Set(candidates, "Show running services with optional features and no active dependant services reported by Windows.");
            tips.Set(grid, "Select a row to read its advice, or use Keep to choose which services to review for stopping.");
            tips.Columns(grid, "Clear Keep to include this service in a stop review when Windows permits it. Click the heading or press Ctrl+K to sort.",
                "Windows display name and internal service name in brackets.",
                "Current service state. Select the row to check whether it can start.",
                "Whether Windows currently allows the service to be marked or stopped.",
                "Guidance on the service purpose and when it may be optional.",
                "Resident RAM used by the host process in MiB. Shared values apply to the whole host.");
            tips.Set(adviceBox, "Drag the divider above this panel to show more advice.");
            tips.Set(adviceDetails, "Read or copy what the service does, its host RAM and the other services that use it.");
            tips.Set(review, "Check marked running services and their dependants. Review can include services hidden by the filter.");
            tips.Set(start, "Review starting the selected stopped service. Windows may also start required services.");
            tips.Set(searchWeb, "Look up the selected service name in your browser.");
            tips.Set(technicalDetails, "Show the installed Windows description and user knowledge source when available.");
            tips.Set(status, "Shows progress, filter notices and results from Windows.");

            search.TextChanged += delegate { if (!busy && !rebuilding) Display(); };
            candidates.CheckedChanged += delegate { if (!busy && !rebuilding) Display(); };
            clearFilter.Click += delegate
            {
                rebuilding = true;
                try { search.Clear(); candidates.Checked = false; }
                finally { rebuilding = false; }
                Display();
            };
            technicalDetails.CheckedChanged += delegate { ShowAdvice(SelectedService()); };
            refresh.Click += delegate { RefreshInventory(); };
            review.Click += ReviewAndStop;
            start.Click += ReviewAndStart;
            searchWeb.Click += SearchSelectedService;
            UpdateButtons();
        }

        internal async void RefreshInventory()
        {
            if (busy || IsDisposed || Disposing) return;
            SetBusy(true);
            status.Text = "Reading Windows services…";
            try { await CaptureAndDisplayAsync(); }
            catch (Exception error) { DisplayError(error); }
            finally { if (!IsDisposed && !Disposing) SetBusy(false); }
        }

        private async Task CaptureAndDisplayAsync()
        {
            var snapshot = knowledge == null ? null : knowledge.Current;
            var rows = await Task.Run(() => LocalService.Capture(snapshot));
            if (IsDisposed || Disposing) return;
            if (knowledge != null && snapshot != knowledge.Current)
                foreach (var row in rows) row.ApplyKnowledge(knowledge.Current);
            inventory = rows;
            readError = null;
            Display();
            var refreshed = InventoryRefreshed;
            if (refreshed != null) refreshed(this, EventArgs.Empty);
        }

        private void SetBusy(bool value)
        {
            busy = value;
            grid.Enabled = !value;
            search.Enabled = !value;
            candidates.Enabled = !value;
            refresh.Enabled = !value;
            UpdateButtons();
        }

        private void UpdateButtons()
        {
            int count = inventory.Count(IsMarkedForStop);
            bool current = !busy && readError == null;
            review.Enabled = current && count > 0;
            review.Text = string.Format(CultureInfo.CurrentCulture, "Review and stop ({0})", count);
            clearFilter.Enabled = !busy && IsFiltered;
            var selected = SelectedService();
            start.Enabled = current && selected != null && selected.CanStart;
            start.AccessibleDescription = selected == null ? "Select a stopped service." : selected.StartAvailability;
            searchWeb.Enabled = !busy && selected != null && InventoryWebSearch.CanSearch(selected.WebSearchName);
            ShowAdvice(selected);
        }

        private void ShowAdvice(LocalService selected)
        {
            if (selected == null)
            {
                adviceBox.Text = "Service advice";
                adviceDetails.Text = "Select a service for advice. Show stop candidates lists running services to review if you don't use their features.";
                return;
            }

            adviceBox.Text = "Advice for " + (selected.DisplayName ?? selected.Name).Replace("&", "&&");
            bool known = selected.HasPersonalKnowledge || ServiceAdvice.For(selected.WebSearchName) != null;
            bool hasDescription = !string.IsNullOrWhiteSpace(selected.Description);
            var details = new StringBuilder();
            if (!known && hasDescription)
                details.Append("Windows description: ").AppendLine(selected.Description);
            details.AppendLine(selected.AdviceText).AppendLine().AppendLine(selected.HostRamText);
            details.Append(selected.CanStop ? "Can stop after review." : selected.Availability);
            if (selected.ActiveDependants != null && selected.ActiveDependants.Length > 0)
                details.AppendLine().Append("Services that depend on this one: ").Append(string.Join(", ", selected.ActiveDependants));
            if (technicalDetails.Checked)
            {
                string source = selected.HasPersonalKnowledge ? selected.PersonalKnowledge.Source : null;
                bool showDescription = known && hasDescription;
                if (showDescription || !string.IsNullOrWhiteSpace(source))
                    details.AppendLine();
                if (showDescription)
                    details.AppendLine().Append("Windows description: ").Append(selected.Description);
                if (!string.IsNullOrWhiteSpace(source))
                    details.AppendLine().Append("User knowledge source: ").Append(source);
            }
            adviceDetails.Text = details.ToString();
        }

        private void SearchSelectedService(object sender, EventArgs args)
        {
            var selected = SelectedService();
            if (selected == null) return;
            try { InventoryWebSearch.Open(selected.WebSearchName, "Windows service"); }
            catch (Exception error) { status.Text = "Could not open the web search. " + error.Message; }
        }

        private LocalService SelectedService()
        {
            return grid.CurrentRow == null ? null : grid.CurrentRow.Tag as LocalService;
        }

        private void DisplayError(Exception error)
        {
            if (IsDisposed || Disposing) return;
            readError = "Could not read Windows services. Choose Refresh to try again. " + error.Message;
            status.Text = readError;
        }

        private bool IsFiltered { get { return search.TextLength > 0 || candidates.Checked; } }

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
            var filter = search.Text.Trim();
            var selectedName = SelectedService();
            DataGridViewRow selectedRow = null;
            rebuilding = true;
            grid.SuspendLayout();
            try
            {
                grid.Rows.Clear();
                foreach (var service in inventory)
                {
                    if (candidates.Checked && !service.IsStopCandidate) continue;
                    string label = service.Name == service.DisplayName ? service.Name : service.DisplayName + " [" + service.Name + "]";
                    string stop = service.State == "Stopped" ? "Stopped" : service.CanStop ? "Can stop" : service.StopAccessDenied ? "Access denied" : "Unavailable";
                    if (filter.Length > 0 && label.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0
                        && service.State.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0
                        && service.Availability.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0
                        && stop.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0
                        && service.AdviceCategory.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    bool keep = !service.CanChoose || !profile.Closes(service.Key);
                    var row = grid.Rows[grid.Rows.Add(keep, label, service.State, stop,
                        service.AdviceCategory, service.HostRamMiB)];
                    row.Tag = service;
                    if (!service.CanChoose)
                    {
                        row.Cells[0] = new DataGridViewTextBoxCell { Value = "—", ValueType = typeof(string),
                            ToolTipText = service.Availability };
                        row.Cells[0].ReadOnly = true;
                    }
                    else row.Cells[0].ToolTipText = "Clear Keep to mark this service for stop review while Windows allows it.";
                    row.Cells[1].ToolTipText = label;
                    row.Cells[2].ToolTipText = service.StartAvailability;
                    row.Cells[3].ToolTipText = service.Availability;
                    row.Cells[4].ToolTipText = service.AdviceText;
                    row.Cells[5].ToolTipText = service.HostRamText;
                    if (selectedName != null && string.Equals(selectedName.Name, service.Name, StringComparison.OrdinalIgnoreCase))
                        selectedRow = row;
                }
                keepSort.Apply();
                if (selectedRow != null) grid.CurrentCell = selectedRow.Cells[1];
            }
            finally
            {
                rebuilding = false;
                grid.ResumeLayout();
            }
            KeepCurrentRowVisible();
            ShowSelectionCount();
        }

        private void SaveKeep(object sender, DataGridViewCellEventArgs args)
        {
            if (rebuilding || busy || readError != null || args.RowIndex < 0 || args.ColumnIndex != 0) return;
            var row = grid.Rows[args.RowIndex];
            var service = row.Tag as LocalService;
            if (service == null || !service.CanChoose || !(row.Cells[0].Value is bool)) return;
            try { profile.SetClose(service.Key, !(bool)row.Cells[0].Value); }
            catch (Exception error)
            {
                rebuilding = true;
                try { row.Cells[0].Value = !profile.Closes(service.Key); }
                finally { rebuilding = false; }
                status.Text = "Could not save the Keep choice. " + error.Message;
                UpdateButtons();
                return;
            }
            ShowSelectionCount();
        }

        private void ShowSelectionCount()
        {
            int selected = inventory.Count(IsMarkedForStop);
            int shown = grid.Rows.Cast<DataGridViewRow>().Count(row => IsMarkedForStop((LocalService)row.Tag));
            status.Text = readError ?? (grid.Rows.Count == 0
                ? IsFiltered ? "No services match. Choose Clear filter to see all services." : "No services reported. Choose Refresh to try again."
                : "Clear Keep to mark. Review before stopping.");
            if (readError == null && selected > shown)
                status.Text += string.Format(CultureInfo.CurrentCulture,
                    " Review includes {0} marked {1} hidden by the filter.", selected - shown, selected - shown == 1 ? "service" : "services");
            UpdateButtons();
        }

        private bool IsMarkedForStop(LocalService service)
        {
            return service.CanChoose && service.CanStop && profile.Closes(service.Key);
        }

        private async void ReviewAndStop(object sender, EventArgs args)
        {
            if (busy || readError != null) return;
            var selection = inventory.Where(IsMarkedForStop).ToList();
            if (selection.Count == 0) return;
            SetBusy(true);
            status.Text = "Checking the selected services again…";
            try
            {
                var snapshot = knowledge == null ? null : knowledge.Current;
                var plan = await Task.Run(() => LocalService.PlanStop(selection, snapshot));
                if (IsDisposed) return;
                if (plan.Targets.Count == 0)
                {
                    status.Text = "No services are ready to stop. " + string.Join(" ", plan.Notes);
                    return;
                }

                var selectedNames = new HashSet<string>(selection.Select(service => service.Name), StringComparer.OrdinalIgnoreCase);
                string details = string.Join(Environment.NewLine, plan.Targets.Select((service, index) =>
                    (index + 1) + ". " + service.DisplayName + " [" + service.Name + "]"
                    + (selectedNames.Contains(service.Name) ? "" : " · running dependant")
                    + Environment.NewLine + "    " + (service.HasPersonalKnowledge ? "User knowledge: " : "") + service.AdviceText));
                if (plan.Notes.Count > 0)
                    details += Environment.NewLine + Environment.NewLine + string.Join(Environment.NewLine, plan.Notes);
                if (!BackgroundPanel.ShowDetails(this, "Review Windows services",
                    "Ask Windows to stop the listed services in this order? Apps using them may be interrupted.",
                    details, "Stop services")) return;

                status.Text = "Waiting for Windows to confirm the service stops…";
                var results = await Task.Run(() => plan.Stop());
                if (IsDisposed) return;
                BackgroundPanel.ShowDetails(this, "Service results", "Windows Service Control Manager results.",
                    string.Join(Environment.NewLine, results.Concat(plan.Notes)), null);
                if (!IsDisposed)
                {
                    status.Text = "Refreshing Windows services…";
                    try { await CaptureAndDisplayAsync(); }
                    catch (Exception error) { DisplayError(error); }
                }
            }
            catch (Exception error)
            {
                if (!IsDisposed) status.Text = "Could not verify the Windows service operation. " + error.Message;
            }
            finally { if (!IsDisposed) SetBusy(false); }
        }

        private async void ReviewAndStart(object sender, EventArgs args)
        {
            var selected = SelectedService();
            if (busy || readError != null || selected == null || !selected.CanStart) return;
            SetBusy(true);
            status.Text = "Checking the selected service again…";
            try
            {
                var target = await Task.Run(() => selected.ReviewStart());
                if (IsDisposed) return;
                if (!target.CanStart)
                {
                    status.Text = target.DisplayName + " [" + target.Name + "] — " + target.StartAvailability;
                    return;
                }

                string details = target.DisplayName + " [" + target.Name + "]";
                if (target.Prerequisites != null && target.Prerequisites.Length > 0)
                    details += Environment.NewLine + Environment.NewLine + "Direct prerequisites" + Environment.NewLine
                        + string.Join(Environment.NewLine, target.Prerequisites.Select(name =>
                            name.StartsWith("+", StringComparison.Ordinal) ? "Service group " + name.Substring(1) : name));
                else if (target.Prerequisites == null)
                    details += Environment.NewLine + Environment.NewLine + "Windows did not expose the prerequisite list.";
                if (!BackgroundPanel.ShowDetails(this, "Review start for Windows service",
                    "Request a start for the selected service? Windows may also start its required prerequisites.",
                    details, "Start service"))
                {
                    ShowSelectionCount();
                    return;
                }

                status.Text = "Starting " + target.DisplayName + "…";
                string result = await Task.Run(() => target.RequestStart());
                if (IsDisposed) return;
                try
                {
                    status.Text = "Refreshing Windows services…";
                    await CaptureAndDisplayAsync();
                }
                catch (Exception error) { DisplayError(error); result += " " + readError; }
                if (!IsDisposed) status.Text = result;
            }
            catch (Exception error)
            {
                if (!IsDisposed) status.Text = error.Message;
            }
            finally { if (!IsDisposed) SetBusy(false); }
        }
    }

    internal sealed class ServiceStopPlan
    {
        internal readonly List<LocalService> Targets = new List<LocalService>();
        internal readonly List<string> Notes = new List<string>();

        internal List<string> Stop()
        {
            return LocalService.ApplyPlan(Targets);
        }
    }

    internal sealed class LocalService
    {
        private const uint Connect = 0x0001;
        private const uint EnumerateServices = 0x0004;
        private const uint QueryConfig = 0x0001;
        private const uint QueryStatus = 0x0004;
        private const uint EnumerateDependents = 0x0008;
        private const uint StartAccess = 0x0010;
        private const uint StopAccess = 0x0020;
        private const uint Win32Services = 0x0030;
        private const uint AllStates = 3;
        private const uint ActiveDependents = 1;
        private const uint StopControl = 1;
        private const uint AcceptStop = 1;
        private const uint ConfigDescription = 1;
        private const uint Stopped = 1;
        private const uint Running = 4;
        private const uint Paused = 7;
        private const uint OwnProcess = 0x10;
        private const uint UserServiceInstance = 0x80;
        private const uint Disabled = 4;
        private const int InsufficientBuffer = 122;
        private const int MoreData = 234;
        private const int ServiceRequestTimeout = 1053;
        private const int ServiceAlreadyRunning = 1056;
        private static readonly StringComparer ServiceNames = StringComparer.OrdinalIgnoreCase;

        internal string Name;
        internal string DisplayName;
        internal string State;
        internal string Availability;
        internal string Key;
        internal bool CanChoose;
        internal bool CanStop;
        internal bool StopAccessDenied;
        internal bool CanStart;
        internal string StartAvailability;
        internal string[] Prerequisites;
        internal uint ProcessId;
        internal long Started;
        internal string Configuration;
        internal string Description;
        internal string[] ActiveDependants;
        internal double? HostRamMiB;
        internal int HostServiceCount;
        internal KnowledgeEntry PersonalKnowledge { get; private set; }
        internal bool HasPersonalKnowledge { get { return PersonalKnowledge != null; } }
        internal bool HasKnowledge { get { return ServiceAdvice.For(WebSearchName) != null || HasPersonalKnowledge; } }
        private bool isUserServiceInstance;
        internal string WebSearchName { get { return ServiceAdvice.SearchName(Name, isUserServiceInstance); } }

        internal bool IsStopCandidate
        {
            get
            {
                var advice = ServiceAdvice.For(WebSearchName);
                return State == "Running" && CanStop && advice != null && advice.IsCandidate
                    && ActiveDependants != null && ActiveDependants.Length == 0;
            }
        }

        internal string AdviceCategory
        {
            get
            {
                var advice = ServiceAdvice.For(WebSearchName);
                if (advice == null) return HasPersonalKnowledge ? "User knowledge" : "Check purpose";
                if (advice.IsCandidate && CanStop && ActiveDependants != null && ActiveDependants.Length > 0)
                    return "Check dependants";
                return advice.Category;
            }
        }

        internal string AdviceText
        {
            get
            {
                var advice = ServiceAdvice.For(WebSearchName);
                if (advice != null) return advice.Guidance;
                return HasPersonalKnowledge ? PersonalKnowledge.Guidance : "Check what uses this service before stopping it.";
            }
        }

        internal string HostRamText
        {
            get
            {
                if (!HostRamMiB.HasValue) return ProcessId == 0 ? "No running service host." : "Host RAM unavailable.";
                string ram = HostRamMiB.Value.ToString("N1", CultureInfo.CurrentCulture) + " MiB in the host process";
                return HostServiceCount > 1 ? ram + " (shared by " + HostServiceCount + " services)." : ram + ".";
            }
        }

        internal static List<LocalService> Capture(KnowledgeSnapshot knowledge = null)
        {
            using (var scm = ConnectToScm())
            {
                var services = ReadCatalog(scm).Values.Select(entry => Describe(scm, entry, true))
                    .OrderByDescending(service => service.CanStop)
                    .ThenByDescending(service => service.CanChoose)
                    .ThenBy(service => service.DisplayName, StringComparer.CurrentCultureIgnoreCase).ToList();
                if (knowledge != null)
                    foreach (var service in services)
                        service.ApplyKnowledge(knowledge);
                foreach (var service in services.Where(row => row.CanStop))
                {
                    var dependants = ReadDependents(scm, service.Name);
                    if (dependants.Unavailable == null) service.ActiveDependants = dependants.Names.ToArray();
                }
                foreach (var host in services.Where(row => row.ProcessId != 0).GroupBy(row => row.ProcessId))
                {
                    long started = host.First().Started;
                    double? memory = started == 0 ? null : ReadHostRam(host.Key, started);
                    int count = host.Count();
                    foreach (var service in host)
                    {
                        service.HostServiceCount = count;
                        if (service.Started == started) service.HostRamMiB = memory;
                    }
                }
                return services;
            }
        }

        internal void ApplyKnowledge(KnowledgeSnapshot knowledge)
        {
            if (knowledge == null) return;
            string name = WebSearchName;
            if (ServiceAdvice.For(name) == null)
                PersonalKnowledge = knowledge.FindService(name);
        }

        private static double? ReadHostRam(uint id, long started)
        {
            try
            {
                using (var process = Process.GetProcessById((int)id))
                {
                    if (process.StartTime.ToFileTimeUtc() == started)
                        return process.WorkingSet64 / 1048576.0;
                }
            }
            catch (ArgumentException) { }
            catch (InvalidOperationException) { }
            catch (Win32Exception) { }
            return null;
        }

        internal LocalService ReviewStart()
        {
            using (var scm = ConnectToScm())
            {
                var current = ReadLive(scm, Name, null);
                if (current == null || !Matches(current))
                    throw new InvalidOperationException(Name + ": service or configuration changed. Refresh and review again.");
                return current;
            }
        }

        internal string RequestStart()
        {
            string prefix = Name + ": ";
            if (!CanStart || State != "Stopped") return prefix + "No start request was confirmed for a stopped service.";
            try
            {
                using (var scm = ConnectToScm())
                using (var access = OpenService(scm, Name, StartAccess))
                {
                    if (access.IsInvalid) return prefix + ErrorMessage(Marshal.GetLastWin32Error());
                    // Keep the exact SCM record alive while verifying the approved configuration and state.
                    var current = ReadLive(scm, Name, null);
                    if (current != null && current.State == "Running") return prefix + "Already running.";
                    if (current == null || !Matches(current))
                        return prefix + "The confirmed service changed. Refresh and review again.";
                    if (!current.CanStart) return prefix + current.StartAvailability;

                    int requestError = StartService(access, 0, IntPtr.Zero) ? 0 : Marshal.GetLastWin32Error();
                    if (requestError != 0 && requestError != ServiceRequestTimeout)
                    {
                        return prefix + (requestError == ServiceAlreadyRunning
                            ? "Windows reports the service is already active. Refresh to verify its state."
                            : "Windows declined the start request. " + ErrorMessage(requestError));
                    }

                    using (var status = OpenService(scm, Name, QueryStatus))
                    {
                        var watch = Stopwatch.StartNew();
                        while (watch.Elapsed < TimeSpan.FromSeconds(20))
                        {
                            ServiceStatusProcess? snapshot;
                            try { snapshot = ReadNativeStatus(scm, status, Name); }
                            catch (Win32Exception) { snapshot = null; }
                            if (!snapshot.HasValue) return prefix + "Windows did not verify the outcome of the start request.";
                            uint state = snapshot.Value.Status.State;
                            if (state == Running) return prefix + "Running.";
                            if (state == Stopped)
                            {
                                uint exitCode = snapshot.Value.Status.Win32ExitCode;
                                return prefix + (requestError == ServiceRequestTimeout
                                    ? "Windows timed out. The service is currently stopped."
                                    : "The service is stopped after its start request.")
                                    + (exitCode == 0 ? "" : " " + ErrorMessage(unchecked((int)exitCode)));
                            }
                            Thread.Sleep(350);
                        }
                    }
                    return prefix + "Windows has not confirmed that the service is running after its start request.";
                }
            }
            catch (Win32Exception error) { return prefix + error.Message; }
            catch (UnauthorizedAccessException error) { return prefix + error.Message; }
        }

        internal static ServiceStopPlan PlanStop(IList<LocalService> selected, KnowledgeSnapshot knowledge = null)
        {
            using (var scm = ConnectToScm())
            {
                var catalog = ReadCatalog(scm);
                var checkedServices = new Dictionary<string, LocalService>(ServiceNames);
                return BuildStopPlan(selected, name =>
                {
                    LocalService row;
                    if (!checkedServices.TryGetValue(name, out row))
                    {
                        row = ReadLive(scm, name, catalog);
                        if (row != null) row.ApplyKnowledge(knowledge);
                        checkedServices[name] = row;
                    }
                    return row;
                }, name => ReadDependents(scm, name));
            }
        }

        internal static ServiceStopPlan BuildStopPlan(IList<LocalService> selected,
            Func<string, LocalService> inspect, Func<string, DependentList> dependencies)
        {
            var result = new ServiceStopPlan();
            var added = new HashSet<string>(ServiceNames);
            foreach (var choice in selected)
            {
                var current = inspect(choice.Name);
                if (current == null || !choice.Matches(current))
                {
                    result.Notes.Add(choice.Name + ": service or running instance changed. Refresh and review again.");
                    continue;
                }
                if (added.Contains(current.Name)) continue;

                var branch = new List<LocalService>();
                var visited = new HashSet<string>(added, ServiceNames);
                var path = new HashSet<string>(ServiceNames);
                if (!AppendReviewed(current, inspect, dependencies, path, visited, branch, result.Notes)) continue;
                foreach (var target in branch)
                    if (added.Add(target.Name)) result.Targets.Add(target);
            }
            return result;
        }

        private static bool AppendReviewed(LocalService service, Func<string, LocalService> inspect,
            Func<string, DependentList> dependencies, HashSet<string> path, HashSet<string> visited,
            List<LocalService> branch, List<string> notes)
        {
            if (visited.Contains(service.Name) || service.State == "Stopped") return true;
            if (!service.CanStop)
            {
                notes.Add(service.Name + ": " + service.Availability + ".");
                return false;
            }
            if (!path.Add(service.Name))
            {
                notes.Add(service.Name + ": Windows returned a circular service dependency.");
                return false;
            }

            var dependents = dependencies(service.Name);
            if (dependents.Unavailable != null)
                notes.Add(service.Name + ": " + dependents.Unavailable
                    + " Windows will refuse the request if an active service depends on it.");
            foreach (var name in dependents.Names)
            {
                var dependent = inspect(name);
                if (dependent == null)
                {
                    notes.Add(service.Name + ": active dependent " + name + " could not be verified.");
                    return false;
                }
                if (!AppendReviewed(dependent, inspect, dependencies, path, visited, branch, notes))
                {
                    notes.Add(service.Name + ": not ready because dependent " + name + " could not be included.");
                    return false;
                }
            }
            path.Remove(service.Name);
            visited.Add(service.Name);
            branch.Add(service);
            return true;
        }

        internal static List<string> ApplyPlan(IList<LocalService> targets)
        {
            using (var scm = ConnectToScm())
            {
                var catalog = ReadCatalog(scm);
                var reviewed = new HashSet<string>(targets.Select(service => service.Name), ServiceNames);
                var blocked = new List<string>();
                foreach (var expected in targets)
                {
                    var current = ReadLive(scm, expected.Name, catalog);
                    if (current != null && current.State == "Stopped") continue;
                    if (current == null || !expected.Matches(current) || !current.CanStop)
                    {
                        blocked.Add(expected.Name + ": service instance, configuration or stop availability changed.");
                        continue;
                    }

                    var newDependents = ReadDependents(scm, expected.Name).Names.Where(name => !reviewed.Contains(name)).ToArray();
                    if (newDependents.Length > 0)
                        blocked.Add(expected.Name + ": active dependants were added after review: " + string.Join(", ", newDependents) + ".");
                }
                if (blocked.Count > 0)
                {
                    blocked.Insert(0, "The confirmed service plan changed. No stop requests were sent. Refresh and review again.");
                    return blocked;
                }

                var results = new List<string>();
                foreach (var target in targets) results.Add(target.RequestStop(scm));
                return results;
            }
        }

        private string RequestStop(ScmHandle scm)
        {
            string prefix = Name + ": ";
            try
            {
                // Holding the stop handle keeps this SCM record alive while we revalidate it.
                using (var stop = OpenService(scm, Name, StopAccess))
                {
                    if (stop.IsInvalid) return prefix + ErrorMessage(Marshal.GetLastWin32Error());
                    var current = ReadLive(scm, Name, null);
                    if (current != null && current.State == "Stopped") return prefix + "Already stopped.";
                    if (current == null || !Matches(current)) return prefix + "Service instance changed after confirmation.";
                    if (!current.CanStop) return prefix + current.Availability + ".";

                    var dependents = ReadDependents(scm, Name);
                    if (dependents.Names.Count > 0)
                        return prefix + "Active dependant services remain: " + string.Join(", ", dependents.Names) + ".";

                    ServiceStatus reply;
                    // SCM rejects Stop if a dependant became active, even when enumeration is denied.
                    if (!ControlService(stop, StopControl, out reply))
                    {
                        int error = Marshal.GetLastWin32Error();
                        if (error == ServiceNotActive) return prefix + "Already stopped.";
                        return prefix + "Windows declined the stop request. " + ErrorMessage(error);
                    }
                    using (var status = OpenService(scm, Name, QueryStatus))
                    {
                        var watch = Stopwatch.StartNew();
                        while (watch.Elapsed < TimeSpan.FromSeconds(20))
                        {
                            var snapshot = ReadNativeStatus(scm, status, Name);
                            if (!snapshot.HasValue) return prefix + "Stop requested. Windows did not verify the outcome.";
                            if (snapshot.Value.Status.State == Stopped) return prefix + "Stopped.";
                            if (snapshot.Value.Status.State == Running && snapshot.Value.ProcessId != ProcessId)
                                return prefix + "Windows reports that the service restarted after the stop request.";
                            Thread.Sleep(350);
                        }
                    }
                    return prefix + "Stop requested. Windows has not confirmed that the service stopped.";
                }
            }
            catch (Win32Exception error) { return prefix + error.Message; }
            catch (UnauthorizedAccessException error) { return prefix + error.Message; }
        }

        private const int ServiceNotActive = 1062;

        private bool Matches(LocalService current)
        {
            return ServiceNames.Equals(Name, current.Name) && Configuration == current.Configuration
                && ProcessId == current.ProcessId && (Started == 0 || current.Started == 0 || Started == current.Started);
        }

        private static LocalService ReadLive(ScmHandle scm, string name,
            Dictionary<string, CatalogEntry> catalog)
        {
            CatalogEntry entry = null;
            if (catalog != null) catalog.TryGetValue(name, out entry);
            else ReadCatalog(scm).TryGetValue(name, out entry);
            if (entry != null) return Describe(scm, entry);

            // A reviewed dependent may not be among the Win32 services shown by Services.
            using (var query = OpenService(scm, name, QueryStatus))
            {
                ServiceStatusProcess state;
                if (query.IsInvalid || !TryStatus(query, out state)) return null;
                return Describe(scm, new CatalogEntry { Name = name, DisplayName = name, State = state });
            }
        }

        private static LocalService Describe(ScmHandle scm, CatalogEntry entry, bool includeDescription = false)
        {
            var row = new LocalService { Name = entry.Name, DisplayName = entry.DisplayName,
                State = StateName(entry.State.Status.State), ProcessId = entry.State.ProcessId,
                isUserServiceInstance = (entry.State.Status.Type & UserServiceInstance) != 0 };
            bool disabled = false;
            using (var config = OpenService(scm, row.Name, QueryConfig))
            {
                if (!config.IsInvalid)
                {
                    string key;
                    row.Configuration = ReadConfiguration(config, row.Name, out key, out row.Prerequisites, out disabled);
                    row.Key = key;
                    if (includeDescription) row.Description = ReadDescription(config);
                }
            }
            if (row.Key == null) row.Key = "service:v2:" + Hash(row.Name.ToUpperInvariant());
            if (row.ProcessId != 0) row.Started = ProcessStart(row.ProcessId);

            uint state = entry.State.Status.State;
            if (state != Stopped) row.StartAvailability = "Start is available for stopped services.";
            else if (disabled) row.StartAvailability = "The service is disabled in Windows.";
            else
            {
                using (var start = OpenService(scm, row.Name, StartAccess))
                {
                    row.CanStart = !start.IsInvalid;
                    row.StartAvailability = row.CanStart ? "Windows permits a start request." : ErrorMessage(Marshal.GetLastWin32Error());
                }
            }

            // OpenService asks Windows for SERVICE_STOP access and sends no control.
            using (var stop = OpenService(scm, row.Name, StopAccess))
            {
                if (stop.IsInvalid)
                {
                    int error = Marshal.GetLastWin32Error();
                    row.StopAccessDenied = error == 5;
                    row.Availability = ErrorMessage(error);
                    return row;
                }
                row.CanStop = AcceptsStop(state, entry.State.Status.ControlsAccepted);
                row.CanChoose = row.CanStop;
                row.Availability = state == Stopped ? "Already stopped" : row.CanStop
                    ? "Windows accepts stop requests" : "Windows reports it cannot stop now";
            }
            return row;
        }

        internal static HashSet<int> ReadServiceHostIds()
        {
            using (var scm = ConnectToScm())
                return new HashSet<int>(ReadCatalog(scm).Values.Where(entry => entry.State.ProcessId != 0)
                    .Select(entry => unchecked((int)entry.State.ProcessId)));
        }

        internal static bool AcceptsStop(uint state, uint controlsAccepted)
        {
            return (state == Running || state == Paused) && (controlsAccepted & AcceptStop) != 0;
        }

        private static Dictionary<string, CatalogEntry> ReadCatalog(ScmHandle scm)
        {
            const int capacity = 256 * 1024;
            int entrySize = Marshal.SizeOf(typeof(EnumService));
            var services = new Dictionary<string, CatalogEntry>(ServiceNames);
            IntPtr buffer = Marshal.AllocHGlobal(capacity);
            try
            {
                uint resume = 0;
                while (true)
                {
                    uint previous = resume, remaining, count;
                    bool complete = EnumServicesStatusEx(scm, 0, Win32Services, AllStates, buffer,
                        capacity, out remaining, out count, ref resume, null);
                    int error = complete ? 0 : Marshal.GetLastWin32Error();
                    if (!complete && error != MoreData)
                        throw new Win32Exception(error, "Could not enumerate the local Windows services.");
                    if (count > capacity / entrySize)
                        throw new InvalidOperationException("Windows returned invalid service inventory data.");
                    for (int index = 0; index < count; index++)
                    {
                        var item = (EnumService)Marshal.PtrToStructure(IntPtr.Add(buffer, entrySize * index), typeof(EnumService));
                        string name = Marshal.PtrToStringUni(item.Name);
                        if (!string.IsNullOrEmpty(name))
                            services[name] = new CatalogEntry { Name = name,
                                DisplayName = Marshal.PtrToStringUni(item.DisplayName) ?? name, State = item.State };
                    }
                    if (complete) return services;
                    if (count == 0 || resume == previous)
                        throw new InvalidOperationException("Windows service enumeration did not make progress.");
                }
            }
            finally { Marshal.FreeHGlobal(buffer); }
        }

        internal sealed class DependentList
        {
            internal List<string> Names = new List<string>();
            internal string Unavailable;
        }

        private static DependentList ReadDependents(ScmHandle scm, string name)
        {
            var result = new DependentList();
            using (var service = OpenService(scm, name, EnumerateDependents))
            {
                if (service.IsInvalid)
                {
                    result.Unavailable = "Could not enumerate dependant services. " + ErrorMessage(Marshal.GetLastWin32Error());
                    return result;
                }

                uint required, count;
                if (EnumDependentServices(service, ActiveDependents, IntPtr.Zero, 0, out required, out count))
                    return result;
                int error = Marshal.GetLastWin32Error();
                int entrySize = Marshal.SizeOf(typeof(EnumDependent));
                const int maximum = 256 * 1024;
                for (int attempt = 0; attempt < 4 && error == MoreData && required > 0 && required <= maximum; attempt++)
                {
                    uint size = required;
                    IntPtr buffer = Marshal.AllocHGlobal((int)size);
                    try
                    {
                        if (!EnumDependentServices(service, ActiveDependents, buffer, size, out required, out count))
                        {
                            error = Marshal.GetLastWin32Error();
                            continue;
                        }
                        if (count > size / entrySize) break;
                        var names = new List<string>();
                        for (int index = 0; index < count; index++)
                        {
                            var entry = (EnumDependent)Marshal.PtrToStructure(IntPtr.Add(buffer, entrySize * index), typeof(EnumDependent));
                            string item = Marshal.PtrToStringUni(entry.Name);
                            if (!string.IsNullOrEmpty(item)) names.Add(item);
                        }
                        if (names.Count != count) break;
                        result.Names = names;
                        return result;
                    }
                    finally { Marshal.FreeHGlobal(buffer); }
                }
                result.Unavailable = "Could not verify the current dependant list. " + ErrorMessage(error);
                return result;
            }
        }

        private static string ReadConfiguration(ScmHandle handle, string name, out string legacyKey,
            out string[] prerequisites, out bool disabled)
        {
            legacyKey = null;
            prerequisites = null;
            disabled = false;
            uint required;
            if (QueryServiceConfig(handle, IntPtr.Zero, 0, out required)
                || Marshal.GetLastWin32Error() != InsufficientBuffer || required == 0 || required > 65536) return null;
            IntPtr buffer = Marshal.AllocHGlobal((int)required);
            try
            {
                uint size = required;
                if (!QueryServiceConfig(handle, buffer, size, out required)) return null;
                var config = (ServiceConfig)Marshal.PtrToStructure(buffer, typeof(ServiceConfig));
                string command = Marshal.PtrToStringUni(config.BinaryPath) ?? "";
                string account = Marshal.PtrToStringUni(config.StartName) ?? "";
                string group = Marshal.PtrToStringUni(config.LoadOrderGroup) ?? "";
                disabled = config.StartType == Disabled;
                prerequisites = ReadPrerequisites(buffer, size, config.Dependencies);
                // Preserve the previous key format for choices that were already stored.
                if (config.Type == OwnProcess)
                {
                    string executable = LegacyCanonicalExecutable(command);
                    if (executable != null)
                        legacyKey = "service:v1:" + Hash(name.ToUpperInvariant(), executable.ToUpperInvariant(),
                            account.ToUpperInvariant(), command);
                }
                return Hash(config.Type.ToString(), config.StartType.ToString(), config.ErrorControl.ToString(),
                    config.Tag.ToString(), group, account.ToUpperInvariant(), command,
                    prerequisites == null ? "unavailable" : string.Join("\0", prerequisites));
            }
            finally { Marshal.FreeHGlobal(buffer); }
        }

        private static string ReadDescription(ScmHandle handle)
        {
            uint size;
            if (QueryServiceConfig2(handle, ConfigDescription, IntPtr.Zero, 0, out size)
                || Marshal.GetLastWin32Error() != InsufficientBuffer || size < IntPtr.Size || size > 8192) return null;
            IntPtr buffer = Marshal.AllocHGlobal((int)size);
            try
            {
                uint required;
                if (!QueryServiceConfig2(handle, ConfigDescription, buffer, size, out required)) return null;
                string description = Marshal.PtrToStringUni(Marshal.ReadIntPtr(buffer));
                if (string.IsNullOrWhiteSpace(description) || description[0] != '@') return description;

                var resolved = new StringBuilder(4096);
                return SHLoadIndirectString(description, resolved, (uint)resolved.Capacity, IntPtr.Zero) == 0
                    ? resolved.ToString() : null;
            }
            finally { Marshal.FreeHGlobal(buffer); }
        }

        private static string[] ReadPrerequisites(IntPtr buffer, uint size, IntPtr dependencies)
        {
            if (dependencies == IntPtr.Zero) return new string[0];
            long offset = dependencies.ToInt64() - buffer.ToInt64();
            if (offset < 0 || offset >= size || offset % sizeof(char) != 0) return null;
            var result = new List<string>();
            var name = new StringBuilder();
            for (; offset + sizeof(char) <= size; offset += sizeof(char))
            {
                char value = (char)Marshal.ReadInt16(buffer, (int)offset);
                if (value != '\0') name.Append(value);
                else if (name.Length == 0) return result.ToArray();
                else
                {
                    result.Add(name.ToString());
                    name.Clear();
                }
            }
            return null;
        }

        private static string LegacyCanonicalExecutable(string command)
        {
            if (string.IsNullOrWhiteSpace(command)) return null;
            string text = Environment.ExpandEnvironmentVariables(command.Trim());
            if (text.StartsWith("\"", StringComparison.Ordinal))
            {
                int closing = text.IndexOf('"', 1);
                if (closing < 2) return null;
                text = text.Substring(1, closing - 1);
            }
            else
            {
                int space = text.IndexOfAny(new[] { ' ', '\t', '\r', '\n' });
                if (space >= 0) text = text.Substring(0, space);
            }
            if (text.Length < 7 || !char.IsLetter(text[0]) || text[1] != ':' || text[2] != '\\'
                || !text.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                || text.IndexOfAny(Path.GetInvalidPathChars()) != -1 || text.IndexOf(':', 2) != -1) return null;

            try
            {
                if (new DriveInfo(Path.GetPathRoot(text)).DriveType != DriveType.Fixed) return null;
                // Compatibility only: failures here have no effect on Windows Stop access.
                using (var file = new FileStream(text, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    var path = new StringBuilder(32768);
                    uint length = GetFinalPathNameByHandle(file.SafeFileHandle, path, (uint)path.Capacity, 0);
                    if (length == 0 || length >= path.Capacity) return null;
                    string canonical = path.ToString();
                    return canonical.StartsWith(@"\\?\", StringComparison.Ordinal) && !canonical.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase)
                        ? canonical.Substring(4) : null;
                }
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
            catch (ArgumentException) { return null; }
            catch (NotSupportedException) { return null; }
            catch (System.Security.SecurityException) { return null; }
        }

        private static string Hash(params string[] values)
        {
            using (var sha = SHA256.Create())
            using (var data = new MemoryStream())
            {
                using (var writer = new BinaryWriter(data, Encoding.UTF8, true))
                    foreach (var value in values) writer.Write(value);
                return BitConverter.ToString(sha.ComputeHash(data.ToArray())).Replace("-", "");
            }
        }

        private static ServiceStatusProcess? ReadNativeStatus(ScmHandle scm, ScmHandle service, string name)
        {
            ServiceStatusProcess state;
            if (!service.IsInvalid && TryStatus(service, out state)) return state;

            CatalogEntry entry;
            return ReadCatalog(scm).TryGetValue(name, out entry) ? (ServiceStatusProcess?)entry.State : null;
        }

        private static bool TryStatus(ScmHandle service, out ServiceStatusProcess state)
        {
            uint required;
            return QueryServiceStatusEx(service, 0, out state, (uint)Marshal.SizeOf(typeof(ServiceStatusProcess)), out required);
        }

        private static long ProcessStart(uint id)
        {
            if (id == 0) return 0;
            using (var process = OpenProcess(0x1000, false, id))
            {
                long start, exit, kernel, user;
                return !process.IsInvalid && GetProcessTimes(process, out start, out exit, out kernel, out user) ? start : 0;
            }
        }

        private static ScmHandle ConnectToScm()
        {
            var handle = OpenSCManager(null, null, Connect | EnumerateServices);
            if (!handle.IsInvalid) return handle;
            int error = Marshal.GetLastWin32Error();
            handle.Dispose();
            throw new Win32Exception(error);
        }

        private static string ErrorMessage(int error)
        {
            return new Win32Exception(error).Message;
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
                case Paused: return "Paused";
                default: return "Unknown";
            }
        }

        private sealed class CatalogEntry
        {
            internal string Name, DisplayName;
            internal ServiceStatusProcess State;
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

        [StructLayout(LayoutKind.Sequential)]
        private struct EnumService
        {
            internal IntPtr Name, DisplayName;
            internal ServiceStatusProcess State;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct EnumDependent
        {
            internal IntPtr Name, DisplayName;
            internal ServiceStatus State;
        }

        private sealed class ScmHandle : SafeHandleZeroOrMinusOneIsInvalid
        {
            private ScmHandle() : base(true) { }
            protected override bool ReleaseHandle() { return CloseServiceHandle(handle); }
        }

        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern ScmHandle OpenSCManager(string machine, string database, uint rights);

        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern ScmHandle OpenService(ScmHandle scm, string name, uint rights);

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool CloseServiceHandle(IntPtr handle);

        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool EnumServicesStatusEx(ScmHandle scm, int level, uint type, uint state, IntPtr buffer,
            uint size, out uint required, out uint count, ref uint resume, string group);

        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool QueryServiceConfig(ScmHandle service, IntPtr buffer, uint size, out uint required);

        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool QueryServiceConfig2(ScmHandle service, uint info, IntPtr buffer, uint size, out uint required);

        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern int SHLoadIndirectString(string source, StringBuilder output, uint capacity, IntPtr reserved);

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool QueryServiceStatusEx(ScmHandle service, int level, out ServiceStatusProcess status, uint size, out uint required);

        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool EnumDependentServices(ScmHandle service, uint state, IntPtr buffer, uint size,
            out uint required, out uint count);

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool ControlService(ScmHandle service, uint code, out ServiceStatus status);

        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool StartService(ScmHandle service, uint argumentCount, IntPtr arguments);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern uint GetFinalPathNameByHandle(SafeFileHandle handle, StringBuilder path, uint size, uint flags);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern SafeProcessHandle OpenProcess(uint access, bool inherit, uint id);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetProcessTimes(SafeProcessHandle process, out long start, out long exit, out long kernel, out long user);
    }
}
