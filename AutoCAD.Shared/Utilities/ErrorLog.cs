using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;

namespace AutoCAD.Shared.Utils
{
    /// <summary>
    /// Nhật ký lỗi bị "nuốt" (try/catch dự phòng) — ghi vào %AppData%\MasterCAD\logs\mastercad-yyyyMMdd.log
    /// để khi người dùng báo lỗi có dấu vết. Không bao giờ ném ngoại lệ; cùng một lỗi tại cùng một chỗ chỉ ghi 1 lần/phút.
    /// </summary>
    public static class ErrorLog
    {
        private const long MaximumFileBytes = 5L * 1024 * 1024;
        private static readonly object SyncRoot = new();
        private static readonly Dictionary<string, DateTime> LastWrittenAt = new(StringComparer.Ordinal);

        public static string LogFolder => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MasterCAD", "logs");

        public static string CurrentLogPath => Path.Combine(LogFolder, $"mastercad-{DateTime.Now:yyyyMMdd}.log");

        /// <summary>Ghi lỗi kèm vị trí gọi (tên file, hàm, dòng được trình biên dịch tự điền).</summary>
        public static void Write(
            string context,
            Exception exception,
            [CallerMemberName] string memberName = "",
            [CallerFilePath] string filePath = "",
            [CallerLineNumber] int lineNumber = 0)
        {
            try
            {
                string location = $"{Path.GetFileName(filePath)}:{lineNumber} {memberName}";
                string throttleKey = $"{location}|{exception.GetType().FullName}|{exception.Message}";
                var now = DateTime.Now;
                lock (SyncRoot)
                {
                    if (LastWrittenAt.TryGetValue(throttleKey, out var lastTime) && (now - lastTime).TotalSeconds < 60) return;
                    LastWrittenAt[throttleKey] = now;
                    if (LastWrittenAt.Count > 2000) LastWrittenAt.Clear();

                    Directory.CreateDirectory(LogFolder);
                    string path = CurrentLogPath;
                    if (File.Exists(path) && new FileInfo(path).Length > MaximumFileBytes) return;
                    var builder = new StringBuilder();
                    builder.Append(now.ToString("yyyy-MM-dd HH:mm:ss.fff")).Append(" [").Append(context).Append("] ").AppendLine(location);
                    builder.Append("    ").Append(exception.GetType().Name).Append(": ").AppendLine(exception.Message);
                    if (exception.StackTrace != null)
                        foreach (var stackLine in exception.StackTrace.Split('\n'))
                            if (stackLine.Trim().Length > 0) builder.Append("      ").AppendLine(stackLine.Trim());
                    File.AppendAllText(path, builder.ToString(), Encoding.UTF8);
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
