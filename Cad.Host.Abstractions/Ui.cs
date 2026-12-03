using System;
using System.Collections.Generic;

namespace Cad.Host
{
    /// <summary>
    /// Giao diện: hộp thoại/palette dùng WPF (đối tượng truyền vào là System.Windows.Window / UIElement, khai báo kiểu object
    /// để project API không phụ thuộc WPF), ribbon mô tả bằng dữ liệu.
    /// </summary>
    public interface IUiService
    {
        /// <summary>Hiện hộp thoại WPF (System.Windows.Window) dạng modal, gắn với cửa sổ CAD.</summary>
        bool? ShowModal(object window);
        void ShowModeless(object window);
        IPaletteService Palettes { get; }
        IRibbonService Ribbon { get; }
        /// <summary>Hiện thông báo dạng hộp thoại.</summary>
        void Alert(string message);

        /// <summary>Trả focus về vùng vẽ — gọi trước khi hỏi điểm/đối tượng từ palette hoặc cửa sổ.</summary>
        void FocusDrawing();
    }

    public enum PaletteSide { Left, Right }

    public interface IPaletteService
    {
        /// <summary>Đăng ký một tab; <paramref name="createControl"/> trả về System.Windows.UIElement.</summary>
        void RegisterTab(string key, string title, Func<object> createControl, PaletteSide side = PaletteSide.Left);
        void ShowTab(string key);
        bool IsVisible(PaletteSide side);
        /// <summary>Mở palette lúc khởi động, dock trái, chọn sẵn tab.</summary>
        void ShowOnStartup(string defaultTabKey);
    }

    public sealed class RibbonButtonDefinition
    {
        public string Text { get; init; } = string.Empty;
        public string Command { get; init; } = string.Empty;
        public string Tooltip { get; init; } = string.Empty;
        /// <summary>System.Windows.Media.ImageSource 16×16 (hoặc null).</summary>
        public object? SmallImage { get; init; }
        /// <summary>ImageSource 32×32 cho nút lớn (hoặc null).</summary>
        public object? LargeImage { get; init; }
        public bool Large { get; init; }
    }

    public sealed class RibbonPanelDefinition
    {
        public string Id { get; init; } = string.Empty;
        public string Title { get; init; } = string.Empty;
        public RibbonButtonDefinition? LargeButton { get; init; }
        /// <summary>Các cột nút nhỏ xếp chồng (mỗi cột tối đa 3 nút).</summary>
        public IReadOnlyList<IReadOnlyList<RibbonButtonDefinition>> Stacks { get; init; } = Array.Empty<IReadOnlyList<RibbonButtonDefinition>>();
    }

    public sealed class RibbonTabDefinition
    {
        public string Id { get; init; } = string.Empty;
        public string Title { get; init; } = string.Empty;
        public IReadOnlyList<RibbonPanelDefinition> Panels { get; init; } = Array.Empty<RibbonPanelDefinition>();
    }

    public interface IRibbonService
    {
        /// <summary>Tạo/thay tab ribbon (cùng Id thì thay thế). Nền CAD tự chờ ribbon sẵn sàng.</summary>
        void AddOrReplaceTab(RibbonTabDefinition tab);
        void RemoveTab(string id);
        void ActivateTab(string id);
    }

    // =====================================================================
    // Lệnh & module
    // =====================================================================

    [Flags]
    public enum CadCommandOptions
    {
        None = 0,
        /// <summary>Lệnh nhận lựa chọn có sẵn (pickfirst).</summary>
        UsePickSet = 1,
        /// <summary>Lệnh chạy ở ngữ cảnh ứng dụng (mở/đóng tài liệu…).</summary>
        Session = 2,
        /// <summary>Cho phép gọi trong lúc lệnh khác đang chạy (transparent).</summary>
        Transparent = 4,
        /// <summary>Lệnh chỉ đọc bản vẽ, không ghi UNDO.</summary>
        NoUndoMarker = 8
    }

    /// <summary>
    /// Đánh dấu một phương thức (public, không tham số) là lệnh CAD. Nền CAD tự đăng ký khi nạp module —
    /// thay cho [CommandMethod] của AutoCAD.
    /// </summary>
    [AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
    public sealed class CadCommandAttribute : Attribute
    {
        public CadCommandAttribute(string name, CadCommandOptions options = CadCommandOptions.None)
        {
            Name = name;
            Options = options;
        }

        public string Name { get; }
        public CadCommandOptions Options { get; }
        public string Group { get; set; } = "MASTERCAD";
    }

    /// <summary>Một module plugin: khởi tạo, đăng ký palette, khai báo ribbon.</summary>
    public interface ICadModule
    {
        string Name { get; }
        void Initialize(ICadHost host);
        IEnumerable<RibbonTabDefinition> GetRibbonTabs();
        void Terminate();
    }

    /// <summary>Khai báo lớp module của assembly: [assembly: CadModule(typeof(MyModule))].</summary>
    [AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
    public sealed class CadModuleAttribute : Attribute
    {
        public CadModuleAttribute(Type moduleType) => ModuleType = moduleType;
        public Type ModuleType { get; }
    }
}
