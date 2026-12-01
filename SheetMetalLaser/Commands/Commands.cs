using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Runtime;
using AutoCAD.Shared.Events;
using AutoCAD.Shared.UI;
using Cad.Contracts.SheetMetal;
using SheetMetalLaser.Core;
using SheetMetalLaser.UI;

namespace SheetMetalLaser
{
    public static class SheetMetalModule
    {
        public static void RegisterUi()
        {
            PaletteSetManager.RegisterTab("SheetMetal", "Sheet Metal & Laser", () => new LaserNestingControl());
        }
    }

    public class Commands
    {
        [CommandMethod("LASER_APP")]
        public void ShowLaserApp()
        {
            SheetMetalModule.RegisterUi();
            PaletteSetManager.ShowTab("SheetMetal");
        }

        [CommandMethod("LASER_CLEAN")]
        public void LaserCleanCommand()
        {
            var doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var ed = doc.Editor;

            var selPrompt = ed.GetSelection(new PromptSelectionOptions
            {
                MessageForAdding = "\nChọn các đối tượng hình học cần dọn rác nét vẽ: "
            });

            if (selPrompt.Status != PromptStatus.OK || selPrompt.Value == null) return;

            using (doc.LockDocument())
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                var cleanRes = ContourOptimizer.CleanAndExtractProfiles(doc.Database, tr, selPrompt.Value.GetObjectIds());
                tr.Commit();

                ed.WriteMessage($"\n[LASER_CLEAN] Dọn dẹp xong: {cleanRes.CleanedCount} đối tượng -> {cleanRes.ExtractedParts.Count} chi tiết phôi hợp lệ.");
                if (cleanRes.OpenContourWarnings > 0)
                {
                    ed.WriteMessage($"\nCẢNH BÁO: Phát hiện {cleanRes.OpenContourWarnings} đường nét hở, không khép kín được!");
                }
            }
        }

        [CommandMethod("LASER_NEST")]
        public void LaserNestCommand()
        {
            var doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var ed = doc.Editor;

            var selPrompt = ed.GetSelection(new PromptSelectionOptions
            {
                MessageForAdding = "\nChọn các đối tượng chi tiết cần bóc tách & xếp tôn tự động: "
            });
            if (selPrompt.Status != PromptStatus.OK || selPrompt.Value == null) return;

            var ptPrompt = ed.GetPoint("\nChọn điểm gốc đặt tấm tôn xếp phôi: ");
            if (ptPrompt.Status != PromptStatus.OK) return;

            using (doc.LockDocument())
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                var cleanRes = ContourOptimizer.CleanAndExtractProfiles(doc.Database, tr, selPrompt.Value.GetObjectIds());
                if (cleanRes.ExtractedParts.Count == 0)
                {
                    ed.WriteMessage("\n[LASER_NEST] Không tìm thấy chi tiết biên dạng kín nào.");
                    return;
                }

                var nestRes = NestingEngine.NestParts(doc.Database, tr, cleanRes.ExtractedParts, new SheetConfig(), ptPrompt.Value);
                tr.Commit();

                ed.WriteMessage($"\n[LASER_NEST] Xếp xong {nestRes.TotalPartsPlaced} phôi lên {nestRes.TotalSheetsUsed} tấm tôn (Hiệu suất {nestRes.UtilizationRate:F1}%).");
            }
            DrawingEventHub.NotifyManualChange("LASER_NEST");
        }

        [CommandMethod("LASER_UNFOLD")]
        public void LaserUnfoldCommand()
        {
            var doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var ed = doc.Editor;

            var ptPrompt = ed.GetPoint("\nChọn điểm đặt hình trải phẳng chấn: ");
            if (ptPrompt.Status != PromptStatus.OK) return;

            var param = new BendParameter
            {
                Thickness = 2.0,
                BendRadius = 2.0,
                BendAngleDeg = 90.0,
                KFactor = 0.44,
                Flange1Length = 100.0,
                Flange2Length = 80.0,
                Width = 120.0
            };

            using (doc.LockDocument())
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                var res = SheetMetalUnfolder.CalculateAndGenerateBlank(doc.Database, tr, param, ptPrompt.Value);
                tr.Commit();

                ed.WriteMessage($"\n[LASER_UNFOLD] Trải phẳng thành công: Phôi {res.DevelopedLength:F2} x {res.Width:F2} mm | Độ giãn dài chấn BA={res.BendAllowance:F2} mm.");
            }
            DrawingEventHub.NotifyManualChange("LASER_UNFOLD");
        }
    }
}
