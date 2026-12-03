using System;
using System.Collections.Generic;

namespace Cad.Host
{
    public enum PromptStatus { OK, Cancel, None, Keyword, Error }

    public sealed class PointPrompt
    {
        public string Message { get; init; } = string.Empty;
        /// <summary>Điểm gốc (WCS) để vẽ đường cao su; null = không có.</summary>
        public Point3? BasePoint { get; init; }
        public bool AllowNone { get; init; }
        public IReadOnlyList<string> Keywords { get; init; } = Array.Empty<string>();
        public string? DefaultKeyword { get; init; }
    }

    public readonly record struct PointResult(PromptStatus Status, Point3 Point, string Keyword = "")
    {
        public bool IsOk => Status == PromptStatus.OK;
    }

    public sealed class EntityPrompt
    {
        public string Message { get; init; } = string.Empty;
        public bool AllowNone { get; init; }
        /// <summary>Chỉ nhận các loại này (rỗng = mọi loại).</summary>
        public IReadOnlyList<CadEntityKind> AllowedKinds { get; init; } = Array.Empty<CadEntityKind>();
        public string RejectMessage { get; init; } = "\nĐối tượng không đúng loại.";
        public IReadOnlyList<string> Keywords { get; init; } = Array.Empty<string>();
    }

    public readonly record struct EntityResult(PromptStatus Status, CadEntityId Id, Point3 PickedPoint, string Keyword = "")
    {
        public bool IsOk => Status == PromptStatus.OK;
    }

    public sealed class SelectionPrompt
    {
        public string Message { get; init; } = string.Empty;
        /// <summary>Lọc theo loại (rỗng = mọi loại).</summary>
        public IReadOnlyList<CadEntityKind> AllowedKinds { get; init; } = Array.Empty<CadEntityKind>();
        public IReadOnlyList<string> Keywords { get; init; } = Array.Empty<string>();
    }

    public readonly record struct SelectionResult(PromptStatus Status, IReadOnlyList<CadEntityId> Ids, string Keyword = "")
    {
        public bool IsOk => Status == PromptStatus.OK && Ids.Count > 0;
    }

    public readonly record struct KeywordResult(PromptStatus Status, string Keyword)
    {
        public bool IsOk => Status == PromptStatus.OK;
    }

    public readonly record struct NumberResult(PromptStatus Status, double Value)
    {
        public bool IsOk => Status == PromptStatus.OK;
    }

    public readonly record struct TextResult(PromptStatus Status, string Value)
    {
        public bool IsOk => Status == PromptStatus.OK;
    }

    /// <summary>Kết quả kéo thả bản xem trước: ma trận đặt (WCS) từ vị trí dựng tại gốc.</summary>
    public readonly record struct PlacementResult(PromptStatus Status, Matrix4 Transform, Point3 InsertionPoint)
    {
        public bool IsOk => Status == PromptStatus.OK;
    }

    /// <summary>Dòng lệnh & nhập liệu. Mọi điểm vào/ra đều ở WCS — bản cài đặt tự đổi UCS.</summary>
    public interface ICadEditor
    {
        void WriteMessage(string message);

        PointResult GetPoint(PointPrompt prompt);
        PointResult GetPoint(string message);
        EntityResult GetEntity(EntityPrompt prompt);
        EntityResult GetEntity(string message);
        SelectionResult GetSelection(SelectionPrompt prompt);
        /// <summary>Lựa chọn có sẵn trước khi gọi lệnh (pickfirst); rỗng nếu không có.</summary>
        IReadOnlyList<CadEntityId> GetImpliedSelection();
        void SetImpliedSelection(IReadOnlyList<CadEntityId> ids);

        KeywordResult GetKeyword(string message, IReadOnlyList<string> keywords, string? defaultKeyword = null, bool allowNone = true);
        NumberResult GetDouble(string message, double defaultValue, bool allowNone = true, bool allowZero = true, bool allowNegative = false);
        NumberResult GetDistance(string message, double defaultValue, Point3? basePoint = null);
        (PromptStatus Status, int Value) GetInteger(string message, int defaultValue, bool allowNone = true);
        TextResult GetString(string message, string defaultValue = "", bool allowSpaces = true);

        /// <summary>
        /// Kéo thả các entity vừa dựng tại gốc toạ độ theo con trỏ (có từ khoá xoay 90°), đặt theo UCS hiện hành.
        /// Không tự biến đổi entity — gọi ICadTransaction.Transform với kết quả trả về.
        /// </summary>
        PlacementResult DragPlacement(IReadOnlyList<CadEntityId> builtAtOrigin, string message, bool allowRotate90 = true);

        /// <summary>Ma trận UCS → WCS hiện hành.</summary>
        Matrix4 CurrentUcs { get; }
        /// <summary>Trục Z của UCS hiện hành trong WCS.</summary>
        Vector3 UcsZAxis { get; }

        void Regen();
        void UpdateScreen();
        void ZoomTo(Extents3 extents);
    }
}
