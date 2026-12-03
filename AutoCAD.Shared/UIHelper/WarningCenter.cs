using System;
using System.Collections.Generic;
using Autodesk.AutoCAD.DatabaseServices;

namespace AutoCAD.Shared.UI
{
    /// <summary>Một cảnh báo kỹ thuật (bu lông ngắn, cánh chấn ngắn, đoạn cắt quá dài...) kèm đối tượng liên quan.</summary>
    public sealed class EngineeringWarning
    {
        public DateTime Time { get; init; } = DateTime.Now;
        public string Source { get; init; } = string.Empty;
        public string Message { get; init; } = string.Empty;
        public ObjectId EntityId { get; init; } = ObjectId.Null;
        public string Display => $"{Time:HH:mm} [{Source}] {Message}";
    }

    /// <summary>
    /// Kho cảnh báo dùng chung: mọi lệnh đẩy cảnh báo vào đây thay vì chỉ in ra dòng lệnh (dễ trôi mất).
    /// Palette "Cây cấu kiện" hiển thị danh sách; bấm vào cảnh báo để chọn & zoom tới đối tượng.
    /// </summary>
    public static class WarningCenter
    {
        private const int MaximumWarnings = 300;
        private static readonly List<EngineeringWarning> Items = new();

        public static event EventHandler? Changed;

        public static IReadOnlyList<EngineeringWarning> All => Items;

        public static void Add(string source, string message, ObjectId entityId = default)
        {
            if (string.IsNullOrWhiteSpace(message)) return;
            Items.Insert(0, new EngineeringWarning { Source = source, Message = message.Trim(), EntityId = entityId });
            if (Items.Count > MaximumWarnings) Items.RemoveRange(MaximumWarnings, Items.Count - MaximumWarnings);
            Changed?.Invoke(null, EventArgs.Empty);
        }

        public static void AddRange(string source, IEnumerable<string> messages, ObjectId entityId = default)
        {
            foreach (var message in messages) Add(source, message, entityId);
        }

        public static void Clear()
        {
            Items.Clear();
            Changed?.Invoke(null, EventArgs.Empty);
        }
    }
}
