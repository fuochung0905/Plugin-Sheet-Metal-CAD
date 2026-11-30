using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace AutoCAD.Shared.Utils
{
    public static class CsvExporter
    {
        public static void Export(string filePath, string title, string[] headers, List<string[]> rows)
        {
            var sb = new StringBuilder();
            if (!string.IsNullOrEmpty(title))
            {
                sb.AppendLine($"\"{Escape(title)}\"");
                sb.AppendLine();
            }

            // Headers
            sb.AppendLine(string.Join(",", EscapeArray(headers)));

            // Rows
            foreach (var row in rows)
            {
                sb.AppendLine(string.Join(",", EscapeArray(row)));
            }

            // Write with UTF-8 BOM for Microsoft Excel compatibility
            File.WriteAllText(filePath, sb.ToString(), new UTF8Encoding(true));
        }

        private static string[] EscapeArray(string[] items)
        {
            var escaped = new string[items.Length];
            for (int i = 0; i < items.Length; i++)
            {
                escaped[i] = $"\"{Escape(items[i])}\"";
            }
            return escaped;
        }

        private static string Escape(string text)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            return text.Replace("\"", "\"\"");
        }
    }
}
