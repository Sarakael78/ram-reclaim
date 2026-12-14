using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;

namespace RamReclaim
{
    internal sealed class TabInventoryExport
    {
        private const double GiB = 1073741824.0;
        private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

        internal readonly List<ExportTable> Tables = new List<ExportTable>();
        internal bool HasNotes;

        internal static async Task<TabInventoryExport> CaptureAsync(HashSet<string> choices, string[] desktopPaths,
            Func<Inventory> readWorkloads, KnowledgeSnapshot knowledge = null)
        {
            var started = DateTimeOffset.Now;
            ulong available = Desktop.AvailablePhysicalMemory();
            var workloads = Collect("Workloads",
                new[] { "Keep", "Type", "Workload", "State", "Memory", "Can stop", "Can start", "Stop details", "Start details", "Keep availability" },
                section =>
                {
                    var snapshot = readWorkloads();
                    foreach (var item in snapshot.Rows)
                        section.Add(Keep(item.CanChoose, choices.Contains(item.Key)), item.Kind, item.Name, item.State,
                            item.Memory, YesNo(item.CanStop), YesNo(item.CanStart), item.Action, item.StartAction, item.ChoiceUnavailable);
                    section.Notes.AddRange(snapshot.Messages);
                });
            var desktop = Collect("Desktop apps",
                new[] { "Keep", "App", "RAM estimate (MiB)", "Action", "Windows", "Executable", "Availability" },
                section =>
                {
                    var snapshot = Desktop.Capture();
                    Desktop.IncludeSavedApps(snapshot, desktopPaths);
                    foreach (var item in snapshot.Apps)
                    {
                        bool canChoose = !item.Protected && !item.Closed;
                        bool selected = choices.Contains(item.Path);
                        string action = item.Closed ? "Closed" : item.Protected ? "View only" : selected ? "Close" : "Keep running";
                        section.Add(Keep(canChoose, selected), item.Name,
                            item.ResidentBytes > 0 ? (item.ResidentBytes / 1048576.0).ToString("F0", Invariant) : "",
                            action, item.Windows.Count.ToString(Invariant), item.Path, item.ProtectionReason);
                    }
                });
            var background = Collect("Background processes",
                new[] { "Keep", "Process", "PID", "RAM (MiB)", "Action", "Executable", "Can end", "Advice", "Advice details",
                    "Executable description", "Parent process", "End candidate" },
                section =>
                {
                    foreach (var item in BackgroundProcess.Capture(knowledge))
                    {
                        bool selected = choices.Contains(item.PreferenceKey) || choices.Contains(item.InstancePreferenceKey);
                        string action = item.CanEnd ? selected ? "End on review" : "Keep running" : item.Disposition;
                        section.Add(Keep(item.CanEnd, selected), item.Name, item.Id.ToString(Invariant),
                            item.ResidentMiB.HasValue ? item.ResidentMiB.Value.ToString(Invariant) : "", action, item.Path, YesNo(item.CanEnd),
                            item.AdviceCategory, item.AdviceText, item.Description, item.ParentProcess, YesNo(item.IsEndCandidate));
                    }
                });
            var services = Collect("Services",
                new[] { "Keep", "Service", "Service name", "State", "Stop availability", "Start availability", "Can stop", "Can start",
                    "Advice", "Advice details", "Windows description", "Host RAM (MiB)", "Services sharing host", "Active dependant services",
                    "Stop candidate" },
                section =>
                {
                    foreach (var item in LocalService.Capture(knowledge))
                        section.Add(Keep(item.CanChoose, choices.Contains(item.Key)), item.DisplayName, item.Name, item.State,
                            item.Availability, item.StartAvailability, YesNo(item.CanStop), YesNo(item.CanStart),
                            item.AdviceCategory, item.AdviceText, item.Description, item.HostRamMiB.HasValue ?
                                item.HostRamMiB.Value.ToString("F1", Invariant) : "",
                            item.HostServiceCount > 0 ? item.HostServiceCount.ToString(Invariant) : "",
                            item.ActiveDependants == null ? "" : string.Join(", ", item.ActiveDependants), YesNo(item.IsStopCandidate));
                });
            var management = Task.Run(() =>
            {
                try { return HyperVManagementService.Read().Description; }
                catch (Exception error) { return "Unavailable. " + error.Message; }
            });

            var collected = await Task.WhenAll(workloads, desktop, background, services);
            string vmms = await management ?? "Unavailable.";
            var result = new TabInventoryExport();
            var summary = new ExportTable("Summary.csv", new[] { "Item", "Value" });
            summary.Add("Collection started (local time)", started.ToString("yyyy-MM-dd HH:mm:ss zzz", Invariant));
            summary.Add("RAM Reclaim version", typeof(TabInventoryExport).Assembly.GetName().Version.ToString());
            summary.Add("Windows available RAM (GiB)", available > 0 ? (available / GiB).ToString("F1", Invariant) : "Unavailable");
            summary.Add("Hyper-V management", vmms);
            result.HasNotes = vmms.StartsWith("Unavailable.", StringComparison.Ordinal);
            result.Tables.Add(summary);
            foreach (var section in collected)
            {
                summary.Add(section.Name + " rows", section.Rows.ToString(Invariant));
                foreach (var note in section.Notes) summary.Add(section.Name + " status", note);
                result.HasNotes |= section.Notes.Count > 0;
                result.Tables.Add(section.Table);
            }
            return result;
        }

        private static Task<Section> Collect(string name, string[] headings, Action<Section> capture)
        {
            return Task.Run(() =>
            {
                var section = new Section(name, headings);
                try { capture(section); }
                catch (Exception error) { section.Notes.Add("Inventory collection was incomplete. " + error.Message); }
                return section;
            });
        }

        private static string Keep(bool canChoose, bool selected) { return canChoose ? YesNo(!selected) : ""; }
        private static string YesNo(bool value) { return value ? "Yes" : "No"; }

        private sealed class Section
        {
            internal readonly string Name;
            internal readonly ExportTable Table;
            internal readonly List<string> Notes = new List<string>();
            internal int Rows;

            internal Section(string name, string[] headings)
            {
                Name = name;
                Table = new ExportTable(name + ".csv", headings);
            }

            internal void Add(params string[] values)
            {
                Table.Add(values);
                Rows++;
            }
        }
    }
}
