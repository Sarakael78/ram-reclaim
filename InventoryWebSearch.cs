using System;
using System.Linq;

namespace RamReclaim
{
    internal static class InventoryWebSearch
    {
        internal static bool CanSearch(string subject)
        {
            if (string.IsNullOrWhiteSpace(subject) || subject.Length > 256
                || string.Equals(subject, "Unknown", StringComparison.OrdinalIgnoreCase)) return false;
            return subject.All(character => char.IsLetterOrDigit(character) || " ._+-(),$".IndexOf(character) >= 0)
                && subject.Any(char.IsLetterOrDigit);
        }

        internal static string BuildUrl(string subject, string context)
        {
            if (!CanSearch(subject)) throw new ArgumentException("The selected item has no searchable name.", "subject");
            if (context != "Windows service" && context != "Windows process")
                throw new ArgumentException("The search requires a Windows inventory context.", "context");

            return "https://www.google.com/search?q=" + Uri.EscapeDataString(subject.Trim() + " " + context);
        }

        internal static void Open(string subject, string context)
        {
            StandardWorkloadProcess.OpenWebAddress(BuildUrl(subject, context));
        }
    }
}
