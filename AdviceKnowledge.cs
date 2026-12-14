using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace RamReclaim
{
    internal sealed class KnowledgeStore
    {
        private const int MaximumFileBytes = 1024 * 1024;
        private const int MaximumEntriesPerCategory = 1000;
        private const string EmptyFile = "{\r\n  \"schemaVersion\": 1,\r\n  \"processes\": [],\r\n  \"services\": []\r\n}\r\n";
        private static readonly Encoding Utf8 = new UTF8Encoding(false, true);
        private readonly object reloadGate = new object();
        private volatile KnowledgeSnapshot current = new KnowledgeSnapshot(
            new Dictionary<string, KnowledgeEntry>(), new Dictionary<string, KnowledgeEntry>());

        internal KnowledgeStore(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("A knowledge file path is required.", "path");
            FilePath = Path.GetFullPath(path);
        }

        internal string FilePath { get; private set; }
        internal KnowledgeSnapshot Current { get { return current; } }

        internal void EnsureFile()
        {
            if (File.Exists(FilePath)) return;
            string folder = Path.GetDirectoryName(FilePath);
            Directory.CreateDirectory(folder);
            string temporary = Path.Combine(folder, ".ram-reclaim-knowledge-" + Guid.NewGuid().ToString("N") + ".tmp");
            bool created = false;
            try
            {
                using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    created = true;
                    byte[] content = Utf8.GetBytes(EmptyFile);
                    stream.Write(content, 0, content.Length);
                    stream.Flush(true);
                }
                try
                {
                    File.Move(temporary, FilePath);
                    created = false;
                }
                catch (IOException)
                {
                    if (!File.Exists(FilePath)) throw;
                }
            }
            finally
            {
                if (created) File.Delete(temporary);
            }
        }

        internal void Reload()
        {
            lock (reloadGate)
            {
                string document;
                using (var stream = new FileStream(FilePath, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    if (stream.Length > MaximumFileBytes)
                        throw new InvalidDataException("The knowledge file exceeds 1 MiB.");
                    using (var reader = new StreamReader(stream, Utf8, true))
                        document = reader.ReadToEnd();
                }
                current = Parse(document);
            }
        }

        private static KnowledgeSnapshot Parse(string document)
        {
            object parsed;
            try
            {
                parsed = new JavaScriptSerializer { MaxJsonLength = MaximumFileBytes, RecursionLimit = 12 }
                    .DeserializeObject(document);
            }
            catch (ArgumentException error) { throw new InvalidDataException("The knowledge file contains invalid JSON.", error); }
            catch (InvalidOperationException error) { throw new InvalidDataException("The knowledge file contains invalid JSON.", error); }
            var root = parsed as Dictionary<string, object>;
            object version;
            if (root == null || root.Count != 3 || !root.TryGetValue("schemaVersion", out version)
                || !(version is int) || (int)version != 1)
                throw new InvalidDataException("The knowledge file must have schemaVersion 1 and contain processes and services arrays.");
            return new KnowledgeSnapshot(ReadEntries(root, "processes", true), ReadEntries(root, "services", false));
        }

        private static Dictionary<string, KnowledgeEntry> ReadEntries(Dictionary<string, object> root, string category, bool process)
        {
            object entries;
            if (!root.TryGetValue(category, out entries) || !(entries is object[]))
                throw new InvalidDataException("The " + category + " field must be an array.");
            var array = (object[])entries;
            if (array.Length > MaximumEntriesPerCategory)
                throw new InvalidDataException("The " + category + " array exceeds 1,000 entries.");
            var result = new Dictionary<string, KnowledgeEntry>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < array.Length; i++)
            {
                string position = category + " entry " + (i + 1);
                var entry = array[i] as Dictionary<string, object>;
                if (entry == null || (entry.Count != 3 && (entry.Count != 4 || !entry.ContainsKey("source"))))
                    throw new InvalidDataException(position + " must contain name, purpose and impact, and may contain source.");
                string name = ReadText(entry, "name", 256, position);
                if (!IsName(name, process))
                    throw new InvalidDataException(position + " must name one process or service without a file path.");
                if (process) name = KnowledgeSnapshot.ProcessName(name);
                if (result.ContainsKey(name))
                    throw new InvalidDataException(position + " repeats an earlier name.");
                string purpose = ReadText(entry, "purpose", 2048, position);
                string impact = ReadText(entry, "impact", 2048, position);
                result.Add(name, new KnowledgeEntry(purpose, impact, ReadSource(entry, position)));
            }
            return result;
        }

        private static string ReadText(Dictionary<string, object> entry, string field, int maximum, string position)
        {
            object value;
            if (!entry.TryGetValue(field, out value) || !(value is string))
                throw new InvalidDataException(position + " requires a " + field + " string.");
            var text = (string)value;
            if (string.IsNullOrWhiteSpace(text) || text.Length > maximum)
                throw new InvalidDataException(position + " has a " + field + " outside the allowed length.");
            return text.Trim();
        }

        private static bool IsName(string name, bool process)
        {
            string normalised = process ? KnowledgeSnapshot.ProcessName(name) : name;
            if (normalised.Length == 0 || normalised == "." || normalised == ".."
                || name.IndexOfAny(new[] { '\\', '/' }) >= 0) return false;
            foreach (char character in name)
                if (char.IsControl(character)) return false;
            return !process || name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;
        }

        private static string ReadSource(Dictionary<string, object> entry, string position)
        {
            object source;
            if (!entry.TryGetValue("source", out source)) return null;
            var text = source as string;
            Uri uri;
            if (text != null && text.Length <= 2048 && string.IsNullOrWhiteSpace(text)) return null;
            if (text == null || text.Length > 2048 || !Uri.TryCreate(text.Trim(), UriKind.Absolute, out uri)
                || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp)
                || string.IsNullOrEmpty(uri.Host) || !string.IsNullOrEmpty(uri.UserInfo))
                throw new InvalidDataException(position + " must use an absolute HTTP or HTTPS source URL without credentials.");
            return uri.AbsoluteUri;
        }
    }

    internal sealed class KnowledgeSnapshot
    {
        private readonly Dictionary<string, KnowledgeEntry> processes;
        private readonly Dictionary<string, KnowledgeEntry> services;

        internal KnowledgeSnapshot(IDictionary<string, KnowledgeEntry> processes, IDictionary<string, KnowledgeEntry> services)
        {
            this.processes = new Dictionary<string, KnowledgeEntry>(processes, StringComparer.OrdinalIgnoreCase);
            this.services = new Dictionary<string, KnowledgeEntry>(services, StringComparer.OrdinalIgnoreCase);
        }

        internal int Count { get { return processes.Count + services.Count; } }

        internal KnowledgeEntry FindProcess(string name) { return Find(processes, ProcessName(name)); }
        internal KnowledgeEntry FindService(string name) { return Find(services, (name ?? "").Trim()); }

        internal static string ProcessName(string name)
        {
            name = (name ?? "").Trim();
            if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                name = name.Substring(0, name.Length - 4).TrimEnd();
            return name;
        }

        private static KnowledgeEntry Find(Dictionary<string, KnowledgeEntry> entries, string name)
        {
            KnowledgeEntry result;
            return entries.TryGetValue(name, out result) ? result : null;
        }
    }

    internal sealed class KnowledgeEntry
    {
        internal KnowledgeEntry(string purpose, string impact, string source)
        {
            Guidance = purpose + Environment.NewLine + Environment.NewLine + impact;
            Source = source;
        }

        internal string Guidance { get; private set; }
        internal string Source { get; private set; }
    }
}
