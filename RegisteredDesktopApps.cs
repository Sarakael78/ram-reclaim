using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security;
using Microsoft.Win32;

namespace RamReclaim
{
    internal static class RegisteredDesktopApps
    {
        private const string AppPathsKey = @"Software\Microsoft\Windows\CurrentVersion\App Paths";
        private static readonly object CacheGate = new object();
        private static Dictionary<string, string> cachedLaunchers;
        private static DateTime refreshAfter;

        internal static void IncludeWindowless(DesktopSnapshot snapshot)
        {
            IncludeWindowless(snapshot, LauncherPaths());
        }

        internal static bool HasLauncher(string path)
        {
            return path != null && LauncherPaths().ContainsKey(path);
        }

        internal static void IncludeWindowless(DesktopSnapshot snapshot, IDictionary<string, string> launchers)
        {
            var listed = new HashSet<string>(snapshot.Apps.Select(app => app.Path), StringComparer.OrdinalIgnoreCase);
            foreach (var launcher in launchers.OrderBy(item => item.Value, StringComparer.CurrentCultureIgnoreCase))
            {
                if (!snapshot.RunningPaths.Contains(launcher.Key) || !listed.Add(launcher.Key)) continue;
                snapshot.Apps.Add(new DesktopApp { Name = launcher.Value, Path = launcher.Key, Protected = true,
                    ProtectionReason = "Running without an open window. Manage in Background processes." });
            }
        }

        private static Dictionary<string, string> LauncherPaths()
        {
            lock (CacheGate)
            {
                if (cachedLaunchers != null && DateTime.UtcNow < refreshAfter) return cachedLaunchers;
                var paths = ReadShortcutTargets(new[]
                {
                    Environment.GetFolderPath(Environment.SpecialFolder.Programs),
                    Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms)
                });
                foreach (RegistryHive hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
                    foreach (RegistryView view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
                        ReadAppPaths(paths, hive, view);
                cachedLaunchers = paths;
                refreshAfter = DateTime.UtcNow.AddMinutes(2);
                return paths;
            }
        }

        internal static Dictionary<string, string> ReadShortcutTargets(IEnumerable<string> directories)
        {
            var paths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            object shell = null;
            try
            {
                var type = Type.GetTypeFromProgID("WScript.Shell", false);
                if (type == null) return paths;
                shell = Activator.CreateInstance(type);
                var folders = new Stack<string>(directories.Reverse().Where(path => !string.IsNullOrEmpty(path)));
                while (folders.Count > 0)
                {
                    string directory = folders.Pop();
                    if (!IsLocalPath(directory) || string.Equals(Path.GetFileName(directory), "Startup", StringComparison.OrdinalIgnoreCase))
                        continue;
                    try
                    {
                        if ((File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0) continue;
                        foreach (var child in Directory.GetDirectories(directory).Reverse()) folders.Push(child);
                        foreach (var link in Directory.GetFiles(directory, "*.lnk"))
                            ReadShortcut(paths, shell, link);
                    }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                    catch (SecurityException) { }
                }
            }
            catch (COMException) { }
            catch (UnauthorizedAccessException) { }
            catch (SecurityException) { }
            finally { ReleaseCom(shell); }
            return paths;
        }

        private static void ReadShortcut(Dictionary<string, string> paths, object shell, string link)
        {
            string label = Path.GetFileNameWithoutExtension(link);
            if (label.StartsWith("Uninstall", StringComparison.OrdinalIgnoreCase)
                || label.StartsWith("Repair", StringComparison.OrdinalIgnoreCase)) return;
            object shortcut = null;
            try
            {
                if ((File.GetAttributes(link) & FileAttributes.ReparsePoint) != 0) return;
                shortcut = shell.GetType().InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null,
                    shell, new object[] { link });
                if (shortcut == null) return;
                string target = shortcut.GetType().InvokeMember("TargetPath", BindingFlags.GetProperty, null,
                    shortcut, null) as string;
                AddLauncher(paths, target, label);
            }
            catch (TargetInvocationException) { }
            catch (COMException) { }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (SecurityException) { }
            finally { ReleaseCom(shortcut); }
        }

        private static void ReadAppPaths(Dictionary<string, string> paths, RegistryHive hive, RegistryView view)
        {
            try
            {
                using (var root = RegistryKey.OpenBaseKey(hive, view))
                using (var registered = root.OpenSubKey(AppPathsKey))
                {
                    if (registered == null) return;
                    foreach (var name in registered.GetSubKeyNames())
                    {
                        try
                        {
                            using (var entry = registered.OpenSubKey(name))
                                if (entry != null) AddLauncher(paths, entry.GetValue(null) as string, null);
                        }
                        catch (IOException) { }
                        catch (UnauthorizedAccessException) { }
                        catch (SecurityException) { }
                    }
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (SecurityException) { }
        }

        private static void AddLauncher(Dictionary<string, string> paths, string target, string label)
        {
            if (string.IsNullOrWhiteSpace(target)) return;
            try
            {
                string path = Environment.ExpandEnvironmentVariables(target.Trim().Trim('"'));
                if (!IsLocalPath(path) || !path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                    return;

                path = Path.GetFullPath(path);
                string name = Path.GetFileNameWithoutExtension(path);
                if (Desktop.IsProtected(path) || IsHelper(name) || paths.ContainsKey(path)) return;
                paths.Add(path, string.IsNullOrWhiteSpace(label) ? name : label);
            }
            catch (ArgumentException) { }
            catch (IOException) { }
            catch (NotSupportedException) { }
            catch (SecurityException) { }
        }

        private static bool IsLocalPath(string path)
        {
            if (path.Length < 3 || path[1] != ':' || (path[2] != '\\' && path[2] != '/')) return false;
            try
            {
                var type = new DriveInfo(path.Substring(0, 3)).DriveType;
                return type == DriveType.Fixed || type == DriveType.Removable;
            }
            catch (ArgumentException) { return false; }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
            catch (SecurityException) { return false; }
        }

        private static bool IsHelper(string name)
        {
            return name.EndsWith("helper", StringComparison.OrdinalIgnoreCase)
                || name.EndsWith("service", StringComparison.OrdinalIgnoreCase)
                || name.EndsWith("updater", StringComparison.OrdinalIgnoreCase)
                || name.EndsWith("crashhandler", StringComparison.OrdinalIgnoreCase)
                || name.StartsWith("unins", StringComparison.OrdinalIgnoreCase)
                || name.EndsWith("uninstall", StringComparison.OrdinalIgnoreCase);
        }

        private static void ReleaseCom(object value)
        {
            if (value != null && Marshal.IsComObject(value)) Marshal.ReleaseComObject(value);
        }
    }
}
