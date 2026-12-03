using System;
using System.Runtime.CompilerServices;

namespace AutoCAD.Shared.Utils
{
    /// <summary>Giữ tương thích mã cũ — nhật ký lỗi thật nằm ở Cad.Host.Diagnostics.ErrorLog (API riêng).</summary>
    public static class ErrorLog
    {
        public static string LogFolder => Cad.Host.Diagnostics.ErrorLog.LogFolder;
        public static string CurrentLogPath => Cad.Host.Diagnostics.ErrorLog.CurrentLogPath;

        public static void Write(string context, Exception exception,
            [CallerMemberName] string memberName = "", [CallerFilePath] string filePath = "", [CallerLineNumber] int lineNumber = 0) =>
            Cad.Host.Diagnostics.ErrorLog.Write(context, exception, memberName, filePath, lineNumber);
    }
}
