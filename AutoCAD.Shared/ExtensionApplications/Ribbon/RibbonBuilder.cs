using System.Windows.Controls;
using System.Windows.Media;
using Autodesk.Windows;

namespace AutoCAD.Shared.Utils
{
    public static partial class RibbonBuilder
    {
        private const string TabSheetMetalId = "TAB_AI_SHEETMETAL";
        private const string TabMechanicalId = "TAB_MECHANICAL_CAD";
        private const string TabMachineFrameId = "TAB_MACHINE_FRAME";
        private const string TabTransmissionId = "TAB_MACHINE_DRIVE";
        private const string TabSystem3dId = "TAB_SYSTEM_3D";

        private static readonly RibbonCommandHandler CommandHandler = new();

        public static void InitializeRibbon()
        {
            if (ComponentManager.Ribbon != null)
            {
                BuildAllRibbonTabs();
            }
            else
            {
                ComponentManager.ItemInitialized += ComponentManager_ItemInitialized;
            }
        }

        public static void BuildRibbonTabs() => BuildAllRibbonTabs();

        private static void ComponentManager_ItemInitialized(object? sender, RibbonItemEventArgs e)
        {
            if (ComponentManager.Ribbon != null)
            {
                ComponentManager.ItemInitialized -= ComponentManager_ItemInitialized;
                BuildAllRibbonTabs();
            }
        }

        public static void BuildAllRibbonTabs()
        {
            var ribbon = ComponentManager.Ribbon;
            if (ribbon == null) return;

            RemoveExistingTab(ribbon, "TAB_CAD_MASTER_2025");
            RemoveExistingTab(ribbon, "TAB_DEEPTECH_3D");
            RemoveExistingTab(ribbon, TabSheetMetalId);
            RemoveExistingTab(ribbon, TabMechanicalId);
            RemoveExistingTab(ribbon, TabMachineFrameId);
            RemoveExistingTab(ribbon, TabTransmissionId);
            RemoveExistingTab(ribbon, TabSystem3dId);

            // 4 Tabs: ưu tiên phần móng & khung máy lên trước theo trình tự dựng máy
            AddMachineFrameTab(ribbon);
            AddMechanicalTab(ribbon);
            AddTransmissionTab(ribbon);
            AddSystem3dTab(ribbon);
        }

        private static void RemoveExistingTab(RibbonControl ribbon, string tabId)
        {
            var existing = ribbon.FindTab(tabId);
            if (existing != null) ribbon.Tabs.Remove(existing);
        }

        // ========================================================
        // TAB 1: AI SHEET METAL
        // ========================================================
        private static void AddSheetMetalTab(RibbonControl ribbon)
        {
            var tab = new RibbonTab
            {
                Title = "AI Sheet Metal",
                Id = TabSheetMetalId
            };
            ribbon.Tabs.Add(tab);

            tab.Panels.Add(BuildPanel(
                "PANEL_SM_LASER", "Tôn & Laser",
                LargeBtn("Laser App", "LASER_APP", RibbonIconHelper.IcoLaser32(),
                    "Mở tab Laser trên PaletteSet (cấu hình vật liệu, khổ tôn, đơn giá, báo giá)"),
                new[]
                {
                    SmallBtn("Làm sạch nét", "LASER_CLEAN", RibbonIconHelper.IcoClean16(),
                        "Dọn nét trùng/vụn (Overkill), nối Polyline khép kín, tách biên dạng ngoài & lỗ khoét, cảnh báo nét hở"),
                    SmallBtn("Trải phẳng", "LASER_UNFOLD", RibbonIconHelper.IcoUnfold16(),
                        "Trải phẳng chi tiết chấn gấp theo K-Factor chuẩn DIN 6935 & vẽ đường tim chấn"),
                    SmallBtn("Xếp phôi 2D", "LASER_NEST", RibbonIconHelper.IcoNest16(),
                        "Xếp phôi tự động 2D lên tấm tôn")
                }));

            tab.Panels.Add(BuildPanel(
                "PANEL_SM_EXPORT", "Xuất & AI",
                null,
                new[]
                {
                    SmallBtn("Xuất DXF", "DXF_EXPORT", RibbonIconHelper.IcoDxf16(),
                        "Xuất file DXF sạch chỉ chứa biên dạng cắt CNC/Laser"),
                    SmallBtn("Trợ lý AI", "CADMASTER", RibbonIconHelper.IcoAi16(),
                        "Mở cửa sổ Trợ lý AI Suite")
                }));
        }

        // ========================================================
        // TAB 2: CƠ KHÍ
        // ========================================================
        private static void AddMechanicalTab(RibbonControl ribbon)
        {
            var tab = new RibbonTab
            {
                Title = "Cơ khí",
                Id = TabMechanicalId
            };
            ribbon.Tabs.Add(tab);

            tab.Panels.Add(BuildPanel(
                "PANEL_MECH_CORE", "Liên kết & Móng",
                LargeBtn("Cơ khí", "MECH_APP", RibbonIconHelper.IcoMech32(),
                    "Mở tab Cơ khí trên PaletteSet"),
                new[]
                {
                    SmallBtn("Bu lông", "BOLT_GEN", RibbonIconHelper.IcoBolt16(),
                        "Chèn cụm bu lông (Hex, Socket, Stud) + đai ốc + vòng đệm 2D/3D"),
                    SmallBtn("Lỗ khoan", "HOLE_GEN", RibbonIconHelper.IcoHole16(),
                        "Tạo lỗ khoan tham số (Through, Blind, Counterbore, Countersink, Tapped) 2D/3D"),
                    SmallBtn("Bản mã", "GUSSET_PLATE", RibbonIconHelper.IcoPlate16(),
                        "Tạo bản mã liên kết kèm mảng lỗ bu lông")
                }));

            tab.Panels.Add(BuildPanel(
                "PANEL_MECH_SHAFT_PIPE", "Thép · Bích · Trục · Ống",
                null,
                new[]
                {
                    SmallBtn("Thép hình", "STEEL_GEN", RibbonIconHelper.IcoSteel16(),
                        "Tạo thép hình H/I, U/C, góc L, thép hộp 2D/3D"),
                    SmallBtn("Mặt bích", "FLANGE_GEN", RibbonIconHelper.IcoFlange16(),
                        "Tạo mặt bích tròn + vòng chia lỗ bu lông PCD"),
                    SmallBtn("Trục bậc", "SHAFT_GEN", RibbonIconHelper.IcoShaft16(),
                        "Tạo trục bậc nhiều đoạn (D x L) kèm đường tâm 2D/3D")
                },
                new[]
                {
                    SmallBtn("Ống SCH40", "PIPE_GEN", RibbonIconHelper.IcoPipe16(),
                        "Tạo đoạn ống công nghiệp DN25–DN200 SCH40"),
                    SmallBtn("Co 90°", "ELBOW_GEN", RibbonIconHelper.IcoElbow16(),
                        "Tạo co hàn 90° R=1.5D")
                }));

            tab.Panels.Add(BuildPanel(
                "PANEL_MECH_DRAFT", "Bản vẽ & Kiểm tra",
                null,
                new[]
                {
                    SmallBtn("Bảng lỗ", "HOLE_CHART", RibbonIconHelper.IcoChart16(),
                        "Gắn tag lỗ (H1, H2...) và xuất bảng tọa độ X, Y, Ø"),
                    SmallBtn("Balloon", "AUTO_BALLOON", RibbonIconHelper.IcoBalloon16(),
                        "Chèn bóng số Balloon đánh số chi tiết lắp ráp"),
                    SmallBtn("Ký hiệu hàn", "WELD_SYMBOL", RibbonIconHelper.IcoWeld16(),
                        "Chèn ký hiệu mối hàn theo đường chuẩn")
                },
                new[]
                {
                    SmallBtn("Đường tâm", "AUTO_CENTERLINE", RibbonIconHelper.IcoCenter16(),
                        "Tự động vẽ đường tâm chữ thập cho đường tròn/cung tròn"),
                    SmallBtn("Ghi KT", "AUTO_DIM", RibbonIconHelper.IcoDim16(),
                        "Tự động ghi kích thước cho biên dạng được chọn"),
                    SmallBtn("Kiểm tra", "DRAWING_CHECK", RibbonIconHelper.IcoCheck16(),
                        "Kiểm tra lỗi bản vẽ (nét trùng, biên dạng hở, đối tượng ở Layer 0)")
                }));

            tab.Panels.Add(BuildPanel(
                "PANEL_MECH_CNC", "Dọn dẹp & CNC",
                null,
                new[]
                {
                    SmallBtn("Sửa thông số", "EDIT_PART_PARAMS", RibbonIconHelper.IcoDim16(),
                        "Chọn cấu kiện đã insert để xem, chỉnh sửa thông số & cập nhật lại hình học"),
                    SmallBtn("Dọn rác", "BATCH_PURGE", RibbonIconHelper.IcoPurge16(),
                        "Dọn rác sâu Block/Layer không dùng"),
                    SmallBtn("Xuất DXF", "DXF_EXPORT", RibbonIconHelper.IcoDxf16(),
                        "Xuất file DXF sạch cho máy cắt CNC")
                }));

            tab.Panels.Add(BuildPanel(
                "PANEL_MECH_STD", "Tiêu chuẩn & Tính toán",
                null,
                new[]
                {
                    SmallBtn("Layer ISO", "ISO_LAYERS", RibbonIconHelper.IcoCheck16(),
                        "Khởi tạo bộ Layer cơ khí chuẩn ISO 128 / ISO 13567"),
                    SmallBtn("Khung tên A0-A4", "TITLE_BLOCK", RibbonIconHelper.IcoPlate16(),
                        "Tạo khung bản vẽ A0–A4 (ISO 5457) và khung tên (ISO 7200)"),
                    SmallBtn("Khối lượng & CG", "MASS_CALC", RibbonIconHelper.IcoChart16(),
                        "Tính khối lượng theo vật liệu (Thép/Inox/Nhôm) & đánh dấu trọng tâm CG")
                },
                new[]
                {
                    SmallBtn("Dung sai ISO 286", "TOL_FIT_CHECK", RibbonIconHelper.IcoDim16(),
                        "Tra lắp ghép ISO 286 (H7/g6, H7/p6...) & chèn ký hiệu độ nhám Ra / GD&T")
                }));
        }

        // ========================================================
        // SHARED RIBBON PANEL BUILDERS (FLAT, NO-COLLAPSE)
        // ========================================================
        private static RibbonPanel BuildPanel(
            string id,
            string title,
            RibbonButton? largeButton,
            RibbonButton[] stack1,
            RibbonButton[]? stack2 = null)
        {
            var source = new RibbonPanelSource { Title = title, Id = id };
            if (largeButton != null) source.Items.Add(largeButton);
            AddRowStack(source, stack1);
            if (stack2 != null && stack2.Length > 0) AddRowStack(source, stack2);
            return new RibbonPanel
            {
                Source = source,
                ResizeStyle = (RibbonResizeStyles)0
            };
        }

        private static void AddRowStack(RibbonPanelSource source, RibbonButton[] buttons)
        {
            var rowPanel = new RibbonRowPanel
            {
                ResizeStyle = RibbonItemResizeStyles.NoResize
            };
            for (int i = 0; i < buttons.Length; i++)
            {
                if (i > 0) rowPanel.Items.Add(new RibbonRowBreak());
                rowPanel.Items.Add(buttons[i]);
            }
            source.Items.Add(rowPanel);
        }

        private static RibbonButton LargeBtn(string text, string command, ImageSource icon, string tooltip) => new()
        {
            Text = text,
            ShowText = true,
            ShowImage = true,
            Size = RibbonItemSize.Large,
            Orientation = Orientation.Vertical,
            CommandParameter = command,
            CommandHandler = CommandHandler,
            LargeImage = icon,
            Image = icon,
            ResizeStyle = RibbonItemResizeStyles.NoResize,
            ToolTip = new RibbonToolTip { Title = $"{text.Replace("\n", " ")} ({command})", Content = tooltip }
        };

        private static RibbonButton SmallBtn(string text, string command, ImageSource icon, string tooltip) => new()
        {
            Text = text,
            ShowText = true,
            ShowImage = true,
            Size = RibbonItemSize.Standard,
            Orientation = Orientation.Horizontal,
            CommandParameter = command,
            CommandHandler = CommandHandler,
            Image = icon,
            ResizeStyle = RibbonItemResizeStyles.NoResize,
            ToolTip = new RibbonToolTip { Title = $"{text} ({command})", Content = tooltip }
        };
    }
}
