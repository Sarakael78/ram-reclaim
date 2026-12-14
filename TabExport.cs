using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace RamReclaim
{
    internal sealed class ExportTable
    {
        private static readonly Regex CsvName = new Regex(@"\A[A-Za-z0-9][A-Za-z0-9 _-]{0,79}\.csv\z",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex DeviceName = new Regex(@"\A(?:CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])\.csv\z",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex SignedNumber = new Regex(@"\A[+-][0-9]+(?:\.[0-9]+)?(?:[Ee][+-]?[0-9]+)?\z",
            RegexOptions.CultureInvariant);
        private readonly string[] headings;
        private readonly List<string[]> rows = new List<string[]>();

        internal ExportTable(string fileName, string[] headings)
        {
            if (string.IsNullOrEmpty(fileName) || !CsvName.IsMatch(fileName) || DeviceName.IsMatch(fileName))
                throw new ArgumentException("Use a plain, safe CSV entry name.", "fileName");
            if (headings == null || headings.Length == 0)
                throw new ArgumentException("An export table needs at least one column.", "headings");

            FileName = fileName;
            this.headings = (string[])headings.Clone();
        }

        internal string FileName { get; private set; }

        internal void Add(params string[] cells)
        {
            if (cells == null || cells.Length != headings.Length)
                throw new ArgumentException("The export row must have one cell per column.", "cells");
            rows.Add((string[])cells.Clone());
        }

        internal void WriteCsv(Stream output)
        {
            using (var writer = new StreamWriter(output, new UTF8Encoding(true, true), 1024, true) { NewLine = "\r\n" })
            {
                WriteRow(writer, headings);
                foreach (var row in rows) WriteRow(writer, row);
            }
        }

        private static void WriteRow(TextWriter writer, string[] cells)
        {
            for (int index = 0; index < cells.Length; index++)
            {
                if (index != 0) writer.Write(',');
                writer.Write('"');
                writer.Write(SpreadsheetText(cells[index] ?? "").Replace("\"", "\"\""));
                writer.Write('"');
            }
            writer.WriteLine();
        }

        private static string SpreadsheetText(string value)
        {
            int first = 0;
            bool leadingControl = false;
            while (first < value.Length)
            {
                char current = value[first];
                if (char.IsControl(current)) leadingControl = true;
                else if (!char.IsWhiteSpace(current) && char.GetUnicodeCategory(current) != UnicodeCategory.Format)
                    break;
                first++;
            }

            if (leadingControl) return "'" + value;
            if (first == value.Length) return value;

            char prefix = value[first];
            if (prefix == '=' || prefix == '@' || prefix == '\uFF1D' || prefix == '\uFF20'
                || prefix == '\uFF0B' || prefix == '\uFF0D')
                return "'" + value;

            if ((prefix == '+' || prefix == '-') && !SignedNumber.IsMatch(value.Substring(first).TrimEnd(' ')))
                return "'" + value;

            return value;
        }
    }

    internal static class TabExport
    {
        internal static void Write(string destination, IEnumerable<ExportTable> tables)
        {
            Write(destination, tables, null);
        }

        internal static void Write(string destination, IEnumerable<ExportTable> tables, FileInfo reviewedDestination)
        {
            if (string.IsNullOrWhiteSpace(destination) || !Path.IsPathRooted(destination))
                throw new ArgumentException("Choose a full local destination for the ZIP export.", "destination");
            if (tables == null) throw new ArgumentNullException("tables");

            var root = Path.GetPathRoot(destination);
            if (root == null || root.Length != 3 || root[1] != ':' || new DriveInfo(root).DriveType == DriveType.Network)
                throw new ArgumentException("Choose a local destination for the ZIP export.", "destination");
            var fullPath = Path.GetFullPath(destination);

            var entries = tables.ToList();
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (entries.Count == 0 || entries.Any(table => table == null || !names.Add(table.FileName)))
                throw new ArgumentException("Use at least one export table and a distinct CSV name for each table.", "tables");

            if (reviewedDestination != null) CheckReviewedFile(fullPath, reviewedDestination);

            var staging = Path.Combine(Path.GetDirectoryName(fullPath), ".ram-reclaim-" + Guid.NewGuid().ToString("N") + ".tmp");
            bool stagingOwned = false;
            try
            {
                using (var stream = new FileStream(staging, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    stagingOwned = true;
                    using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, true))
                    {
                        foreach (var table in entries)
                        {
                            var entry = zip.CreateEntry(table.FileName, CompressionLevel.Optimal);
                            using (var contents = entry.Open()) table.WriteCsv(contents);
                        }
                    }
                    stream.Flush(true);
                }

                if (reviewedDestination == null) File.Move(staging, fullPath);
                else
                {
                    CheckReviewedFile(fullPath, reviewedDestination);
                    File.Replace(staging, fullPath, null);
                }
                stagingOwned = false;
            }
            finally
            {
                if (stagingOwned) File.Delete(staging);
            }
        }

        private static void CheckReviewedFile(string path, FileInfo reviewed)
        {
            if (!string.Equals(path, reviewed.FullName, StringComparison.OrdinalIgnoreCase) || !reviewed.Exists
                || (reviewed.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("The reviewed export destination is unavailable. Select and review it again.");

            var current = new FileInfo(path);
            if (!current.Exists || (current.Attributes & FileAttributes.ReparsePoint) != 0
                || current.Length != reviewed.Length || current.LastWriteTimeUtc != reviewed.LastWriteTimeUtc
                || current.CreationTimeUtc != reviewed.CreationTimeUtc)
                throw new IOException("The export destination changed after review. Select and review it again.");
        }
    }
}
