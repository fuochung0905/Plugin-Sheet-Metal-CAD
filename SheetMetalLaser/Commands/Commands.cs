using System;
using System.Linq;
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
            PaletteSetManager.RegisterTab("SheetMetal", "Laser", () => new LaserNestingControl());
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

            var ptPrompt = ed.GetPointWcs("\nChọn điểm gốc đặt tấm tôn xếp phôi: ");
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

        // Giá trị nhớ giữa các lần chạy LASER_UNFOLD
        private static double _uT = 2.0, _uR = 2.0, _uW = 200.0, _uK = 0.0, _uV = 0.0;
        private static string _uRef = "Ngoai", _uMat = "Thep";
        private static int _partNo = 1;

        /// <summary>
        /// Trải phẳng chi tiết chấn nhiều đường chấn từ polyline biên dạng (mặt cắt).
        /// Góc nhọn dùng bán kính chấn R; góc bo cung dùng bán kính cung. K theo DIN 6935 hoặc nhập tay.
        /// </summary>
        [CommandMethod("LASER_UNFOLD", CommandFlags.UsePickSet)]
        public void LaserUnfoldCommand()
        {
            var doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var ed = doc.Editor;
            if (!DrawingUnitsGuard.Confirm(doc)) return;

            // 1) Biên dạng
            Autodesk.AutoCAD.DatabaseServices.ObjectId profileId = Autodesk.AutoCAD.DatabaseServices.ObjectId.Null;
            var implied = ed.SelectImplied();
            if (implied.Status == PromptStatus.OK && implied.Value != null && implied.Value.Count == 1)
                profileId = implied.Value[0].ObjectId;
            if (profileId.IsNull)
            {
                var peo = new PromptEntityOptions("\nChọn polyline biên dạng chấn (mặt cắt chi tiết, polyline MỞ): ");
                peo.SetRejectMessage("\nChỉ chấp nhận Polyline (dùng PEDIT → Join để nối Line/Arc).");
                peo.AddAllowedClass(typeof(Autodesk.AutoCAD.DatabaseServices.Polyline), true);
                var per = ed.GetEntity(peo);
                if (per.Status != PromptStatus.OK) return;
                profileId = per.ObjectId;
            }

            var verts = new System.Collections.Generic.List<Cad.Geometry.SheetMetal.ProfileVertex>();
            using (var trR = doc.Database.TransactionManager.StartOpenCloseTransaction())
            {
                if (trR.GetObject(profileId, Autodesk.AutoCAD.DatabaseServices.OpenMode.ForRead) is not Autodesk.AutoCAD.DatabaseServices.Polyline pl)
                {
                    ed.WriteMessage("\n[LASER_UNFOLD] Đối tượng không phải Polyline.");
                    return;
                }
                if (pl.Closed) ed.WriteMessage("\n  ! Polyline đang đóng — sẽ trải theo thứ tự đỉnh như polyline mở.");
                for (int i = 0; i < pl.NumberOfVertices; i++)
                {
                    var p2 = pl.GetPoint2dAt(i);
                    verts.Add(new Cad.Geometry.SheetMetal.ProfileVertex(p2.X, p2.Y, i < pl.NumberOfVertices - 1 ? pl.GetBulgeAt(i) : 0));
                }
                trR.Commit();
            }

            // 2) Thông số (dòng lệnh, nhớ giá trị lần trước)
            if (!AskDouble(ed, "\nChiều dày tôn T", ref _uT, false)) return;
            if (_uR <= 0) _uR = _uT;
            if (!AskDouble(ed, "\nBán kính chấn trong R (cho góc nhọn)", ref _uR, true)) return;
            if (!AskKeyword(ed, "\nBiên dạng ghi kích thước theo mặt", new[] { "Ngoai", "Trong", "Tam" }, ref _uRef)) return;
            var pko = new PromptDoubleOptions($"\nHệ số K (0.2–0.5) hoặc [DIN] <{(_uK > 0 ? _uK.ToString("0.###") : "DIN")}>: ")
            {
                AllowNone = true, AllowNegative = false, AllowZero = false
            };
            pko.Keywords.Add("DIN");
            var pkr = ed.GetDouble(pko);
            if (pkr.Status == PromptStatus.Keyword) _uK = 0;
            else if (pkr.Status == PromptStatus.OK) _uK = Math.Clamp(pkr.Value, 0.15, 0.5);
            else if (pkr.Status != PromptStatus.None) return;
            if (!AskDouble(ed, "\nBề rộng phôi W (chiều dài đường chấn)", ref _uW, false)) return;
            if (!AskKeyword(ed, "\nVật liệu", new[] { "Thep", "Inox", "Nhom" }, ref _uMat)) return;
            if (!AskDouble(ed, "\nBề rộng khuôn V (0 = 8·T)", ref _uV, true)) return;

            var reference = _uRef switch
            {
                "Trong" => Cad.Geometry.SheetMetal.DimensionReference.Inside,
                "Tam" => Cad.Geometry.SheetMetal.DimensionReference.Centerline,
                _ => Cad.Geometry.SheetMetal.DimensionReference.Outside
            };
            string material = _uMat switch { "Inox" => "Inox 304", "Nhom" => "Nhôm 5052", _ => "Thép SS400" };

            var res = Cad.Geometry.SheetMetal.MultiBendUnfoldCalculator.Unfold(new Cad.Geometry.SheetMetal.UnfoldInput
            {
                Vertices = verts,
                Thickness = _uT,
                InnerRadius = _uR,
                Reference = reference,
                KFactor = _uK > 0 ? _uK : null,
                DieOpeningV = _uV
            });

            ed.WriteMessage($"\n[LASER_UNFOLD] Phôi phẳng: {res.FlatLength:0.##} x {_uW:0.##} mm, {res.BendCount} chấn (kích thước {(reference == Cad.Geometry.SheetMetal.DimensionReference.Outside ? "ngoài" : reference == Cad.Geometry.SheetMetal.DimensionReference.Inside ? "trong" : "tâm")}).");
            foreach (var bnd in res.Bends)
                ed.WriteMessage($"\n   Chấn {bnd.Index}: {bnd.Direction} {Math.Abs(bnd.AngleDeg):0.##}° (góc trong {bnd.IncludedAngleDeg:0.##}°) R{bnd.InnerRadius:0.##} K={bnd.KFactor:0.###} BA={bnd.BendAllowance:0.###} | đường chấn cách đầu {bnd.LinePosition:0.##} mm");
            ed.WriteMessage($"\n   Cánh phẳng: {string.Join(" / ", res.FlatFlanges.Select(f => f.ToString("0.##")))} mm");
            foreach (var w in res.Warnings)
            {
                ed.WriteMessage($"\n   ! {w}");
                AutoCAD.Shared.UI.WarningCenter.Add("LASER_UNFOLD", w.ToString() ?? string.Empty);
            }
            if (res.FlatLength <= 0) return;

            var ptPrompt = ed.GetPoint("\nChọn điểm đặt phôi phẳng (góc dưới trái) <Enter = không vẽ>: ");
            if (ptPrompt.Status != PromptStatus.OK) return;

            using (doc.LockDocument())
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                var pt = ptPrompt.Value.TransformBy(ed.CurrentUserCoordinateSystem);
                SheetMetalUnfolder.GenerateFlatPattern(doc.Database, tr, res, _uW, _uT, material, pt, $"CT{_partNo++:00}", _uK <= 0);
                tr.Commit();
            }
            ed.WriteMessage("\n   → Chọn phôi + đường chấn rồi chạy LASER_APP để xếp phôi & báo giá (đã tính tiền chấn).");
            DrawingEventHub.NotifyManualChange("LASER_UNFOLD");
        }

        private static bool AskDouble(Editor ed, string msg, ref double value, bool allowZero)
        {
            var o = new PromptDoubleOptions($"{msg} <{value:0.###}>: ")
            {
                AllowNone = true, AllowNegative = false, AllowZero = allowZero, DefaultValue = value, UseDefaultValue = true
            };
            var r = ed.GetDouble(o);
            if (r.Status == PromptStatus.OK) { value = r.Value; return true; }
            return r.Status == PromptStatus.None;
        }

        private static bool AskKeyword(Editor ed, string msg, string[] keys, ref string value)
        {
            var o = new PromptKeywordOptions($"{msg} [{string.Join("/", keys)}] <{value}>: ") { AllowNone = true };
            foreach (var k in keys) o.Keywords.Add(k);
            o.Keywords.Default = value;
            var r = ed.GetKeywords(o);
            if (r.Status == PromptStatus.OK) { value = r.StringResult; return true; }
            return r.Status == PromptStatus.None;
        }
    }
}
