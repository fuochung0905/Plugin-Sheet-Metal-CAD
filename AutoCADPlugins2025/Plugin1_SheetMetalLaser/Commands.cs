using System;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using SheetMetalLaser.Core;
using SheetMetalLaser.UI;

[assembly: ExtensionApplication(typeof(SheetMetalLaser.Commands))]

namespace SheetMetalLaser
{
    public class Commands : IExtensionApplication
    {
        public void Initialize()
        {
            var ed = Application.DocumentManager.MdiActiveDocument?.Editor;
            ed?.WriteMessage("\n=======================================================");
            ed?.WriteMessage("\n[LASER SHEET METAL 2025] Plugin đã tải thành công!");
            ed?.WriteMessage("\nLệnh khởi chạy giao diện: LASER_APP");
            ed?.WriteMessage("\nCác lệnh nhanh: LASER_CLEAN | LASER_NEST | LASER_QUOTE | LASER_UNFOLD");
            ed?.WriteMessage("\n=======================================================\n");
        }

        public void Terminate()
        {
        }

        [CommandMethod("LASER_APP")]
        public void ShowLaserApp()
        {
            var win = new LaserNestingWindow();
            Application.ShowModalWindow(win);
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
        }
    }
}
