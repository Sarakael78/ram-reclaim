using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace RamReclaim
{
    // Synthetic data only. Never execute a plan, enumerate the host or show the UI.
    internal static class RegressionTests
    {
        [STAThread]
        private static int Main(string[] args)
        {
            try
            {
                WorkloadGroups();
                ServiceReview();
                KnowledgeAndPrivacy(args[0]);
                SavedChoices(args[0]);
                CsvExport();
                Check(BackgroundProcess.InCurrentDesktop(1, 1, true)
                    && !BackgroundProcess.InCurrentDesktop(0, 0, true)
                    && !BackgroundProcess.InCurrentDesktop(2, 1, true)
                    && !BackgroundProcess.InCurrentDesktop(1, 1, false),
                    "Individual actions must require the same interactive session and account.");
                TableColumns();
                RecoveryProfiles();
                Console.WriteLine("Passed: workloads, services, advice and privacy, saved choices, CSV export, column reset, shell profiles.");
                return 0;
            }
            catch (Exception error)
            {
                Console.Error.WriteLine(error);
                return 1;
            }
        }

        private static void Check(bool passed, string message)
        {
            if (!passed) throw new Exception(message);
        }

        private static void TableColumns()
        {
            using (var grid = new DataGridView { Width = 240, AllowUserToAddRows = false })
            {
                grid.Columns.Add(new DataGridViewCheckBoxColumn { HeaderText = "Keep" });
                grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Name", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill });
                grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "PID" });
                grid.Rows.Add(true, "Example", 42);
                using (var reset = InventoryColumns.AddResetButton(grid, 58, 215, 65))
                {
                    Check(grid.AllowUserToResizeColumns && grid.AllowUserToOrderColumns, "Column editing disabled.");
                    Check(grid.Columns.Cast<DataGridViewColumn>().All(column => column.Resizable == DataGridViewTriState.True
                        && column.AutoSizeMode == DataGridViewAutoSizeColumnMode.None), "A column is still auto-sized or locked.");
                    grid.Columns[0].DisplayIndex = 2;
                    grid.Columns[1].Width = 75;
                    Check(Equals(grid.Rows[0].Cells[0].Value, true), "Dragging Keep changed its logical index.");
                    reset.PerformClick();
                    Check(grid.Columns.Cast<DataGridViewColumn>().Select(column => column.DisplayIndex).SequenceEqual(new[] { 0, 1, 2 }),
                        "Column reset did not restore the display order.");
                    Check(grid.Columns.Cast<DataGridViewColumn>().Select(column => column.Width).SequenceEqual(new[] { 58, 215, 65 }),
                        "Column reset did not restore the individual widths.");
                }
            }
        }

        private static void RecoveryProfiles()
        {
            var light = WindowsInterfaceRecovery.DefaultTargets(0);
            var standard = WindowsInterfaceRecovery.DefaultTargets(1);
            var intensive = WindowsInterfaceRecovery.DefaultTargets(2);
            var emergency = WindowsInterfaceRecovery.DefaultTargets(3);
            Check(light.SequenceEqual(new[] { "TextInputHost", "Widgets", "PhoneExperienceHost" }), "Light recovery changed.");
            Check(light.All(standard.Contains) && standard.Contains("SearchHost") && !standard.Contains("explorer"),
                "Standard recovery must not restart Explorer by default.");
            Check(standard.All(intensive.Contains) && intensive.Contains("explorer") && !intensive.Contains("Docker Desktop"),
                "Intensive recovery should include Explorer but not external apps by default.");
            Check(intensive.All(emergency.Contains) && emergency.Contains("Docker Desktop"), "Emergency recovery lost its external apps.");
            Check(WindowsInterfaceRecovery.ApprovedTargets(new[] { "lsass", "Explorer", "explorer", "wsl" }).SequenceEqual(new[] { "explorer" }),
                "The shell recovery allowlist accepted an arbitrary or duplicate target.");
        }

        private static void WorkloadGroups()
        {
            var keys = new[] { "wsl:sample", "wsl-host:shutdown", "vm:all", "vm:sample", "docker:desktop" };
            var selected = keys.Select(key => new Workload { Key = key, CanStop = true }).ToArray();
            var actions = WorkloadPanel.StopActions(selected).Select(row => row.Key);
            Check(actions.SequenceEqual(new[] { "docker:desktop", "wsl-host:shutdown", "vm:all" }),
                "Group actions must replace individual stops, with Docker first.");
            Check(WorkloadPanel.StopActions(new[] { selected[0] }).Single() == selected[0], "Individual stop lost.");
            var healthy = new ushort[] { 2 };
            Check(HyperVManagementService.IsConfirmedOff(3, 5, null, healthy), "Off guest not recognized.");
            Check(!HyperVManagementService.IsConfirmedOff(3, 5, 2, healthy), "Transition treated as off.");
            Check(!HyperVManagementService.IsConfirmedOff(3, 5, null, null), "Unknown health treated as off.");
        }

        private static void ServiceReview()
        {
            Check(LocalService.AcceptsStop(4, 1) && LocalService.AcceptsStop(7, 1), "Running or paused stoppable service not recognized.");
            Check(!LocalService.AcceptsStop(4, 0) && !LocalService.AcceptsStop(3, 1) && !LocalService.AcceptsStop(1, 1),
                "Service without current stop support was treated as stoppable.");
            var parent = new LocalService { Name = "Parent", CanStop = true, ProcessId = 1 };
            var child = new LocalService { Name = "Child", CanStop = true };
            Func<string, LocalService> inspect = name => name == parent.Name ? parent : child;
            Func<string, LocalService.DependentList> dependants = name => name == parent.Name
                ? new LocalService.DependentList { Names = { child.Name } } : new LocalService.DependentList();
            var plan = LocalService.BuildStopPlan(new[] { parent, child }, inspect, dependants);
            Check(plan.Targets.SequenceEqual(new[] { child, parent }), "Review each dependant once, before its parent.");
            child.CanStop = false;
            plan = LocalService.BuildStopPlan(new[] { parent }, inspect, dependants);
            Check(plan.Targets.Count == 0 && plan.Notes.Count > 0, "Blocked dependant must block the parent.");
            var stale = new LocalService { Name = parent.Name, ProcessId = 2, CanStop = true };
            child.CanStop = true;
            plan = LocalService.BuildStopPlan(new[] { stale }, inspect, dependants);
            Check(plan.Targets.Count == 0 && plan.Notes.Count > 0, "Changed service instance must require another review.");
        }

        private static void KnowledgeAndPrivacy(string folder)
        {
            var store = new KnowledgeStore(Path.Combine(folder, "knowledge.json"));
            store.EnsureFile();
            store.Reload();
            Check(store.Current.Count == 0, "New knowledge must be empty.");
            const string entry = "{\"name\":\"sample.exe\",\"purpose\":\"Test\",\"impact\":\"Example\"}";
            const string document = "{\"schemaVersion\":1,\"processes\":[" + entry + "],\"services\":[]}";
            File.WriteAllText(store.FilePath, document);
            store.Reload();
            var valid = store.Current;
            Check(valid.FindProcess("SAMPLE") != null, "Process lookup must accept optional .exe and ignore case.");
            File.WriteAllText(store.FilePath, document.Replace(entry, entry + "," + entry.Replace("sample.exe", "Sample")));
            try { store.Reload(); throw new Exception("Duplicate entry accepted."); }
            catch (InvalidDataException) { }
            Check(store.Current == valid, "Invalid knowledge replaced the last good advice.");

            var names = AdviceResearchPrompt.FromNames(new[] { "Sample", "sample.exe", @"C:\Private\sample.exe", "Unknown" },
                new[] { "Example", "example", "line\nbreak" });
            Check(names.ProcessCount == 1 && names.ServiceCount == 1, "Prompt names not filtered or deduplicated.");
            Check(!names.BuildPrompt("knowledge.json").Contains("Private"), "Process path leaked into prompt.");
            Check(AdviceResearchPrompt.Build("knowledge.json", null, null) == null, "Empty prompt should be unavailable.");
        }

        private static void SavedChoices(string folder)
        {
            string file = Path.Combine(folder, "close-apps.txt");
            var choices = new CloseProfile(file);
            Check(!choices.Closes("vm:sample"), "New items should be kept.");
            choices.SetClose("vm:sample", true);
            Check(new CloseProfile(file).Closes("vm:sample"), "Marked choice not saved.");
            choices.SetClose("vm:sample", false);
            Check(!new CloseProfile(file).Closes("vm:sample"), "Restored Keep choice not saved.");
        }

        private static void CsvExport()
        {
            var table = new ExportTable("Example.csv", new[] { "Label", "Value", "Note" });
            table.Add(" =1+1", "-12.5", "a,\"b\"");
            using (var stream = new MemoryStream())
            {
                table.WriteCsv(stream);
                string csv = Encoding.UTF8.GetString(stream.ToArray());
                Check(csv.EndsWith("\"' =1+1\",\"-12.5\",\"a,\"\"b\"\"\"\r\n", StringComparison.Ordinal),
                    "CSV formula protection, number formatting or quoting changed.");
            }
        }
    }
}
