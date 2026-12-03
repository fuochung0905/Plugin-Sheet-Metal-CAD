using System;
using System.Collections.Generic;

namespace Cad.Host
{
    /// <summary>Điểm vào API: nền CAD gán <see cref="Current"/> khi khởi động (Cad.Host.AutoCAD, Cad.Host.VinaCad…).</summary>
    public static class CadHost
    {
        private static ICadHost? _current;

        public static ICadHost Current => _current ?? throw new InvalidOperationException("Chưa khởi tạo nền CAD (CadHost.Initialize).");
        public static bool IsInitialized => _current != null;
        public static void Initialize(ICadHost host) => _current = host ?? throw new ArgumentNullException(nameof(host));

        /// <summary>Tài liệu đang mở (null nếu không có).</summary>
        public static ICadDocument? ActiveDocument => _current?.ActiveDocument;
    }

    public interface ICadHost
    {
        /// <summary>Tên nền CAD, vd "AutoCAD 2026".</summary>
        string ProductName { get; }
        ICadDocument? ActiveDocument { get; }
        IReadOnlyList<ICadDocument> Documents { get; }
        ISolidFactory Solids { get; }
        IUiService Ui { get; }

        /// <summary>Mở một bản vẽ khác chỉ để đọc (vd so sánh BOM với phiên bản cũ).</summary>
        ICadDatabase OpenDrawingForRead(string filePath);

        /// <summary>
        /// Chặn dời/xoay/đối xứng (MOVE/ROTATE/MIRROR…) đối tượng khi hàm trả về lý do (khác null).
        /// Dùng cho cụm đã phát hành. Trả IDisposable để huỷ đăng ký.
        /// </summary>
        IDisposable RegisterTransformGuard(Func<ICadDatabase, CadEntityId, string?> blockReason);
        /// <summary>Tạm bỏ qua mọi guard (khi chính plugin cần dời đối tượng). Dispose để bật lại.</summary>
        IDisposable SuspendTransformGuards();

        event EventHandler<CadDocumentEventArgs>? DocumentActivated;
        event EventHandler<CadDocumentEventArgs>? DocumentClosing;
        /// <summary>Lệnh của plugin báo "bản vẽ vừa thay đổi" để giao diện (palette, cây cấu kiện) làm mới.</summary>
        event EventHandler<string>? ModelChanged;
        void NotifyModelChanged(string source);
    }

    /// <summary>Một cơ sở dữ liệu bản vẽ (tài liệu đang mở hoặc file đọc phụ).</summary>
    public interface ICadDatabase : IDisposable
    {
        string FilePath { get; }
        ICadTransaction StartTransaction();
        /// <summary>Giao dịch chỉ đọc, nhẹ (không ghi UNDO).</summary>
        ICadTransaction StartReadTransaction();
    }

    public interface ICadDocument : ICadDatabase
    {
        string Name { get; }
        ICadEditor Editor { get; }
        /// <summary>Khoá tài liệu khi ghi từ palette/hộp thoại không phải lệnh.</summary>
        IDisposable Lock();
        object? GetVariable(string name);
        void SetVariable(string name, object value);
        /// <summary>Đơn vị chèn (INSUNITS): 4 = mm.</summary>
        int InsertionUnits { get; }
        string CommandInProgress { get; }
        /// <summary>Chạy lệnh của nền CAD đồng bộ (vd "_.IMPORT", đường dẫn).</summary>
        void RunCommand(params object[] arguments);
        /// <summary>Gửi chuỗi lệnh chạy bất đồng bộ (sau khi lệnh hiện tại kết thúc).</summary>
        void SendCommand(string commandText);

        IReadOnlyList<string> LayoutNames { get; }
        string CurrentLayout { get; set; }

        ITransientGraphics Transients { get; }
        IPlotService Plot { get; }
        ICadDocumentEvents Events { get; }
    }

    public sealed class CadDocumentEventArgs : EventArgs
    {
        public CadDocumentEventArgs(ICadDocument? document) => Document = document;
        public ICadDocument? Document { get; }
    }

    public sealed class CadCommandEventArgs : EventArgs
    {
        public string CommandName { get; init; } = string.Empty;
        public bool Cancelled { get; init; }
    }

    public sealed class CadObjectEventArgs : EventArgs
    {
        public CadEntityId Id { get; init; }
        public long Handle => Id.Handle;
    }

    public interface ICadDocumentEvents
    {
        event EventHandler<CadCommandEventArgs>? CommandWillStart;
        event EventHandler<CadCommandEventArgs>? CommandEnded;
        event EventHandler<CadObjectEventArgs>? ObjectAppended;
        event EventHandler<CadObjectEventArgs>? ObjectModified;
        event EventHandler<CadObjectEventArgs>? ObjectErased;
        event EventHandler? SelectionChanged;
    }

    /// <summary>Hình vẽ tạm (không lưu vào bản vẽ, không vào UNDO) — vd viền đỏ chi tiết cần cập nhật.</summary>
    public interface ITransientGraphics
    {
        void ShowBoxes(IEnumerable<Extents3> boxes, int colorIndex);
        void ShowPolylines(IEnumerable<IReadOnlyList<Point3>> polylines, int colorIndex);
        void Clear();
        bool HasGraphics { get; }
    }

    public interface IPlotService
    {
        /// <summary>In các layout theo thứ tự ra một file PDF nhiều trang; trả số trang đã in.</summary>
        int PlotLayoutsToPdf(IReadOnlyList<string> layoutNames, string outputPath, Action<string>? reportWarning = null);
    }
}
