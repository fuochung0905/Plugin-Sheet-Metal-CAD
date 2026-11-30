using System;
using System.IO;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using MechanicalToolkit.Core;
using MechanicalToolkit.UI;

[assembly: ExtensionApplication(typeof(MechanicalToolkit.Commands))]

namespace MechanicalToolkit
{
    public class Commands : IExtensionApplication
    {
        public void Initialize()
        {
            var ed = Application.DocumentManager.MdiActiveDocument?.Editor;
            ed?.WriteMessage("\n=======================================================");
            ed?.WriteMessage("\n[MECHANICAL & CAD MARKET TOOLKIT 2025] Đã tải thành công!");
            ed?.WriteMessage("\nLệnh giao diện chính: MECH_APP");
            ed?.WriteMessage("\nCác lệnh Cơ khí: HOLE_GEN | BOLT_GEN | FLANGE_GEN | SHAFT_GEN");
            ed?.WriteMessage("\nCác lệnh Kết cấu & Ống: STEEL_GEN | GUSSET_PLATE | PIPE_GEN | ELBOW_GEN");
            ed?.WriteMessage("\nCác lệnh Ký hiệu & Lập bản vẽ: HOLE_CHART | AUTO_BALLOON | WELD_SYMBOL | AUTO_CENTERLINE | AUTO_DIM");
            ed?.WriteMessage("\nCác lệnh Sản xuất & Quản lý: DXF_EXPORT | DRAWING_CHECK | BATCH_PURGE");
            ed?.WriteMessage("\n=======================================================\n");
        }

        public void Terminate()
        {
        }

        [CommandMethod("MECH_APP")]
        public void ShowMechApp()
        {
            var win = new MechanicalToolkitWindow();
            Application.ShowModalWindow(win);
        }

        [CommandMethod("HOLE_GEN")]
        public void HoleGenCommand()
        {
            var doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var ed = doc.Editor;

            var ptPrompt = ed.GetPoint("\nChọn tâm đặt lỗ (Pick hole center): ");
            if (ptPrompt.Status != PromptStatus.OK) return;

            var p = new HoleParameters { Diameter = 12.0, Depth = 25.0, CboreDiameter = 20.0, CboreDepth = 10.0, Is3D = true };
            using (doc.LockDocument())
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                HoleGenerator.GenerateHole(doc.Database, tr, p, ptPrompt.Value);
                tr.Commit();
                ed.WriteMessage($"\n[HOLE_GEN] Đã tạo lỗ d={p.Diameter}mm.");
            }
        }

        [CommandMethod("BOLT_GEN")]
        public void BoltGenCommand()
        {
            var doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var ed = doc.Editor;

            var ptPrompt = ed.GetPoint("\nChọn điểm đặt bu lông (Pick bolt insertion point): ");
            if (ptPrompt.Status != PromptStatus.OK) return;

            var p = new BoltParameters { NominalDiameter = 12.0, Length = 50.0, IncludeNut = true, IncludeWasher = true, Is3D = true };
            using (doc.LockDocument())
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                FastenerGenerator.GenerateBoltAssembly(doc.Database, tr, p, ptPrompt.Value);
                tr.Commit();
                ed.WriteMessage($"\n[BOLT_GEN] Đã chèn bu lông M12x50mm.");
            }
        }

        [CommandMethod("FLANGE_GEN")]
        public void FlangeGenCommand()
        {
            var doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var ed = doc.Editor;

            var ptPrompt = ed.GetPoint("\nChọn tâm mặt bích (Pick flange center): ");
            if (ptPrompt.Status != PromptStatus.OK) return;

            var p = new FlangePatternParams();
            using (doc.LockDocument())
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                FlangePatternEngine.GenerateFlangeWithHoles(doc.Database, tr, p, ptPrompt.Value);
                tr.Commit();
                ed.WriteMessage($"\n[FLANGE_GEN] Đã tạo mặt bích PCD={p.PCD}mm với {p.HoleCount} lỗ.");
            }
        }

        [CommandMethod("SHAFT_GEN")]
        public void ShaftGenCommand()
        {
            var doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var ed = doc.Editor;

            var ptPrompt = ed.GetPoint("\nChọn điểm đầu trục bậc (Pick shaft starting point): ");
            if (ptPrompt.Status != PromptStatus.OK) return;

            var segs = new System.Collections.Generic.List<ShaftSegment>
            {
                new ShaftSegment { Diameter = 30, Length = 40 },
                new ShaftSegment { Diameter = 40, Length = 60 },
                new ShaftSegment { Diameter = 50, Length = 80 },
                new ShaftSegment { Diameter = 35, Length = 30 }
            };

            using (doc.LockDocument())
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                ShaftGenerator.GenerateShaft(doc.Database, tr, segs, ptPrompt.Value, true);
                tr.Commit();
                ed.WriteMessage("\n[SHAFT_GEN] Đã tạo trục bậc 4 đoạn (D30xL40, D40xL60, D50xL80, D35xL30).");
            }
        }

        // ==========================================
        // NEW COMMANDS FROM CAD MARKET TOOLKIT DOCS
        // ==========================================

        [CommandMethod("STEEL_GEN")]
        public void SteelGenCommand()
        {
            var doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var ed = doc.Editor;

            var ptPrompt = ed.GetPoint("\nChọn điểm đặt dầm thép H/I (Pick steel beam origin): ");
            if (ptPrompt.Status != PromptStatus.OK) return;

            var p = new SteelSectionParams
            {
                Type = SteelSectionType.HBeam,
                Height = 200.0,
                Width = 200.0,
                WebThick = 8.0,
                FlangeThick = 12.0,
                Length = 2000.0,
                Is3D = true
            };

            using (doc.LockDocument())
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                StructuralSteelEngine.GenerateSteelBeam(doc.Database, tr, p, ptPrompt.Value);
                tr.Commit();
                ed.WriteMessage("\n[STEEL_GEN] Đã tạo cấu kiện dầm thép H200x200x8x12 L=2000mm.");
            }
        }

        [CommandMethod("GUSSET_PLATE")]
        public void GussetPlateCommand()
        {
            var doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var ed = doc.Editor;

            var ptPrompt = ed.GetPoint("\nChọn góc đặt bản mã liên kết (Pick gusset plate origin): ");
            if (ptPrompt.Status != PromptStatus.OK) return;

            var p = new GussetPlateParams();
            using (doc.LockDocument())
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                StructuralSteelEngine.GenerateGussetPlate(doc.Database, tr, p, ptPrompt.Value);
                tr.Commit();
                ed.WriteMessage($"\n[GUSSET_PLATE] Đã tạo bản mã liên kết {p.Width}x{p.Height}xt={p.Thickness}mm với {p.BoltRows * p.BoltCols} lỗ bu lông.");
            }
        }

        [CommandMethod("PIPE_GEN")]
        public void PipeGenCommand()
        {
            var doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var ed = doc.Editor;

            var ptPrompt = ed.GetPoint("\nChọn điểm đầu đoạn ống (Pick pipe start point): ");
            if (ptPrompt.Status != PromptStatus.OK) return;

            using (doc.LockDocument())
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                PipingEngine.GeneratePipeSegment(doc.Database, tr, "DN100", 1500.0, ptPrompt.Value, true);
                tr.Commit();
                ed.WriteMessage("\n[PIPE_GEN] Đã tạo đoạn ống DN100 (4 inch SCH40) chiều dài 1500mm.");
            }
        }

        [CommandMethod("ELBOW_GEN")]
        public void ElbowGenCommand()
        {
            var doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var ed = doc.Editor;

            var ptPrompt = ed.GetPoint("\nChọn điểm góc co ống 90 độ (Pick 90 deg elbow point): ");
            if (ptPrompt.Status != PromptStatus.OK) return;

            using (doc.LockDocument())
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                PipingEngine.GenerateElbow90(doc.Database, tr, "DN100", ptPrompt.Value, false);
                tr.Commit();
                ed.WriteMessage("\n[ELBOW_GEN] Đã tạo cút/co hàn 90 độ DN100 R=1.5D.");
            }
        }

        [CommandMethod("HOLE_CHART")]
        public void HoleChartCommand()
        {
            var doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var ed = doc.Editor;

            var originPrompt = ed.GetPoint("\nChọn điểm mốc tọa độ gốc (0,0) cho Bảng Lỗ (Pick Datum Origin): ");
            if (originPrompt.Status != PromptStatus.OK) return;

            var selPrompt = ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\nChọn các đường tròn lỗ cần lập bảng thống kê tọa độ: " });
            if (selPrompt.Status != PromptStatus.OK || selPrompt.Value == null) return;

            var tablePrompt = ed.GetPoint("\nChọn vị trí đặt Bảng Tọa Độ Lỗ (Pick Table location): ");
            if (tablePrompt.Status != PromptStatus.OK) return;

            using (doc.LockDocument())
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                SymbolDraftingEngine.GenerateHoleChart(doc.Database, tr, selPrompt.Value.GetObjectIds(), originPrompt.Value, tablePrompt.Value);
                tr.Commit();
                ed.WriteMessage("\n[HOLE_CHART] Đã tạo Bảng Tọa Độ Lỗ Khoan thành công!");
            }
        }

        [CommandMethod("AUTO_BALLOON")]
        public void AutoBalloonCommand()
        {
            var doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var ed = doc.Editor;

            var targetPrompt = ed.GetPoint("\nChọn điểm chỉ vào chi tiết (Pick target point on part): ");
            if (targetPrompt.Status != PromptStatus.OK) return;

            var balloonPrompt = ed.GetPoint("\nChọn vị trí đặt bóng số Balloon: ");
            if (balloonPrompt.Status != PromptStatus.OK) return;

            var strPrompt = ed.GetString(new PromptStringOptions("\nNhập số thứ tự chi tiết (Item Number) <1>: ") { DefaultValue = "1" });
            string itemNum = string.IsNullOrEmpty(strPrompt.StringResult) ? "1" : strPrompt.StringResult;

            using (doc.LockDocument())
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                SymbolDraftingEngine.CreateBalloon(doc.Database, tr, targetPrompt.Value, balloonPrompt.Value, itemNum);
                tr.Commit();
                ed.WriteMessage($"\n[AUTO_BALLOON] Đã tạo Balloon số [{itemNum}].");
            }
        }

        [CommandMethod("WELD_SYMBOL")]
        public void WeldSymbolCommand()
        {
            var doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var ed = doc.Editor;

            var arrowPrompt = ed.GetPoint("\nChọn điểm mũi tên chỉ vào mối hàn (Pick weld joint): ");
            if (arrowPrompt.Status != PromptStatus.OK) return;

            var refPrompt = ed.GetPoint("\nChọn điểm bắt đầu đường chuẩn (Pick reference line start): ");
            if (refPrompt.Status != PromptStatus.OK) return;

            using (doc.LockDocument())
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                SymbolDraftingEngine.CreateWeldSymbol(doc.Database, tr, arrowPrompt.Value, refPrompt.Value, 6.0);
                tr.Commit();
                ed.WriteMessage("\n[WELD_SYMBOL] Đã chèn ký hiệu mối hàn góc w=6mm.");
            }
        }

        [CommandMethod("DXF_EXPORT")]
        public void DxfExportCommand()
        {
            var doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var ed = doc.Editor;

            var selPrompt = ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\nChọn các chi tiết cần xuất file DXF sạch cho CNC/Laser: " });
            if (selPrompt.Status != PromptStatus.OK || selPrompt.Value == null) return;

            string desktop = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
            string baseName = Path.GetFileNameWithoutExtension(doc.Name);

            var idCollection = new ObjectIdCollection();
            foreach (var id in selPrompt.Value.GetObjectIds()) idCollection.Add(id);

            using (doc.LockDocument())
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                string dxfFile = ManufacturingExportEngine.ExportCleanDxf(doc.Database, tr, idCollection, desktop, baseName);
                tr.Commit();
                ed.WriteMessage($"\n[DXF_EXPORT] Đã xuất file DXF sạch cho máy cắt CNC: {dxfFile}");
            }
        }

        [CommandMethod("BATCH_PURGE")]
        public void BatchPurgeCommand()
        {
            var doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var ed = doc.Editor;

            using (doc.LockDocument())
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                int purged = ManufacturingExportEngine.DeepPurgeDrawing(doc.Database, tr);
                tr.Commit();
                ed.WriteMessage($"\n[BATCH_PURGE] Đã dọn dẹp và làm sạch bản vẽ: Xóa {purged} Block/Layer không sử dụng.");
            }
        }

        [CommandMethod("AUTO_CENTERLINE")]
        public void AutoCenterlineCommand()
        {
            var doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var ed = doc.Editor;

            var selPrompt = ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\nChọn các đường tròn/cung tròn để vẽ đường tâm tự động: " });
            if (selPrompt.Status != PromptStatus.OK || selPrompt.Value == null) return;

            using (doc.LockDocument())
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                int count = AutoDraftingEngine.GenerateCenterlines(doc.Database, tr, selPrompt.Value.GetObjectIds());
                tr.Commit();
                ed.WriteMessage($"\n[AUTO_CENTERLINE] Đã vẽ đường tâm cho {count} đường tròn/cung tròn.");
            }
        }

        [CommandMethod("AUTO_DIM")]
        public void AutoDimCommand()
        {
            var doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var ed = doc.Editor;

            var selPrompt = ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\nChọn các biên dạng để tự động ghi kích thước: " });
            if (selPrompt.Status != PromptStatus.OK || selPrompt.Value == null) return;

            using (doc.LockDocument())
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                int count = AutoDraftingEngine.GenerateDimensions(doc.Database, tr, selPrompt.Value.GetObjectIds());
                tr.Commit();
                ed.WriteMessage($"\n[AUTO_DIM] Đã tự động gắn {count} đường kích thước.");
            }
        }

        [CommandMethod("DRAWING_CHECK")]
        public void DrawingCheckCommand()
        {
            var doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var ed = doc.Editor;

            var selPrompt = ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\nChọn vùng bản vẽ để kiểm tra chất lượng (Inspection): " });
            if (selPrompt.Status != PromptStatus.OK || selPrompt.Value == null) return;

            using (doc.LockDocument())
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                var report = DrawingQualityChecker.InspectDrawing(doc.Database, tr, selPrompt.Value.GetObjectIds());
                tr.Commit();
                ed.WriteMessage($"\n[DRAWING_CHECK] Rà soát {report.TotalInspected} đối tượng -> Nét trùng: {report.DuplicateCount}, Nét hở: {report.OpenProfileCount}, Layer 0: {report.ZeroLayerCount}.");
            }
        }
    }
}
