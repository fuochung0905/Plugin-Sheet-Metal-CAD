using System;
using System.Globalization;
using System.IO;
using System.Linq;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using AutoCAD.Shared.Events;
using AutoCAD.Shared.Extensions;
using AutoCAD.Shared.Persistence;
using AutoCAD.Shared.UI;
using AutoCAD.Shared.Utils;
using Cad.Contracts.Common;
using Cad.Contracts.Mechanical;
using MechanicalToolkit.Core;
using MechanicalToolkit.UI;
using ParamFieldSpec = MechanicalToolkit.UI.ParamFieldSpec;

namespace MechanicalToolkit
{
    /// <summary>
    /// Bộ lệnh tạo linh kiện cơ khí theo 6 nhóm + Khung máy (MF_*) + Lắp cụm & BOM.
    /// Các lệnh cần thông số sẽ mở Dialog nhập số / text / ComboBox trước khi chọn điểm đặt trên CAD.
    /// </summary>
    public class ComponentCommands
    {
        private static void RunAtPoint(string promptMsg, string cmdTag, Func<Database, Transaction, Point3d, string> work, bool pickEntityFirst = true)
        {
            var doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var ed = doc.Editor;
            if (!DrawingUnitsGuard.Confirm(doc)) return;

            if (pickEntityFirst)
            {
                var pickOpts = new PromptEntityOptions("\nChọn entity muốn đặt lên <Enter = đặt tự do theo UCS>: ") { AllowNone = true };
                var pickRes = ed.GetEntity(pickOpts);
                if (pickRes.Status == PromptStatus.Cancel) return;
                if (pickRes.Status == PromptStatus.OK)
                {
                    using (doc.LockDocument())
                    using (var tr = doc.Database.TransactionManager.StartTransaction())
                    {
                        if (tr.GetObject(pickRes.ObjectId, OpenMode.ForRead) is not Entity targetEnt) return;
                        MechanicalMetadataService.TryReadPartMeta(tr, pickRes.ObjectId, out var targetMeta);
                        var targetExt = targetEnt.GeometricExtents;
                        var targetDir = BarDirOf(targetMeta, targetExt);
                        var horiz = new Vector3d(targetDir.X, targetDir.Y, 0);
                        if (horiz.Length < 1e-6) horiz = Vector3d.XAxis;
                        horiz = horiz.GetNormal();
                        var yAxis = Vector3d.ZAxis.CrossProduct(horiz).GetNormal();
                        var planeOrigin = new Point3d(
                            (targetExt.MinPoint.X + targetExt.MaxPoint.X) * 0.5,
                            (targetExt.MinPoint.Y + targetExt.MaxPoint.Y) * 0.5,
                            targetExt.MaxPoint.Z);
                        var planeUcs = Matrix3d.AlignCoordinateSystem(
                            Point3d.Origin, Vector3d.XAxis, Vector3d.YAxis, Vector3d.ZAxis,
                            planeOrigin, horiz, yAxis, Vector3d.ZAxis);

                        using var tracker = new AppendTracker(doc.Database);
                        string summary = work(doc.Database, tr, Point3d.Origin);
                        if (!PreviewPlacement.PlaceOnPlane(doc, tr, tracker, planeUcs, $"{promptMsg.TrimStart('\n').TrimEnd(':', ' ')} (gõ X để xoay 90°)", out _))
                        {
                            ed.WriteMessage($"\n[{cmdTag}] Đã hủy.");
                            return;
                        }
                        tr.Commit();
                        ed.WriteMessage($"\n[{cmdTag}] {summary}");
                    }
                    DrawingEventHub.NotifyManualChange(cmdTag);
                    return;
                }
            }

            using (doc.LockDocument())
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                // Dựng tại gốc → xem trước bám con trỏ (Xoay90) → đặt theo UCS. Esc = hủy, không commit.
                string summary = string.Empty;
                bool placed = PreviewPlacement.BuildAndPlace(doc, tr, promptMsg,
                    () => summary = work(doc.Database, tr, Point3d.Origin), out _);
                if (!placed)
                {
                    ed.WriteMessage($"\n[{cmdTag}] Đã hủy.");
                    return;
                }
                tr.Commit();
                ed.WriteMessage($"\n[{cmdTag}] {summary}");
            }
            DrawingEventHub.NotifyManualChange(cmdTag);
        }

        private static MechanicalPartMeta? TryPickParent(string promptMsg)
        {
            var doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return null;
            return ContextSnapHelper.TryPickParent(doc.Editor, doc.Database, promptMsg);
        }

        private static void RunAtAxisPoint(
            string promptMsg,
            string cmdTag,
            MechanicalPartMeta? parentMeta,
            Func<Database, Transaction, Point3d, string> work)
        {
            var doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var ed = doc.Editor;
            if (!DrawingUnitsGuard.Confirm(doc)) return;

            var ptPrompt = ed.GetPoint(promptMsg); // toạ độ UCS
            if (ptPrompt.Status != PromptStatus.OK) return;

            // Có cấu kiện cha: hướng theo trục cha (WCS). Không có: đặt theo UCS.
            var pt = parentMeta != null
                ? MechanicalMetadataService.ProjectPointOntoAxis(ptPrompt.Value.TransformBy(ed.CurrentUserCoordinateSystem), parentMeta)
                : ptPrompt.Value;

            using (doc.LockDocument())
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                using var ucsScope = parentMeta == null ? new UcsPlacementScope(doc.Database, ed) : null;
                string summary = work(doc.Database, tr, pt);
                ucsScope?.Apply(tr);
                tr.Commit();
                ed.WriteMessage($"\n[{cmdTag}] {summary}");
            }
            DrawingEventHub.NotifyManualChange(cmdTag);
        }

        private static void RunBatchOrPoint(
            bool bySelection,
            string selPromptMsg,
            string ptPromptMsg,
            string cmdTag,
            bool useAxisEndPoints,
            MechanicalPartMeta? parentMeta,
            Func<Database, Transaction, Point3d, MechanicalPartMeta?, string> work,
            string[]? allowedLayers = null,
            TargetZAnchor zAnchor = TargetZAnchor.Center)
        {
            var doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var ed = doc.Editor;
            if (!DrawingUnitsGuard.Confirm(doc)) return;

            if (bySelection)
            {
                var selOpts = new PromptSelectionOptions { MessageForAdding = selPromptMsg };
                PromptSelectionResult selRes;
                if (allowedLayers != null && allowedLayers.Length > 0)
                {
                    var filter = new SelectionFilter(new[]
                    {
                        new TypedValue((int)DxfCode.LayerName, string.Join(",", allowedLayers))
                    });
                    selRes = ed.GetSelection(selOpts, filter);
                }
                else
                {
                    selRes = ed.GetSelection(selOpts);
                }
                if (selRes.Status != PromptStatus.OK || selRes.Value == null) return;

                using (doc.LockDocument())
                using (var tr = doc.Database.TransactionManager.StartTransaction())
                {
                    var targets = ContextSnapHelper.ExtractTargetsFromSelection(tr, selRes.Value.GetObjectIds(), useAxisEndPoints, zAnchor);
                    string lastSummary = "";
                    foreach (var (pt, targetMeta) in targets)
                    {
                        lastSummary = work(doc.Database, tr, pt, targetMeta ?? parentMeta);
                    }
                    tr.Commit();
                    ed.WriteMessage($"\n[{cmdTag}] Đã áp dụng hàng loạt cho {targets.Count} vị trí. ({lastSummary})");
                }
            }
            else
            {
                var ptPrompt = ed.GetPoint(ptPromptMsg); // toạ độ UCS
                if (ptPrompt.Status != PromptStatus.OK) return;

                var pt = parentMeta != null
                    ? MechanicalMetadataService.ProjectPointOntoAxis(ptPrompt.Value.TransformBy(ed.CurrentUserCoordinateSystem), parentMeta)
                    : ptPrompt.Value;

                using (doc.LockDocument())
                using (var tr = doc.Database.TransactionManager.StartTransaction())
                {
                    using var ucsScope = parentMeta == null ? new UcsPlacementScope(doc.Database, ed) : null;
                    string summary = work(doc.Database, tr, pt, parentMeta);
                    ucsScope?.Apply(tr);
                    tr.Commit();
                    ed.WriteMessage($"\n[{cmdTag}] {summary}");
                }
            }
            DrawingEventHub.NotifyManualChange(cmdTag);
        }

        private static ExtrudeAxis ParseAxis(string axisStr) => axisStr switch
        {
            "Y" => ExtrudeAxis.Y,
            "Z" => ExtrudeAxis.Z,
            _ => ExtrudeAxis.X
        };

        /// <summary>
        /// Tự động chuyển sang góc nhìn 3D SW Isometric (nếu đang ở góc nhìn Top 2D và dựng 3D)
        /// và Zoom Extents để hiển thị toàn bộ chân giá / khung vừa insert vừa khít màn hình.
        /// </summary>
        private static void ZoomFitView(bool ensureIso3D)
        {
            var doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var ed = doc.Editor;

            try
            {
                if (ensureIso3D)
                {
                    using var view = ed.GetCurrentView();
                    if (view.ViewDirection.IsParallelTo(Vector3d.ZAxis, new Tolerance(1e-3, 1e-3)))
                    {
                        view.ViewDirection = new Vector3d(-1, -1, 0.8).GetNormal();
                        ed.SetCurrentView(view);
                    }
                }
                doc.SendStringToExecute("_.ZOOM _E ", true, false, false);
            }
            catch (System.Exception swallowedException)
            {
                AutoCAD.Shared.Utils.ErrorLog.Write("ComponentCommands", swallowedException);
                // Không chặn lệnh nếu viewport đang khóa
            }
        }

        // ============================================================
        // 1. KHUNG MÁY (MACHINE FRAME - MF_* & FRAME_GEN)
        // ============================================================
        [CommandMethod("MF_THEP_HOP")]
        public void MfThepHop()
        {
            var dlg = ComponentParamsDialog.Prompt(
                "MF_THEP_HOP",
                "Thép hộp khung máy (MF_THEP_HOP)",
                "Chọn quy cách thép hộp SHS / RHS và chiều dài",
                ParamFieldSpec.Combo("placeMode", "Cách đặt vị trí", new[] { "Chọn điểm thủ công (Snap)", "Quét chọn bản mã / bánh xe / chân máy có sẵn" }, "Chọn điểm thủ công (Snap)"),
                ParamFieldSpec.Combo("spec", "Quy cách thép hộp", new[] { "SHS 40x40x2.5", "SHS 50x50x3", "RHS 80x40x3", "RHS 100x50x4" }, "SHS 50x50x3"),
                ParamFieldSpec.Num("len", "Chiều dài L", 1000.0),
                ParamFieldSpec.Check("is3d", "Tạo khối 3D Solid", true));
            if (dlg == null) return;

            string spec = dlg.GetString("spec");
            (double w, double h) = spec switch
            {
                "SHS 40x40x2.5" => (40.0, 40.0),
                "RHS 80x40x3" => (40.0, 80.0),
                "RHS 100x50x4" => (50.0, 100.0),
                _ => (50.0, 50.0)
            };
            double len = dlg.GetDouble("len", 1000.0);
            bool is3d = dlg.GetBool("is3d", true);
            bool bySel = dlg.GetString("placeMode").StartsWith("Quét");

            RunBatchOrPoint(bySel, "\nQuét chọn các bản mã / bánh xe / chân máy cần dựng cột thép hộp: ", "\nChọn điểm đặt thép hộp: ",
                "MF_THEP_HOP", false, null, (db, tr, pt, meta) =>
            {
                var id = StructuralSteelEngine.GenerateSteelBeam(db, tr, new SteelSectionParams
                {
                    Type = SteelSectionType.BoxSection,
                    StandardName = spec,
                    Width = w,
                    Height = h,
                    Length = len,
                    Is3D = is3d
                }, pt);
                ContextSnapHelper.AttachMeta(db, tr, id, "FrameMember", spec, "Thép CT3 / SS400",
                    pt, Vector3d.ZAxis, len, 0, Math.Max(w, h), "", parentMeta: meta);
                return $"Đã tạo thép hộp {spec} L={len:F0}mm.";
            }, new[] { "STEEL_GUSSET", "MECH_PLATE", "MECH_CASTER", "MECH_FOOT" }, TargetZAnchor.Top);
        }

        [CommandMethod("MF_THEP_TAM")]
        public void MfThepTam()
        {
            var dlg = ComponentParamsDialog.Prompt(
                "MF_THEP_TAM",
                "Thép tấm / Vách khung (MF_THEP_TAM)",
                "Nhập kích thước tấm thép",
                ParamFieldSpec.Num("w", "Chiều rộng W", 600.0),
                ParamFieldSpec.Num("h", "Chiều dài H", 400.0),
                ParamFieldSpec.Num("t", "Độ dày t", 8.0));
            if (dlg == null) return;

            double w = dlg.GetDouble("w", 600.0);
            double h = dlg.GetDouble("h", 400.0);
            double t = dlg.GetDouble("t", 8.0);

            RunAtPoint("\nChọn góc đặt tấm thép: ", "MF_THEP_TAM", (db, tr, pt) =>
            {
                MachineGuardEngine.GenerateSteelPlate(db, tr, w, h, t, pt);
                return $"Đã tạo thép tấm {w:F0}x{h:F0}xt={t:F0}mm.";
            });
        }

        [CommandMethod("MF_CAT_VAT_45")]
        public void MfCatVat45()
        {
            var dlg = ComponentParamsDialog.Prompt(
                "MF_CAT_VAT_45",
                "Thép hộp cắt vát 45° Miter",
                "Nhập kích thước thanh thép hộp vát hai đầu 45°",
                ParamFieldSpec.Num("w", "Bề rộng tiết diện", 50.0),
                ParamFieldSpec.Num("h", "Chiều cao tiết diện", 50.0),
                ParamFieldSpec.Num("len", "Chiều dài thanh L", 800.0));
            if (dlg == null) return;

            double w = dlg.GetDouble("w", 50.0);
            double h = dlg.GetDouble("h", 50.0);
            double len = dlg.GetDouble("len", 800.0);

            RunAtPoint("\nChọn điểm đặt thanh vát 45°: ", "MF_CAT_VAT_45", (db, tr, pt) =>
            {
                MachineGuardEngine.GenerateMiteredTube(db, tr, w, h, len, pt);
                return $"Đã tạo thanh vát 45° {w:F0}x{h:F0} L={len:F0}mm.";
            });
        }

        [CommandMethod("MF_HAN_KHUNG")]
        public void MfHanKhung()
        {
            var dlg = ComponentParamsDialog.Prompt(
                "MF_HAN_KHUNG",
                "Ký hiệu Mối hàn khung (MF_HAN_KHUNG)",
                "Nhập kích thước cạnh mối hàn góc",
                ParamFieldSpec.Num("size", "Kích thước cạnh hàn w", 5.0));
            if (dlg == null) return;

            double weldSize = dlg.GetDouble("size", 5.0);
            var doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var ed = doc.Editor;
            var arrowPrompt = ed.GetPointWcs("\nChọn điểm chỉ vào mối hàn khung: ");
            if (arrowPrompt.Status != PromptStatus.OK) return;
            var refPrompt = ed.GetPointWcs("\nChọn điểm đặt đường chuẩn ký hiệu hàn: ");
            if (refPrompt.Status != PromptStatus.OK) return;

            using (doc.LockDocument())
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                SymbolDraftingEngine.CreateWeldSymbol(doc.Database, tr, arrowPrompt.Value, refPrompt.Value, weldSize);
                tr.Commit();
                ed.WriteMessage($"\n[MF_HAN_KHUNG] Đã chèn ký hiệu mối hàn w={weldSize:F1}mm.");
            }
        }

        [CommandMethod("MF_NHOM_PROFILE")]
        public void MfNhomProfile()
        {
            var dlg = ComponentParamsDialog.Prompt(
                "MF_NHOM_PROFILE",
                "Thanh nhôm định hình (MF_NHOM_PROFILE)",
                "Chọn dòng nhôm T-Slot, chiều dài và hướng đặt",
                ParamFieldSpec.Combo("placeMode", "Cách đặt vị trí", new[] { "Chọn điểm thủ công (Snap)", "Quét chọn bản mã / bánh xe / chân máy có sẵn" }, "Chọn điểm thủ công (Snap)"),
                ParamFieldSpec.Combo("series", "Tiết diện nhôm", new[] { "2020", "3030", "4040", "4080" }, "4040"),
                ParamFieldSpec.Num("len", "Chiều dài L", 1000.0),
                ParamFieldSpec.Combo("axis", "Hướng thanh", new[] { "Z", "X", "Y" }, "Z"),
                ParamFieldSpec.Check("is3d", "Tạo khối 3D Solid", true));
            if (dlg == null) return;

            var series = dlg.GetString("series") switch
            {
                "2020" => AluminumProfileSeries.Profile2020,
                "3030" => AluminumProfileSeries.Profile3030,
                "4080" => AluminumProfileSeries.Profile4080,
                _ => AluminumProfileSeries.Profile4040
            };
            double len = dlg.GetDouble("len", 1000.0);
            var axis = ParseAxis(dlg.GetString("axis", "Z"));
            bool is3d = dlg.GetBool("is3d", true);
            bool bySel = dlg.GetString("placeMode").StartsWith("Quét");

            RunBatchOrPoint(bySel, "\nQuét chọn các bản mã / bánh xe / chân máy cần dựng thanh nhôm: ", "\nChọn điểm đặt thanh nhôm định hình: ",
                "MF_NHOM_PROFILE", false, null, (db, tr, pt, meta) =>
            {
                var id = MachineFrameEngine.GenerateAluminumProfile(db, tr, new AluminumProfileParams
                {
                    Series = series,
                    Length = len,
                    Axis = axis,
                    Is3D = is3d
                }, pt);
                double secSize = series switch { AluminumProfileSeries.Profile2020 => 20, AluminumProfileSeries.Profile3030 => 30, AluminumProfileSeries.Profile4080 => 40, _ => 40 };
                ContextSnapHelper.AttachMeta(db, tr, id, "FrameMember", dlg.GetString("series"), "Nhôm 6063-T5",
                    pt, ContextSnapHelper.AxisEnumToVector(axis), len, 0, secSize, "", parentMeta: meta);
                return $"Đã tạo thanh nhôm {series} L={len:F0}mm.";
            }, new[] { "STEEL_GUSSET", "MECH_PLATE", "MECH_CASTER", "MECH_FOOT" }, TargetZAnchor.Top);
        }

        [CommandMethod("MF_KE_GOC_NHOM")]
        public void MfKeGocNhom()
        {
            var dlg = ComponentParamsDialog.Prompt(
                "MF_KE_GOC_NHOM",
                "Ke góc nhôm định hình",
                "Chọn 2 thanh giao nhau để đặt đúng 1 ke góc nằm lọt vào góc trong",
                ParamFieldSpec.Combo("placeMode", "Cách đặt vị trí", new[] { "Chọn 2 thanh giao nhau (1 góc = 1 ke)", "Chọn điểm thủ công (Snap)", "Quét chọn thanh nhôm có sẵn" }, "Chọn 2 thanh giao nhau (1 góc = 1 ke)"),
                ParamFieldSpec.Combo("size", "Cỡ ke góc", new[] { "20x20", "30x30", "40x40" }, "40x40"),
                ParamFieldSpec.Check("withBolts", "Tạo kèm bu lông 3D", true));
            if (dlg == null) return;

            double size = dlg.GetString("size") switch { "20x20" => 20.0, "30x30" => 30.0, _ => 40.0 };
            bool withBolts = dlg.GetBool("withBolts", true);
            string mode = dlg.GetString("placeMode");

            if (mode.StartsWith("Chọn 2"))
            {
                var doc = Application.DocumentManager.MdiActiveDocument;
                if (doc == null) return;
                var ed = doc.Editor;
                if (!DrawingUnitsGuard.Confirm(doc)) return;

                var pick1 = ed.GetEntity("\nChọn thanh nhôm thứ 1 tại góc: ");
                if (pick1.Status != PromptStatus.OK) return;
                var pick2 = ed.GetEntity("\nChọn thanh nhôm thứ 2 giao với thanh 1: ");
                if (pick2.Status != PromptStatus.OK) return;

                using (doc.LockDocument())
                using (var tr = doc.Database.TransactionManager.StartTransaction())
                {
                    if (tr.GetObject(pick1.ObjectId, OpenMode.ForRead) is not Entity ent1 ||
                        tr.GetObject(pick2.ObjectId, OpenMode.ForRead) is not Entity ent2) return;

                    MechanicalMetadataService.TryReadPartMeta(tr, pick1.ObjectId, out var meta1);
                    MechanicalMetadataService.TryReadPartMeta(tr, pick2.ObjectId, out var meta2);

                    var ext1 = ent1.GeometricExtents;
                    var ext2 = ent2.GeometricExtents;
                    var dir1 = BarDirOf(meta1, ext1);
                    var dir2 = BarDirOf(meta2, ext2);

                    // Ưu tiên thanh ngang làm X (leg1), thanh đứng làm Z (leg2)
                    bool firstIsVertical = Math.Abs(dir1.Z) > 0.7 && Math.Abs(dir2.Z) <= 0.7;
                    var hExt = firstIsVertical ? ext2 : ext1;
                    var vExt = firstIsVertical ? ext1 : ext2;
                    var hDir = firstIsVertical ? dir2 : dir1;
                    var vDir = firstIsVertical ? dir1 : dir2;
                    var hMeta = firstIsVertical ? meta2 : meta1;
                    var vMeta = firstIsVertical ? meta1 : meta2;

                    var cornerCenter = new Point3d(
                        (Math.Max(hExt.MinPoint.X, vExt.MinPoint.X) + Math.Min(hExt.MaxPoint.X, vExt.MaxPoint.X)) * 0.5,
                        (Math.Max(hExt.MinPoint.Y, vExt.MinPoint.Y) + Math.Min(hExt.MaxPoint.Y, vExt.MaxPoint.Y)) * 0.5,
                        (Math.Max(hExt.MinPoint.Z, vExt.MinPoint.Z) + Math.Min(hExt.MaxPoint.Z, vExt.MaxPoint.Z)) * 0.5);

                    var hCenter = new Point3d((hExt.MinPoint.X + hExt.MaxPoint.X) * 0.5, (hExt.MinPoint.Y + hExt.MaxPoint.Y) * 0.5, (hExt.MinPoint.Z + hExt.MaxPoint.Z) * 0.5);
                    var vCenter = new Point3d((vExt.MinPoint.X + vExt.MaxPoint.X) * 0.5, (vExt.MinPoint.Y + vExt.MaxPoint.Y) * 0.5, (vExt.MinPoint.Z + vExt.MaxPoint.Z) * 0.5);

                    var xAxis = hDir.DotProduct(hCenter - cornerCenter) >= 0 ? hDir : -hDir;
                    var zAxis = vDir.DotProduct(vCenter - cornerCenter) >= 0 ? vDir : -vDir;
                    zAxis = (zAxis - xAxis * zAxis.DotProduct(xAxis)).GetNormal();
                    var yAxis = zAxis.CrossProduct(xAxis).GetNormal();

                    double halfProfile = (hMeta?.SectionSizeMm > 1 ? hMeta.SectionSizeMm : vMeta?.SectionSizeMm > 1 ? vMeta.SectionSizeMm : size) * 0.5;
                    var centerlineIntersection = vCenter + zAxis * (hCenter - vCenter).DotProduct(zAxis);
                    var innerCorner = centerlineIntersection + xAxis * halfProfile + zAxis * halfProfile;

                    var id = MachineGuardEngine.GenerateAluCornerBracket(doc.Database, tr, size, Point3d.Origin);
                    var align = Matrix3d.AlignCoordinateSystem(
                        Point3d.Origin, Vector3d.XAxis, Vector3d.YAxis, Vector3d.ZAxis,
                        innerCorner, xAxis, yAxis, zAxis);
                    if (tr.GetObject(id, OpenMode.ForWrite) is Entity bracketEnt)
                        bracketEnt.TransformBy(align);

                    ContextSnapHelper.AttachMeta(doc.Database, tr, id, "FrameAccessory", $"Ke góc {size:F0}x{size:F0}", "Nhôm đúc",
                        innerCorner, zAxis, size, 0, size, "", parentMeta: hMeta ?? vMeta);

                    if (withBolts)
                    {
                        MechanicalMetadataService.TryReadPartMeta(tr, id, out var bracketMeta);
                        int boltM = size <= 22 ? 5 : size <= 32 ? 6 : 8;
                        var thread = Cad.Geometry.Mechanical.MechanicalStandardsCatalog.FindThread(boltM)!;
                        var stack = Cad.Geometry.Mechanical.FastenerStackPlanner.Plan(thread, 11.0, new Cad.Geometry.Mechanical.FastenerOptions
                        {
                            Head = Cad.Geometry.Mechanical.BoltHeadKind.Socket,
                            Tapped = true,
                            Grade = "8.8",
                            WasherUnderHead = true,
                            WasherUnderNut = false
                        });
                        var seat1 = new Point3d(size * 0.65, 0, 5.0).TransformBy(align);
                        var seat2 = new Point3d(5.0, 0, size * 0.65).TransformBy(align);
                        HoleBoltEngine.InsertStack(doc.Database, tr, stack, seat1, zAxis, bracketMeta);
                        HoleBoltEngine.InsertStack(doc.Database, tr, stack, seat2, xAxis, bracketMeta);
                    }

                    tr.Commit();
                    ed.WriteMessage($"\n[MF_KE_GOC_NHOM] Đã tạo 1 ke góc nhôm {size:F0}x{size:F0}mm" + (withBolts ? " kèm 2 bu lông." : "."));
                }
                DrawingEventHub.NotifyManualChange("MF_KE_GOC_NHOM");
                return;
            }

            var parentMeta = TryPickParent("\nChọn thanh nhôm cha để bắt cỡ ke góc (hoặc Enter để bỏ qua): ");
            bool bySel = mode.StartsWith("Quét");
            RunBatchOrPoint(bySel, "\nQuét chọn các thanh nhôm / nút góc cần gắn ke góc: ", "\nChọn điểm đặt ke góc nhôm: ",
                "MF_KE_GOC_NHOM", true, parentMeta, (db, tr, pt, meta) =>
            {
                var id = MachineGuardEngine.GenerateAluCornerBracket(db, tr, size, pt);
                ContextSnapHelper.AttachMeta(db, tr, id, "FrameAccessory", $"Ke góc {size:F0}x{size:F0}", "Nhôm đúc",
                    pt, Vector3d.ZAxis, size, 0, size, "", parentMeta: meta);
                return $"Đã tạo ke góc nhôm {size:F0}x{size:F0}mm.";
            }, new[] { "MECH_FRAME" });
        }

        private static Vector3d BarDirOf(MechanicalPartMeta? meta, Extents3d ext)
        {
            if (meta != null)
            {
                var d = new Vector3d(meta.AxisDirX, meta.AxisDirY, meta.AxisDirZ);
                if (d.Length > 1e-6) return d.GetNormal();
            }
            double dx = ext.MaxPoint.X - ext.MinPoint.X, dy = ext.MaxPoint.Y - ext.MinPoint.Y, dz = ext.MaxPoint.Z - ext.MinPoint.Z;
            if (dz >= dx && dz >= dy) return Vector3d.ZAxis;
            return dx >= dy ? Vector3d.XAxis : Vector3d.YAxis;
        }

        [CommandMethod("MF_RANH_T_NUT")]
        public void MfRanhTNut()
        {
            var parentMeta = TryPickParent("\nChọn thanh nhôm cha (hoặc Enter để bỏ qua): ");
            string defBolt = parentMeta?.SectionSizeMm switch { <= 22 => "M5", <= 32 => "M6", _ => "M8" };

            var dlg = ComponentParamsDialog.Prompt(
                "MF_RANH_T_NUT",
                "T-Nut & Bulong rãnh nhôm",
                parentMeta != null ? $"Bám theo nhôm {parentMeta.Spec}" : "Chọn cỡ ren bulong đi kèm T-Nut",
                ParamFieldSpec.Combo("placeMode", "Cách đặt vị trí", new[] { "Chọn điểm thủ công (Snap)", "Quét chọn lỗ / thanh nhôm có sẵn" }, "Chọn điểm thủ công (Snap)"),
                ParamFieldSpec.Combo("bolt", "Cỡ ren", new[] { "M4", "M5", "M6", "M8" }, defBolt));
            if (dlg == null) return;

            double dia = dlg.GetString("bolt") switch { "M4" => 4.0, "M5" => 5.0, "M6" => 6.0, _ => 8.0 };
            bool bySel = dlg.GetString("placeMode").StartsWith("Quét");
            RunBatchOrPoint(bySel, "\nQuét chọn các lỗ / bu lông / thanh nhôm cần gắn T-Nut: ", "\nChọn điểm đặt T-Nut & Bulong: ",
                "MF_RANH_T_NUT", false, parentMeta, (db, tr, pt, meta) =>
            {
                var id = MachineGuardEngine.GenerateTNutBolt(db, tr, dia, pt);
                ContextSnapHelper.AttachMeta(db, tr, id, "Fastener", $"T-Nut M{dia:F0}", "Thép mạ niken / Inox",
                    pt, Vector3d.ZAxis, 0, dia, 0, "", parentMeta: meta);
                return $"Đã tạo cụm T-Nut + Bulong M{dia:F0}.";
            }, new[] { "MECH_FRAME", "MECH_FASTENER" });
        }

        [CommandMethod("MF_NAP_BIT_NHOM")]
        public void MfNapBitNhom()
        {
            var parentMeta = TryPickParent("\nChọn thanh nhôm cha để bắt nắp bít (hoặc Enter để bỏ qua): ");
            string defSize = parentMeta?.SectionSizeMm switch { <= 22 => "20x20", <= 32 => "30x30", _ => "40x40" };

            var dlg = ComponentParamsDialog.Prompt(
                "MF_NAP_BIT_NHOM",
                "Nắp bít đầu thanh nhôm",
                parentMeta != null ? $"Bám theo nhôm {parentMeta.Spec}" : "Chọn cỡ đầu thanh nhôm",
                ParamFieldSpec.Combo("placeMode", "Cách đặt vị trí", new[] { "Chọn điểm thủ công (Snap)", "Quét chọn thanh nhôm (tự gắn 2 đầu)" }, "Chọn điểm thủ công (Snap)"),
                ParamFieldSpec.Combo("size", "Kích thước", new[] { "20x20", "30x30", "40x40" }, defSize));
            if (dlg == null) return;

            double size = dlg.GetString("size") switch { "20x20" => 20.0, "30x30" => 30.0, _ => 40.0 };
            bool bySel = dlg.GetString("placeMode").StartsWith("Quét");
            RunBatchOrPoint(bySel, "\nQuét chọn các thanh nhôm cần bít 2 đầu: ", "\nChọn điểm đặt nắp bít đầu nhôm: ",
                "MF_NAP_BIT_NHOM", true, parentMeta, (db, tr, pt, meta) =>
            {
                var id = MachineGuardEngine.GenerateAluEndCap(db, tr, size, pt);
                ContextSnapHelper.AttachMeta(db, tr, id, "FrameAccessory", $"Nắp bít {size:F0}x{size:F0}", "Nhựa ABS",
                    pt, Vector3d.ZAxis, 0, 0, size, "", parentMeta: meta);
                return $"Đã tạo nắp bít đầu nhôm {size:F0}x{size:F0}mm.";
            }, new[] { "MECH_FRAME" });
        }

        [CommandMethod("MF_BAN_MA")]
        public void MfBanMa()
        {
            var dlg = ComponentParamsDialog.Prompt(
                "MF_BAN_MA",
                "Bản mã liên kết (MF_BAN_MA)",
                "Nhập kích thước bản mã và mảng lỗ bu lông",
                ParamFieldSpec.Combo("placeMode", "Cách đặt vị trí", new[] { "Chọn điểm thủ công (Snap)", "Quét chọn chân cột / thanh khung có sẵn" }, "Chọn điểm thủ công (Snap)"),
                ParamFieldSpec.Num("w", "Chiều rộng W", 300.0),
                ParamFieldSpec.Num("h", "Chiều cao H", 250.0),
                ParamFieldSpec.Num("t", "Độ dày t", 16.0),
                ParamFieldSpec.Num("rows", "Số hàng lỗ", 3.0, "lỗ"),
                ParamFieldSpec.Num("cols", "Số cột lỗ", 2.0, "lỗ"),
                ParamFieldSpec.Num("hole", "ĐK lỗ bu lông", 18.0),
                ParamFieldSpec.Check("is3d", "Tạo khối 3D Solid", true));
            if (dlg == null) return;

            var p = new GussetPlateParams
            {
                Width = dlg.GetDouble("w", 300.0),
                Height = dlg.GetDouble("h", 250.0),
                Thickness = dlg.GetDouble("t", 16.0),
                BoltRows = Math.Max(1, dlg.GetInt("rows", 3)),
                BoltCols = Math.Max(1, dlg.GetInt("cols", 2)),
                HoleDia = dlg.GetDouble("hole", 18.0),
                Is3D = dlg.GetBool("is3d", true)
            };

            bool bySel = dlg.GetString("placeMode").StartsWith("Quét");
            RunBatchOrPoint(bySel, "\nQuét chọn các chân cột / thanh khung cần gắn bản mã: ", "\nChọn góc đặt bản mã liên kết: ",
                "MF_BAN_MA", false, null, (db, tr, pt, meta) =>
            {
                // Khi gắn vào đáy cột: căn tâm XY và đặt mặt trên bản mã áp sát đáy cột (pt.Z - t)
                var placePt = bySel
                    ? new Point3d(pt.X - p.Width * 0.5, pt.Y - p.Height * 0.5, pt.Z - p.Thickness)
                    : pt;
                StructuralSteelEngine.GenerateGussetPlate(db, tr, p, placePt);
                return $"Đã tạo bản mã {p.Width:F0}x{p.Height:F0}xt={p.Thickness:F0}mm.";
            }, new[] { "MECH_FRAME", "MECH_FOOT", "STEEL_STRUCTURAL" }, TargetZAnchor.Bottom);
        }

        [CommandMethod("MF_GIA_DO")]
        public void MfGiaDo()
        {
            var dlg = ComponentParamsDialog.Prompt(
                "MF_GIA_DO",
                "Giá đỡ / Bracket tăng cứng",
                "Nhập kích thước giá đỡ L-Bracket",
                ParamFieldSpec.Combo("placeMode", "Cách đặt vị trí", new[] { "Chọn điểm thủ công (Snap)", "Quét chọn chân cột / thanh khung có sẵn" }, "Chọn điểm thủ công (Snap)"),
                ParamFieldSpec.Num("l", "Chiều dài chân đế", 120.0),
                ParamFieldSpec.Num("h", "Chiều cao thành đứng", 120.0),
                ParamFieldSpec.Num("w", "Bề rộng bản đỡ", 60.0));
            if (dlg == null) return;

            double l = dlg.GetDouble("l", 120.0);
            double h = dlg.GetDouble("h", 120.0);
            double w = dlg.GetDouble("w", 60.0);

            bool bySel = dlg.GetString("placeMode").StartsWith("Quét");
            RunBatchOrPoint(bySel, "\nQuét chọn các chân cột / thanh khung cần gắn giá đỡ: ", "\nChọn điểm đặt giá đỡ (Bracket): ",
                "MF_GIA_DO", false, null, (db, tr, pt, meta) =>
            {
                var id = MachineGuardEngine.GenerateSupportBracket(db, tr, l, h, w, pt);
                ContextSnapHelper.AttachMeta(db, tr, id, "Bracket", $"Giá đỡ {l:F0}x{w:F0}x{h:F0}", "Thép SS400",
                    pt, Vector3d.ZAxis, l, w, 0, "", parentMeta: meta);
                return $"Đã tạo giá đỡ L-Bracket {l:F0}x{w:F0}x{h:F0}mm.";
            }, new[] { "MECH_FRAME", "MECH_FOOT", "STEEL_STRUCTURAL", "STEEL_GUSSET", "MECH_PLATE" });
        }

        [CommandMethod("MF_CHAN_MAY")]
        public void MfChanMay()
        {
            var dlg = ComponentParamsDialog.Prompt(
                "MF_CHAN_MAY",
                "Chân máy tăng chỉnh (MF_CHAN_MAY)",
                "Nhập thông số đế cao su/thép và ty ren",
                ParamFieldSpec.Combo("placeMode", "Cách đặt vị trí", new[] { "Chọn điểm thủ công (Snap)", "Quét chọn chân cột / bản mã có sẵn" }, "Chọn điểm thủ công (Snap)"),
                ParamFieldSpec.Num("pad", "ĐK đế đỡ", 80.0),
                ParamFieldSpec.Num("stem", "ĐK ty ren M", 16.0),
                ParamFieldSpec.Num("len", "Chiều dài ty ren", 80.0),
                ParamFieldSpec.Check("is3d", "Tạo khối 3D Solid", true));
            if (dlg == null) return;

            var p = new MachineFootParams
            {
                PadDiameter = dlg.GetDouble("pad", 80.0),
                StemDiameter = dlg.GetDouble("stem", 16.0),
                StemLength = dlg.GetDouble("len", 80.0),
                Is3D = dlg.GetBool("is3d", true)
            };

            bool bySel = dlg.GetString("placeMode").StartsWith("Quét");
            RunBatchOrPoint(bySel, "\nQuét chọn các chân cột / bản mã cần gắn chân tăng chỉnh: ", "\nChọn tâm đặt chân đế tăng chỉnh: ",
                "MF_CHAN_MAY", false, null, (db, tr, pt, meta) =>
            {
                // Khi gắn dưới cột/bản mã: đặt mặt bích trên của chân tăng chỉnh áp sát đáy cột (pt.Z)
                double footTotalH = p.PadHeight + p.StemLength + 8.0;
                var placePt = bySel ? new Point3d(pt.X, pt.Y, pt.Z - footTotalH) : pt;
                var id = MachineFrameEngine.GenerateMachineFoot(db, tr, p, placePt);
                ContextSnapHelper.AttachMeta(db, tr, id, "FrameFoot", $"Chân đế D{p.PadDiameter:F0} M{p.StemDiameter:F0}", "Thép mạ Cr / Cao su",
                    placePt, Vector3d.ZAxis, p.StemLength, p.PadDiameter, 0, "", parentMeta: meta);
                return $"Đã tạo chân máy tăng chỉnh D{p.PadDiameter:F0} M{p.StemDiameter:F0}.";
            }, new[] { "MECH_FRAME", "STEEL_STRUCTURAL", "STEEL_GUSSET", "MECH_PLATE" }, TargetZAnchor.Bottom);
            ZoomFitView(p.Is3D);
        }

        [CommandMethod("MF_BANH_XE")]
        public void MfBanhXe()
        {
            var dlg = ComponentParamsDialog.Prompt(
                "MF_BANH_XE",
                "Bánh xe máy chịu tải (MF_BANH_XE)",
                "Nhập đường kính và bề rộng bánh xe",
                ParamFieldSpec.Combo("placeMode", "Cách đặt vị trí", new[] { "Chọn điểm thủ công (Snap)", "Quét chọn chân cột / bản mã có sẵn" }, "Chọn điểm thủ công (Snap)"),
                ParamFieldSpec.Num("dia", "Đường kính bánh xe", 100.0),
                ParamFieldSpec.Num("w", "Bề rộng bánh xe", 36.0));
            if (dlg == null) return;

            double dia = dlg.GetDouble("dia", 100.0);
            double w = dlg.GetDouble("w", 36.0);

            bool bySel = dlg.GetString("placeMode").StartsWith("Quét");
            RunBatchOrPoint(bySel, "\nQuét chọn các chân cột / bản mã cần gắn bánh xe: ", "\nChọn điểm tiếp đất đặt bánh xe: ",
                "MF_BANH_XE", false, null, (db, tr, pt, meta) =>
            {
                // Khi gắn dưới cột/bản mã: mặt bích trên của bánh xe (Z = dia + 26) áp sát đáy cột (pt.Z)
                double casterTotalH = dia + 26.0;
                var placePt = bySel ? new Point3d(pt.X, pt.Y, pt.Z - casterTotalH) : pt;
                var id = MachineGuardEngine.GenerateCasterWheel(db, tr, dia, w, placePt);
                ContextSnapHelper.AttachMeta(db, tr, id, "FrameFoot", $"Bánh xe D{dia:F0}x{w:F0}", "PU / Thép",
                    placePt, Vector3d.ZAxis, dia, dia, 0, "", parentMeta: meta);
                return $"Đã tạo bánh xe chịu tải D{dia:F0}x{w:F0}mm.";
            }, new[] { "MECH_FRAME", "STEEL_STRUCTURAL", "STEEL_GUSSET", "MECH_PLATE" }, TargetZAnchor.Bottom);
            ZoomFitView(true);
        }

        [CommandMethod("MF_TAM_CHE")]
        public void MfTamChe() => PromptAndBuildGuard("MF_TAM_CHE", "Tấm che bảo vệ khung máy", "Solid");

        [CommandMethod("MF_KINH_CHE")]
        public void MfKinhChe() => PromptAndBuildGuard("MF_KINH_CHE", "Cửa sổ kính quan sát Polycarbonate", "Window");

        [CommandMethod("MF_LUOI_BAO_VE")]
        public void MfLuoiBaoVe() => PromptAndBuildGuard("MF_LUOI_BAO_VE", "Lưới bảo vệ (Mesh Guard)", "Mesh");

        private static void PromptAndBuildGuard(string cmdTag, string title, string kind)
        {
            var dlg = ComponentParamsDialog.Prompt(
                cmdTag, title, "Chọn thanh dầm trên khung để tự dựng vách/lưới bảo vệ áp sát mặt ngoài",
                ParamFieldSpec.Combo("placeMode", "Cách đặt vị trí", new[] { "Chọn thanh dầm trên khung (tự gá mặt ngoài)", "Chọn 1 điểm thủ công" }, "Chọn thanh dầm trên khung (tự gá mặt ngoài)"),
                ParamFieldSpec.Num("w", "Chiều rộng W", 800.0),
                ParamFieldSpec.Num("h", "Chiều cao H", 700.0));
            if (dlg == null) return;

            double w = dlg.GetDouble("w", 800.0);
            double h = dlg.GetDouble("h", 700.0);

            if (dlg.GetString("placeMode").StartsWith("Chọn thanh"))
            {
                var doc = Application.DocumentManager.MdiActiveDocument;
                if (doc == null) return;
                var ed = doc.Editor;
                if (!DrawingUnitsGuard.Confirm(doc)) return;

                var pick = ed.GetEntity($"\nChọn thanh dầm ngang trên khung để gắn {title}: ");
                if (pick.Status != PromptStatus.OK) return;

                using (doc.LockDocument())
                using (var tr = doc.Database.TransactionManager.StartTransaction())
                {
                    if (!TryComputeBeamMount(ed, doc.Database, tr, pick, out var anchorOnBeam, out var horiz, out var outDir, out var beamExt, out var beamMeta))
                        return;

                    double halfProfile = beamMeta != null && beamMeta.SectionSizeMm > 1 ? beamMeta.SectionSizeMm * 0.5 : 20.0;
                    double beamLen = Math.Abs((beamExt.MaxPoint - beamExt.MinPoint).DotProduct(horiz));
                    if (w <= 0) w = Math.Max(200.0, beamLen);
                    var xAxis = horiz;
                    var zAxis = Vector3d.ZAxis;
                    var yAxis = zAxis.CrossProduct(xAxis).GetNormal();
                    var mountPt = new Point3d(anchorOnBeam.X, anchorOnBeam.Y, beamExt.MaxPoint.Z)
                                  - xAxis * (w * 0.5)
                                  + outDir * (halfProfile + 14.0);

                    var id = MachineGuardEngine.GenerateSafetyGuard(doc.Database, tr, kind, w, h, Point3d.Origin);
                    var align = Matrix3d.AlignCoordinateSystem(
                        Point3d.Origin, Vector3d.XAxis, Vector3d.YAxis, Vector3d.ZAxis,
                        mountPt, xAxis, yAxis, zAxis);
                    if (tr.GetObject(id, OpenMode.ForWrite) is Entity guardEnt)
                        guardEnt.TransformBy(align);

                    ContextSnapHelper.AttachMeta(doc.Database, tr, id, "SafetyGuard", $"{title} {w:F0}x{h:F0}", "Thép / Polycarbonate",
                        mountPt, yAxis, 25.0, 0, w, "", parentMeta: beamMeta);
                    tr.Commit();
                    ed.WriteMessage($"\n[{cmdTag}] Đã gắn {title} {w:F0}x{h:F0}mm lên mặt ngoài dầm.");
                }
                DrawingEventHub.NotifyManualChange(cmdTag);
                return;
            }

            RunAtPoint($"\nChọn điểm đặt {title}: ", cmdTag, (db, tr, pt) =>
            {
                MachineGuardEngine.GenerateSafetyGuard(db, tr, kind, w, h, pt);
                return $"Đã tạo {title} {w:F0}x{h:F0}mm.";
            });
        }

        [CommandMethod("MF_BAN_LE_KHOA")]
        public void MfBanLeKhoa()
        {
            var dlg = ComponentParamsDialog.Prompt(
                "MF_BAN_LE_KHOA",
                "Bản lề / Khóa cửa che",
                "Nhập chiều dài cánh bản lề",
                ParamFieldSpec.Num("len", "Chiều dài cánh bản lề", 45.0));
            if (dlg == null) return;

            double len = dlg.GetDouble("len", 45.0);
            RunAtPoint("\nChọn điểm đặt bản lề / khóa cửa che: ", "MF_BAN_LE_KHOA", (db, tr, pt) =>
            {
                MachineGuardEngine.GenerateHingeLatch(db, tr, len, pt);
                return $"Đã tạo bản lề / khóa L={len:F0}mm.";
            });
        }

        [CommandMethod("AXIS_GRID")]
        public void AxisGridCommand()
        {
            var dlg = ComponentParamsDialog.Prompt(
                "AXIS_GRID",
                "Lưới Trục Kết Cấu (AXIS_GRID)",
                "Nhập khoảng cách các hàng dọc (X) và hàng ngang (Y) cách nhau bởi dấu phẩy",
                ParamFieldSpec.Str("xSpans", "Khoảng cách trục dọc X (1,2,3...)", "600,800,600"),
                ParamFieldSpec.Str("ySpans", "Khoảng cách trục ngang Y (A,B,C...)", "400,400"),
                ParamFieldSpec.Num("bubbleR", "Bán kính vòng trục", 45.0),
                ParamFieldSpec.Num("overhang", "Đoạn nhô đầu trục", 150.0),
                ParamFieldSpec.Check("withDims", "Ghi kích thước nhịp & tổng", true));
            if (dlg == null) return;

            var xSpans = ParseGridSpans(dlg.GetString("xSpans", "600,800,600")) ?? new System.Collections.Generic.List<double> { 600, 800, 600 };
            var ySpans = ParseGridSpans(dlg.GetString("ySpans", "400,400")) ?? new System.Collections.Generic.List<double> { 400, 400 };
            double bubbleR = Math.Max(15.0, dlg.GetDouble("bubbleR", 45.0));
            double overhang = Math.Max(40.0, dlg.GetDouble("overhang", 150.0));
            bool withDims = dlg.GetBool("withDims", true);

            RunAtPoint("\nChọn góc gốc đặt lưới trục (Xoay90 nếu cần): ", "AXIS_GRID",
                (db, tr, pt) => DrawAxisGrid(db, tr, pt, xSpans, ySpans, bubbleR, overhang, withDims),
                pickEntityFirst: false);
        }

        internal static string DrawAxisGrid(Database db, Transaction tr, Point3d pt,
            System.Collections.Generic.IReadOnlyList<double> xSpans, System.Collections.Generic.IReadOnlyList<double> ySpans,
            double bubbleR, double overhang, bool withDims)
        {
            LayerHelper.EnsureLayer(db, tr, "GRID_AXIS", 1);
            LayerHelper.EnsureLayer(db, tr, "GRID_DIM", 3);

            var xs = new System.Collections.Generic.List<double> { 0.0 };
            foreach (var s in xSpans) xs.Add(xs[^1] + s);
            var ys = new System.Collections.Generic.List<double> { 0.0 };
            foreach (var s in ySpans) ys.Add(ys[^1] + s);
            double totalX = xs[^1];
            double totalY = ys[^1];

            // 1. Đường trục dọc (1, 2, 3...) + vòng tròn 2 đầu
            for (int i = 0; i < xs.Count; i++)
            {
                double x = pt.X + xs[i];
                var line = new Line(new Point3d(x, pt.Y - overhang, pt.Z), new Point3d(x, pt.Y + totalY + overhang, pt.Z)) { Layer = "GRID_AXIS" };
                db.AppendToModelSpace(tr, line);

                string label = (i + 1).ToString();
                AddGridBubble(db, tr, new Point3d(x, pt.Y - overhang - bubbleR, pt.Z), bubbleR, label);
                AddGridBubble(db, tr, new Point3d(x, pt.Y + totalY + overhang + bubbleR, pt.Z), bubbleR, label);
            }

            // 2. Đường trục ngang (A, B, C...) + vòng tròn 2 đầu
            for (int j = 0; j < ys.Count; j++)
            {
                double y = pt.Y + ys[j];
                var line = new Line(new Point3d(pt.X - overhang, y, pt.Z), new Point3d(pt.X + totalX + overhang, y, pt.Z)) { Layer = "GRID_AXIS" };
                db.AppendToModelSpace(tr, line);

                string label = ((char)('A' + (j % 26))).ToString();
                AddGridBubble(db, tr, new Point3d(pt.X - overhang - bubbleR, y, pt.Z), bubbleR, label);
                AddGridBubble(db, tr, new Point3d(pt.X + totalX + overhang + bubbleR, y, pt.Z), bubbleR, label);
            }

            // 3. Kích thước nhịp & tổng (nếu bật)
            if (withDims)
            {
                double dimOff1 = overhang * 0.55;
                double dimOff2 = overhang * 0.85;
                for (int i = 0; i < xs.Count - 1; i++)
                {
                    var p1 = new Point3d(pt.X + xs[i], pt.Y, pt.Z);
                    var p2 = new Point3d(pt.X + xs[i + 1], pt.Y, pt.Z);
                    db.AppendToModelSpace(tr, new AlignedDimension(p1, p2, new Point3d((p1.X + p2.X) * 0.5, pt.Y - dimOff1, pt.Z), string.Empty, db.Dimstyle) { Layer = "GRID_DIM" });
                    var p1T = new Point3d(pt.X + xs[i], pt.Y + totalY, pt.Z);
                    var p2T = new Point3d(pt.X + xs[i + 1], pt.Y + totalY, pt.Z);
                    db.AppendToModelSpace(tr, new AlignedDimension(p1T, p2T, new Point3d((p1.X + p2.X) * 0.5, pt.Y + totalY + dimOff1, pt.Z), string.Empty, db.Dimstyle) { Layer = "GRID_DIM" });
                }
                db.AppendToModelSpace(tr, new AlignedDimension(pt, new Point3d(pt.X + totalX, pt.Y, pt.Z), new Point3d(pt.X + totalX * 0.5, pt.Y - dimOff2, pt.Z), string.Empty, db.Dimstyle) { Layer = "GRID_DIM" });
                db.AppendToModelSpace(tr, new AlignedDimension(new Point3d(pt.X, pt.Y + totalY, pt.Z), new Point3d(pt.X + totalX, pt.Y + totalY, pt.Z), new Point3d(pt.X + totalX * 0.5, pt.Y + totalY + dimOff2, pt.Z), string.Empty, db.Dimstyle) { Layer = "GRID_DIM" });

                for (int j = 0; j < ys.Count - 1; j++)
                {
                    var p1 = new Point3d(pt.X, pt.Y + ys[j], pt.Z);
                    var p2 = new Point3d(pt.X, pt.Y + ys[j + 1], pt.Z);
                    db.AppendToModelSpace(tr, new AlignedDimension(p1, p2, new Point3d(pt.X - dimOff1, (p1.Y + p2.Y) * 0.5, pt.Z), string.Empty, db.Dimstyle) { Layer = "GRID_DIM" });
                    var p1R = new Point3d(pt.X + totalX, pt.Y + ys[j], pt.Z);
                    var p2R = new Point3d(pt.X + totalX, pt.Y + ys[j + 1], pt.Z);
                    db.AppendToModelSpace(tr, new AlignedDimension(p1R, p2R, new Point3d(pt.X + totalX + dimOff1, (p1.Y + p2.Y) * 0.5, pt.Z), string.Empty, db.Dimstyle) { Layer = "GRID_DIM" });
                }
                db.AppendToModelSpace(tr, new AlignedDimension(pt, new Point3d(pt.X, pt.Y + totalY, pt.Z), new Point3d(pt.X - dimOff2, pt.Y + totalY * 0.5, pt.Z), string.Empty, db.Dimstyle) { Layer = "GRID_DIM" });
                db.AppendToModelSpace(tr, new AlignedDimension(new Point3d(pt.X + totalX, pt.Y, pt.Z), new Point3d(pt.X + totalX, pt.Y + totalY, pt.Z), new Point3d(pt.X + totalX + dimOff2, pt.Y + totalY * 0.5, pt.Z), string.Empty, db.Dimstyle) { Layer = "GRID_DIM" });
            }

            return $"Đã tạo lưới trục {xs.Count}x{ys.Count} ({totalX:0}x{totalY:0}mm).";
        }

        private static void AddGridBubble(Database db, Transaction tr, Point3d center, double radius, string label)
        {
            db.AppendToModelSpace(tr, new Circle(center, Vector3d.ZAxis, radius) { Layer = "GRID_DIM" });
            var text = new DBText
            {
                TextString = label,
                Height = radius * 1.1,
                Layer = "GRID_DIM",
                HorizontalMode = TextHorizontalMode.TextCenter,
                VerticalMode = TextVerticalMode.TextVerticalMid,
                AlignmentPoint = center,
                Position = center
            };
            db.AppendToModelSpace(tr, text);
        }

        [CommandMethod("FRAME_GEN")]
        public void FrameGen()
        {
            var presets = new[]
            {
                ParamPreset.Create("Băng tải nhẹ (2000×500)", ("sourceMode", "Nhập kích thước L × W × H"), ("l", "2000"), ("w", "500"), ("h", "800"), ("span", "1000"), ("feet", "True"), ("top", "False")),
                ParamPreset.Create("Băng tải dài (4000×600)", ("sourceMode", "Nhập kích thước L × W × H"), ("l", "4000"), ("w", "600"), ("h", "850"), ("span", "1000"), ("feet", "True"), ("top", "False")),
                ParamPreset.Create("Bàn thao tác (1500×700)", ("sourceMode", "Nhập kích thước L × W × H"), ("l", "1500"), ("w", "700"), ("h", "750"), ("span", "0"), ("feet", "True"), ("top", "True"))
            };
            var dlg = ComponentParamsDialog.PromptWithPresets(
                "FRAME_GEN",
                "Dựng Khung Máy & Phương Án Cắt (FRAME_GEN)",
                "Có thể quét chọn lưới trục AXIS_GRID để đặt cột & chân tăng chỉnh đúng từng nút giao",
                presets,
                ParamFieldSpec.Combo("sourceMode", "Nguồn dựng khung", new[] { "Quét chọn lưới trục (AXIS_GRID)", "Nhập kích thước L × W × H" }, "Quét chọn lưới trục (AXIS_GRID)"),
                ParamFieldSpec.Num("l", "Chiều dài bao L", 2000.0),
                ParamFieldSpec.Num("w", "Chiều rộng bao W", 800.0),
                ParamFieldSpec.Num("h", "Chiều cao bao H", 850.0),
                ParamFieldSpec.Combo("profile", "Quy cách thanh", FrameCutPlanCalculator.ProfileNames.ToArray(), "Nhôm 4040"),
                ParamFieldSpec.Combo("joint", "Kiểu cắt góc", new[] { "Butt/Trim (lùi đầu + gap)", "Miter 45° (khung trên)" }, "Butt/Trim (lùi đầu + gap)"),
                ParamFieldSpec.Num("gap", "Khe hở lắp ghép mỗi đầu", 0.5),
                ParamFieldSpec.Num("span", "Nhịp tối đa (thêm giằng giữa), 0 = không", 1000.0),
                ParamFieldSpec.Num("bottom", "Cao độ giằng đáy, 0 = tự động", 0.0),
                ParamFieldSpec.Num("tiers", "Số tầng giằng trung gian", 0.0, "tầng"),
                ParamFieldSpec.Num("postSpan", "Khoảng cột tối đa (thêm cột giữa), 0 = 4 cột", 0.0),
                ParamFieldSpec.Check("feet", "Gắn 4 chân tăng chỉnh", true),
                ParamFieldSpec.Check("top", "Thêm tấm mặt bàn", false));
            if (dlg == null) return;

            double L = dlg.GetDouble("l", 2000.0);
            double W = dlg.GetDouble("w", 800.0);
            double H = dlg.GetDouble("h", 850.0);
            string profileKey = dlg.GetString("profile", "Nhôm 4040");
            var jointStyle = dlg.GetString("joint").StartsWith("Miter")
                ? FrameJointStyle.Miter45
                : FrameJointStyle.ButtTrim;
            double gap = dlg.GetDouble("gap", 0.5);
            double span = dlg.GetDouble("span", 1000.0);
            double bottom = dlg.GetDouble("bottom", 0.0);
            bool feet = dlg.GetBool("feet", true);
            bool top = dlg.GetBool("top", false);
            int tierCount = Math.Max(0, Math.Min(5, dlg.GetInt("tiers", 0)));
            double postSpan = Math.Max(0, dlg.GetDouble("postSpan", 0.0));
            var projectSettings = ProjectSettingsService.Read(Application.DocumentManager.MdiActiveDocument.Database);

            if (dlg.GetString("sourceMode").StartsWith("Quét"))
            {
                var doc = Application.DocumentManager.MdiActiveDocument;
                if (doc == null) return;
                var ed = doc.Editor;
                if (!DrawingUnitsGuard.Confirm(doc)) return;

                var filter = new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "LINE") });
                var selRes = ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\nQuét chọn các đường lưới trục (AXIS_GRID): " }, filter);
                if (selRes.Status != PromptStatus.OK || selRes.Value == null) return;

                using (doc.LockDocument())
                using (var tr = doc.Database.TransactionManager.StartTransaction())
                {
                    var xLines = new System.Collections.Generic.List<double>();
                    var yLines = new System.Collections.Generic.List<double>();
                    double gridZ = 0.0;
                    bool hasZ = false;
                    foreach (ObjectId id in selRes.Value.GetObjectIds())
                    {
                        if (tr.GetObject(id, OpenMode.ForRead) is not Line ln) continue;
                        if (!hasZ) { gridZ = ln.StartPoint.Z; hasZ = true; }
                        double dx = Math.Abs(ln.EndPoint.X - ln.StartPoint.X);
                        double dy = Math.Abs(ln.EndPoint.Y - ln.StartPoint.Y);
                        if (dy >= dx) xLines.Add((ln.StartPoint.X + ln.EndPoint.X) * 0.5);
                        else yLines.Add((ln.StartPoint.Y + ln.EndPoint.Y) * 0.5);
                    }
                    var xs = ClusterCoords(xLines, 1.0);
                    var ys = ClusterCoords(yLines, 1.0);
                    if (xs.Count < 2 || ys.Count < 2)
                    {
                        ed.WriteMessage("\n[FRAME_GEN] Cần ít nhất 2 đường trục dọc (X) và 2 đường trục ngang (Y).");
                        return;
                    }
                    var spansX = new System.Collections.Generic.List<double>();
                    for (int i = 0; i < xs.Count - 1; i++) spansX.Add(xs[i + 1] - xs[i]);
                    var spansY = new System.Collections.Generic.List<double>();
                    for (int j = 0; j < ys.Count - 1; j++) spansY.Add(ys[j + 1] - ys[j]);

                    var prof = FrameCutPlanCalculator.ResolveProfile(profileKey);
                    var pt = new Point3d(xs[0] - prof.WidthMm * 0.5, ys[0] - prof.HeightMm * 0.5, gridZ);
                    var plan = FrameCutPlanCalculator.CalculatePlan(L, W, H, profileKey, jointStyle, gap, feet, top, pt.X, pt.Y, pt.Z, span, bottom,
                        projectSettings.StructuralSteelMaterial, projectSettings.AluminumMaterial, tierCount, postSpan, spansX, spansY);
                    string rebuildJson = System.Text.Json.JsonSerializer.Serialize(new FrameRebuildParameters
                    {
                        Length = plan.OverallL, Width = plan.OverallW, Height = H, ProfileKey = profileKey, JointStyle = jointStyle,
                        GapMillimeters = gap, MaxSpanMillimeters = span, BottomBeamHeightMillimeters = bottom,
                        IncludeFeet = feet, IncludeTopPlate = top,
                        SteelMaterial = projectSettings.StructuralSteelMaterial, AluminumMaterial = projectSettings.AluminumMaterial,
                        IntermediateTierCount = tierCount, MaxPostSpanMillimeters = postSpan
                    });
                    var ids = MachineFrameEngine.GenerateParametricCutFrame(doc.Database, tr, plan, pt, rebuildJson);
                    tr.Commit();
                    ed.WriteMessage($"\n[FRAME_GEN] Đã dựng khung theo lưới {xs.Count}x{ys.Count} ({plan.OverallL:F0}x{plan.OverallW:F0}x{H:F0}) gồm {ids.Count} chi tiết.");
                }
                DrawingEventHub.NotifyManualChange("FRAME_GEN");
                ZoomFitView(true);
                return;
            }

            RunAtPoint("\nChọn góc gốc đặt khung máy 3D: ", "FRAME_GEN", (db, tr, pt) =>
            {
                var plan = FrameCutPlanCalculator.CalculatePlan(L, W, H, profileKey, jointStyle, gap, feet, top, pt.X, pt.Y, pt.Z, span, bottom,
                    projectSettings.StructuralSteelMaterial, projectSettings.AluminumMaterial, tierCount, postSpan);
                string rebuildJson = System.Text.Json.JsonSerializer.Serialize(new FrameRebuildParameters
                {
                    Length = L, Width = W, Height = H, ProfileKey = profileKey, JointStyle = jointStyle,
                    GapMillimeters = gap, MaxSpanMillimeters = span, BottomBeamHeightMillimeters = bottom,
                    IncludeFeet = feet, IncludeTopPlate = top,
                    SteelMaterial = projectSettings.StructuralSteelMaterial, AluminumMaterial = projectSettings.AluminumMaterial,
                    IntermediateTierCount = tierCount, MaxPostSpanMillimeters = postSpan
                });
                var ids = MachineFrameEngine.GenerateParametricCutFrame(db, tr, plan, pt, rebuildJson);

                var ed = Application.DocumentManager.MdiActiveDocument.Editor;
                foreach (var w in plan.Warnings)
                {
                    ed.WriteMessage($"\n  ! {w}");
                    AutoCAD.Shared.UI.WarningCenter.Add("FRAME_GEN", w.ToString() ?? string.Empty);
                }
                ed.WriteMessage("\n  Phiếu cắt sơ bộ:");
                foreach (var g in plan.Members.GroupBy(m => (m.CutLengthMm, m.EndCuts)).OrderByDescending(g => g.Key.CutLengthMm))
                    ed.WriteMessage($"\n   {g.Count(),2} × L={g.Key.CutLengthMm:0.#} mm  cắt {g.Key.EndCuts}  ({string.Join(", ", g.Select(m => m.Role).Distinct())})");
                ed.WriteMessage("\n  → Chạy CUT_OPTIMIZE để xếp vào cây 6m, MACHINE_BOM để lập BOM + Excel.");

                return $"Đã dựng khung {plan.Profile.SpecCode} ({jointStyle}) | {ids.Count} cấu kiện | tổng dài {plan.TotalCutLengthM:0.00} m | KL thanh ≈ {plan.TotalMassKg:0.##} kg.";
            }, pickEntityFirst: false);
            ZoomFitView(true);
        }

        private static System.Collections.Generic.List<double> ClusterCoords(System.Collections.Generic.List<double> values, double tol)
        {
            values.Sort();
            var res = new System.Collections.Generic.List<double>();
            foreach (var v in values)
            {
                if (res.Count == 0 || Math.Abs(v - res[^1]) > tol) res.Add(v);
            }
            return res;
        }

        private static System.Collections.Generic.List<double>? ParseGridSpans(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return null;
            var list = new System.Collections.Generic.List<double>();
            foreach (var part in raw.Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (double.TryParse(part.Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double v) && v > 20.0)
                    list.Add(v);
            }
            return list.Count > 0 ? list : null;
        }

        // ============================================================
        // 2. TRUYỀN ĐỘNG (TRANSMISSION)
        // ============================================================
        [CommandMethod("GEAR_GEN")]
        public void GearGen()
        {
            var parentMeta = TryPickParent("\nChọn trục lắp bánh răng (hoặc Enter để bỏ qua): ");
            double defBore = parentMeta?.DiameterMm > 0 ? parentMeta.DiameterMm : 25.0;

            var dlg = ComponentParamsDialog.Prompt(
                "GEAR_GEN",
                "Bánh răng trụ răng thẳng (GEAR_GEN)",
                parentMeta != null ? $"Lắp lên {parentMeta.Category} ({parentMeta.Spec})" : "Nhập thông số Module, Số răng Z và lỗ trục",
                ParamFieldSpec.Combo("placeMode", "Cách đặt vị trí", new[] { "Chọn điểm thủ công (Snap)", "Quét chọn các trục có sẵn" }, "Chọn điểm thủ công (Snap)"),
                ParamFieldSpec.Num("mod", "Module m", 3.0, ""),
                ParamFieldSpec.Num("z", "Số răng Z", 24.0, "răng"),
                ParamFieldSpec.Num("b", "Bề dày răng B", 25.0),
                ParamFieldSpec.Num("bore", "ĐK lỗ trục d", defBore),
                ParamFieldSpec.Num("hub", "ĐK moay-ơ", Math.Round(defBore * 1.8, 0)),
                ParamFieldSpec.Check("is3d", "Tạo khối 3D Solid", true));
            if (dlg == null) return;

            var p = new SpurGearParams
            {
                Module = dlg.GetDouble("mod", 3.0),
                TeethCount = Math.Max(8, dlg.GetInt("z", 24)),
                Thickness = dlg.GetDouble("b", 25.0),
                BoreDiameter = dlg.GetDouble("bore", defBore),
                HubDiameter = dlg.GetDouble("hub", 45.0),
                Is3D = dlg.GetBool("is3d", true)
            };

            bool bySel = dlg.GetString("placeMode").StartsWith("Quét");
            RunBatchOrPoint(bySel, "\nQuét chọn các trục cần lắp bánh răng: ", "\nChọn tâm đặt bánh răng: ",
                "GEAR_GEN", true, parentMeta, (db, tr, pt, meta) =>
            {
                var id = TransmissionEngine.GenerateSpurGear(db, tr, p, pt);
                ContextSnapHelper.AttachMeta(db, tr, id, "Gear", $"m{p.Module:F1} Z{p.TeethCount} d{p.BoreDiameter:F0}", "Thép 45# tôi cao tần",
                    pt, Vector3d.ZAxis, p.Thickness, p.BoreDiameter, 0, "", parentMeta: meta);
                return $"Đã tạo bánh răng trụ m={p.Module:F1} Z={p.TeethCount} (d={p.BoreDiameter:F0}mm).";
            });
        }

        [CommandMethod("PULLEY_GEN")]
        public void PulleyGen()
        {
            var parentMeta = TryPickParent("\nChọn trục lắp puly (hoặc Enter để bỏ qua): ");
            double defBore = parentMeta?.DiameterMm > 0 ? parentMeta.DiameterMm : 24.0;

            var dlg = ComponentParamsDialog.Prompt(
                "PULLEY_GEN",
                "Puly & Dây đai (PULLEY_GEN)",
                parentMeta != null ? $"Lắp lên {parentMeta.Category} ({parentMeta.Spec})" : "Nhập đường kính 2 puly và khoảng cách tâm",
                ParamFieldSpec.Combo("placeMode", "Cách đặt vị trí", new[] { "Chọn điểm thủ công (Snap)", "Quét chọn các trục có sẵn" }, "Chọn điểm thủ công (Snap)"),
                ParamFieldSpec.Num("d1", "Đường kính Puly 1", 100.0),
                ParamFieldSpec.Num("d2", "Đường kính Puly 2", 160.0),
                ParamFieldSpec.Num("w", "Bề rộng bản đai", 36.0),
                ParamFieldSpec.Num("bore", "ĐK lỗ trục", defBore),
                ParamFieldSpec.Num("dist", "Khoảng cách tâm C", 350.0),
                ParamFieldSpec.Check("pair", "Dựng cặp 2 Puly + Dây đai", true),
                ParamFieldSpec.Check("is3d", "Tạo khối 3D Solid", true));
            if (dlg == null) return;

            var p = new PulleyBeltParams
            {
                Diameter1 = dlg.GetDouble("d1", 100.0),
                Diameter2 = dlg.GetDouble("d2", 160.0),
                Width = dlg.GetDouble("w", 36.0),
                BoreDiameter = dlg.GetDouble("bore", defBore),
                CenterDistance = dlg.GetDouble("dist", 350.0),
                CreateBeltPair = dlg.GetBool("pair", true),
                Is3D = dlg.GetBool("is3d", true)
            };

            bool bySel = dlg.GetString("placeMode").StartsWith("Quét");
            RunBatchOrPoint(bySel, "\nQuét chọn các trục cần lắp puly: ", "\nChọn tâm đặt Puly 1: ",
                "PULLEY_GEN", true, parentMeta, (db, tr, pt, meta) =>
            {
                var ids = TransmissionEngine.GeneratePulleyAndBelt(db, tr, p, pt);
                ContextSnapHelper.AttachMetaToList(db, tr, ids, "Pulley", $"D{p.Diameter1:F0}/D{p.Diameter2:F0} d{p.BoreDiameter:F0}", "Nhôm / Gang đúc",
                    pt, Vector3d.ZAxis, p.Width, p.BoreDiameter, 0, "", parentMeta: meta);
                return $"Đã tạo Puly D{p.Diameter1:F0}/D{p.Diameter2:F0}.";
            });
        }

        [CommandMethod("SPROCKET_GEN")]
        public void SprocketGen()
        {
            var parentMeta = TryPickParent("\nChọn trục lắp đĩa xích (hoặc Enter để bỏ qua): ");
            double defBore = parentMeta?.DiameterMm > 0 ? parentMeta.DiameterMm : 25.0;

            var dlg = ComponentParamsDialog.Prompt(
                "SPROCKET_GEN",
                "Đĩa xích truyền động (SPROCKET_GEN)",
                parentMeta != null ? $"Lắp lên {parentMeta.Category} ({parentMeta.Spec})" : "Chọn bước xích ANSI và số răng Z",
                ParamFieldSpec.Combo("placeMode", "Cách đặt vị trí", new[] { "Chọn điểm thủ công (Snap)", "Quét chọn các trục có sẵn" }, "Chọn điểm thủ công (Snap)"),
                ParamFieldSpec.Combo("chain", "Chuẩn bước xích", new[] { "ANSI #35 (9.525mm)", "ANSI #40 (12.7mm)", "ANSI #50 (15.875mm)", "ANSI #60 (19.05mm)" }, "ANSI #40 (12.7mm)"),
                ParamFieldSpec.Num("z", "Số răng Z", 18.0, "răng"),
                ParamFieldSpec.Num("t", "Độ dày đĩa xích", 8.0),
                ParamFieldSpec.Num("bore", "ĐK lỗ trục", defBore),
                ParamFieldSpec.Check("is3d", "Tạo khối 3D Solid", true));
            if (dlg == null) return;

            double pitch = dlg.GetString("chain") switch
            {
                string s when s.Contains("#35") => 9.525,
                string s when s.Contains("#50") => 15.875,
                string s when s.Contains("#60") => 19.05,
                _ => 12.7
            };
            var p = new SprocketParams
            {
                Pitch = pitch,
                TeethCount = Math.Max(8, dlg.GetInt("z", 18)),
                Thickness = dlg.GetDouble("t", 8.0),
                BoreDiameter = dlg.GetDouble("bore", defBore),
                Is3D = dlg.GetBool("is3d", true)
            };

            bool bySel = dlg.GetString("placeMode").StartsWith("Quét");
            RunBatchOrPoint(bySel, "\nQuét chọn các trục cần lắp đĩa xích: ", "\nChọn tâm đặt đĩa xích: ",
                "SPROCKET_GEN", true, parentMeta, (db, tr, pt, meta) =>
            {
                var id = TransmissionEngine.GenerateSprocket(db, tr, p, pt);
                ContextSnapHelper.AttachMeta(db, tr, id, "Sprocket", $"P{p.Pitch:F1} Z{p.TeethCount} d{p.BoreDiameter:F0}", "Thép C45",
                    pt, Vector3d.ZAxis, p.Thickness, p.BoreDiameter, 0, "", parentMeta: meta);
                return $"Đã tạo đĩa xích P={p.Pitch:F2}mm Z={p.TeethCount}.";
            });
        }

        [CommandMethod("COUPLING_GEN")]
        public void CouplingGen()
        {
            var parentMeta = TryPickParent("\nChọn trục lắp khớp nối (hoặc Enter để bỏ qua): ");
            double defBore = parentMeta?.DiameterMm > 0 ? parentMeta.DiameterMm : 24.0;

            var dlg = ComponentParamsDialog.Prompt(
                "COUPLING_GEN",
                "Khớp nối trục (COUPLING_GEN)",
                parentMeta != null ? $"Nối vào {parentMeta.Category} ({parentMeta.Spec})" : "Nhập thông số khớp nối trục",
                ParamFieldSpec.Combo("placeMode", "Cách đặt vị trí", new[] { "Chọn điểm thủ công (Snap)", "Quét chọn các đầu trục có sẵn" }, "Chọn điểm thủ công (Snap)"),
                ParamFieldSpec.Num("od", "Đường kính ngoài OD", Math.Round(defBore * 2.6, 0)),
                ParamFieldSpec.Num("len", "Chiều dài khớp nối L", 90.0),
                ParamFieldSpec.Num("bore", "Đường kính lỗ trục d", defBore),
                ParamFieldSpec.Check("is3d", "Tạo khối 3D Solid", true));
            if (dlg == null) return;

            var p = new CouplingParams
            {
                OuterDiameter = dlg.GetDouble("od", 65.0),
                Length = dlg.GetDouble("len", 90.0),
                BoreDiameter = dlg.GetDouble("bore", defBore),
                Is3D = dlg.GetBool("is3d", true)
            };

            bool bySel = dlg.GetString("placeMode").StartsWith("Quét");
            RunBatchOrPoint(bySel, "\nQuét chọn các trục cần gắn khớp nối: ", "\nChọn điểm đặt khớp nối trục: ",
                "COUPLING_GEN", true, parentMeta, (db, tr, pt, meta) =>
            {
                var id = TransmissionEngine.GenerateCoupling(db, tr, p, pt);
                ContextSnapHelper.AttachMeta(db, tr, id, "Coupling", $"D{p.OuterDiameter:F0}x{p.Length:F0} d{p.BoreDiameter:F0}", "Hợp kim nhôm / Gang",
                    pt, Vector3d.XAxis, p.Length, p.BoreDiameter, 0, "", parentMeta: meta);
                return $"Đã tạo khớp nối D{p.OuterDiameter:F0}x{p.Length:F0} d={p.BoreDiameter:F0}.";
            });
        }

        [CommandMethod("GEARBOX_GEN")]
        public void GearboxGen()
        {
            var dlg = ComponentParamsDialog.Prompt(
                "GEARBOX_GEN",
                "Hộp giảm tốc (GEARBOX_GEN)",
                "Nhập kích thước vỏ và tỷ số truyền",
                ParamFieldSpec.Num("l", "Dài thân hộp", 180.0),
                ParamFieldSpec.Num("w", "Rộng thân hộp", 140.0),
                ParamFieldSpec.Num("h", "Cao thân hộp", 150.0),
                ParamFieldSpec.Num("inShaft", "Trục vào", 24.0),
                ParamFieldSpec.Num("outShaft", "Trục ra", 32.0),
                ParamFieldSpec.Num("ratio", "Tỷ số truyền i", 20.0, ""),
                ParamFieldSpec.Check("is3d", "Tạo khối 3D Solid", true));
            if (dlg == null) return;

            var p = new GearboxParams
            {
                BodyLength = dlg.GetDouble("l", 180.0),
                BodyWidth = dlg.GetDouble("w", 140.0),
                BodyHeight = dlg.GetDouble("h", 150.0),
                InputShaftDia = dlg.GetDouble("inShaft", 24.0),
                OutputShaftDia = dlg.GetDouble("outShaft", 32.0),
                Ratio = dlg.GetDouble("ratio", 20.0),
                Is3D = dlg.GetBool("is3d", true)
            };

            RunAtPoint("\nChọn tâm đáy đặt hộp giảm tốc: ", "GEARBOX_GEN", (db, tr, pt) =>
            {
                TransmissionEngine.GenerateGearbox(db, tr, p, pt);
                return $"Đã tạo hộp giảm tốc i={p.Ratio:F0}.";
            });
        }

        // ============================================================
        // 3. DẪN HƯỚNG & CHUYỂN ĐỘNG (LINEAR MOTION & BEARINGS)
        // ============================================================
        [CommandMethod("RAIL_GEN")]
        public void RailGen()
        {
            var dlg = ComponentParamsDialog.Prompt(
                "RAIL_GEN",
                "Ray trượt & Con trượt (RAIL_GEN)",
                "Chọn dòng ray trượt HIWIN, chiều dài và số con trượt",
                ParamFieldSpec.Combo("series", "Dòng ray trượt", new[] { "HGR15", "HGR20", "HGR25", "HGR30" }, "HGR20"),
                ParamFieldSpec.Num("len", "Chiều dài ray L", 1000.0),
                ParamFieldSpec.Num("blocks", "Số con trượt", 2.0, "cái"),
                ParamFieldSpec.Check("is3d", "Tạo khối 3D Solid", true));
            if (dlg == null) return;

            string series = dlg.GetString("series", "HGR20");
            (double rw, double rh, double bl, double bw) = series switch
            {
                "HGR15" => (15.0, 15.0, 61.4, 34.0),
                "HGR25" => (23.0, 22.0, 84.0, 48.0),
                "HGR30" => (28.0, 26.0, 97.4, 60.0),
                _ => (20.0, 17.5, 77.5, 44.0)
            };

            var p = new LinearGuideParams
            {
                Series = series,
                RailWidth = rw,
                RailHeight = rh,
                RailLength = dlg.GetDouble("len", 1000.0),
                BlockLength = bl,
                BlockWidth = bw,
                BlockCount = Math.Max(1, dlg.GetInt("blocks", 2)),
                Is3D = dlg.GetBool("is3d", true)
            };

            RunAtPoint("\nChọn điểm đầu ray trượt: ", "RAIL_GEN", (db, tr, pt) =>
            {
                var ids = LinearMotionEngine.GenerateLinearGuide(db, tr, p, pt);
                ContextSnapHelper.AttachMetaToList(db, tr, ids, "Rail", p.Series, "Thép hợp kim tôi cứng",
                    pt, Vector3d.XAxis, p.RailLength, p.RailWidth, p.RailWidth);
                return $"Đã tạo ray {p.Series} L={p.RailLength:F0}mm ({p.BlockCount} con trượt).";
            });
        }

        [CommandMethod("BALLSCREW_GEN")]
        public void BallScrewGen()
        {
            var dlg = ComponentParamsDialog.Prompt(
                "BALLSCREW_GEN",
                "Vít me bi & Đai ốc (BALLSCREW_GEN)",
                "Chọn quy cách vít me bi và chiều dài",
                ParamFieldSpec.Combo("spec", "Quy cách SFU", new[] { "SFU1605", "SFU2005", "SFU2505", "SFU3210" }, "SFU2005"),
                ParamFieldSpec.Num("len", "Chiều dài trục L", 800.0),
                ParamFieldSpec.Check("sup", "Kèm gối đỡ BK / BF", true),
                ParamFieldSpec.Check("is3d", "Tạo khối 3D Solid", true));
            if (dlg == null) return;

            string spec = dlg.GetString("spec", "SFU2005");
            (double d, double lead, double nd, double fd) = spec switch
            {
                "SFU1605" => (16.0, 5.0, 28.0, 48.0),
                "SFU2505" => (25.0, 5.0, 40.0, 62.0),
                "SFU3210" => (32.0, 10.0, 50.0, 80.0),
                _ => (20.0, 5.0, 36.0, 58.0)
            };

            var p = new BallScrewParams
            {
                SpecName = spec,
                ScrewDiameter = d,
                Lead = lead,
                Length = dlg.GetDouble("len", 800.0),
                NutDiameter = nd,
                NutFlangeDiameter = fd,
                IncludeEndSupports = dlg.GetBool("sup", true),
                Is3D = dlg.GetBool("is3d", true)
            };

            RunAtPoint("\nChọn điểm đầu vít me bi: ", "BALLSCREW_GEN", (db, tr, pt) =>
            {
                var ids = LinearMotionEngine.GenerateBallScrew(db, tr, p, pt);
                ContextSnapHelper.AttachMetaToList(db, tr, ids, "BallScrew", p.SpecName, "Thép SCM415 / GCr15",
                    pt, Vector3d.XAxis, p.Length, p.ScrewDiameter);
                return $"Đã tạo vít me {p.SpecName} L={p.Length:F0}mm.";
            });
        }

        [CommandMethod("BEARING_GEN")]
        public void BearingGen()
        {
            var parentMeta = TryPickParent("\nChọn trục/vít me cần lắp ổ bi (hoặc Enter để bỏ qua): ");
            string defBearingSize = parentMeta?.DiameterMm switch
            {
                <= 21 and > 0 => "204 (d=20)",
                <= 27 and > 21 => "205 (d=25)",
                <= 32 and > 27 => "206 (d=30)",
                > 32 => "208 (d=40)",
                _ => "205 (d=25)"
            };

            var dlg = ComponentParamsDialog.Prompt(
                "BEARING_GEN",
                "Ổ bi & Gối đỡ (BEARING_GEN)",
                parentMeta != null ? $"Lắp lên {parentMeta.Category} ({parentMeta.Spec})" : "Chọn loại gối đỡ UCP hoặc vòng bi 6200",
                ParamFieldSpec.Combo("placeMode", "Cách đặt vị trí", new[] { "Chọn điểm thủ công (Snap)", "Quét chọn các đầu trục / gối có sẵn" }, "Chọn điểm thủ công (Snap)"),
                ParamFieldSpec.Combo("kind", "Kiểu lắp", new[] { "Gối đỡ UCP", "Vòng bi 6200" }, "Gối đỡ UCP"),
                ParamFieldSpec.Combo("size", "Cỡ trục", new[] { "204 (d=20)", "205 (d=25)", "206 (d=30)", "208 (d=40)" }, defBearingSize),
                ParamFieldSpec.Check("is3d", "Tạo khối 3D Solid", true));
            if (dlg == null) return;

            bool isPillow = dlg.GetString("kind").StartsWith("Gối đỡ");
            string sz = dlg.GetString("size");
            (string code, double d, double od, double w) = sz switch
            {
                string s when s.StartsWith("204") => ("204", 20.0, 47.0, 31.0),
                string s when s.StartsWith("206") => ("206", 30.0, 62.0, 38.0),
                string s when s.StartsWith("208") => ("208", 40.0, 80.0, 49.0),
                _ => ("205", 25.0, 52.0, 34.0)
            };

            var p = new BearingParams
            {
                IsPillowBlock = isPillow,
                Designation = isPillow ? $"UCP{code}" : $"6{code}-2RS",
                BoreDiameter = d,
                OuterDiameter = od,
                Width = isPillow ? w : w * 0.45,
                Is3D = dlg.GetBool("is3d", true)
            };

            bool bySel = dlg.GetString("placeMode").StartsWith("Quét");
            RunBatchOrPoint(bySel, "\nQuét chọn các trục / điểm gối đỡ cần lắp ổ bi: ", "\nChọn tâm đặt ổ bi / gối đỡ: ",
                "BEARING_GEN", true, parentMeta, (db, tr, pt, meta) =>
            {
                var id = LinearMotionEngine.GenerateBearing(db, tr, p, pt);
                ContextSnapHelper.AttachMeta(db, tr, id, "Bearing", p.Designation, "Thép ổ lăn SUJ2 / Gang",
                    pt, Vector3d.YAxis, p.Width, p.BoreDiameter, 0, "", parentMeta: meta);
                return $"Đã tạo {p.Designation} d={p.BoreDiameter:F0}mm.";
            });
        }

        // ============================================================
        // 4. KHÍ NÉN & THỦY LỰC (PNEUMATICS & HYDRAULICS)
        // ============================================================
        [CommandMethod("CYLINDER_GEN")]
        public void CylinderGen()
        {
            var dlg = ComponentParamsDialog.Prompt(
                "CYLINDER_GEN",
                "Xi lanh Khí nén / Thủy lực (CYLINDER_GEN)",
                "Chọn thanh dầm để tự gá ngang đẩy phôi vào băng tải",
                ParamFieldSpec.Combo("placeMode", "Cách đặt vị trí", new[] { "Chọn thanh dầm trên khung (tự gá đẩy vào băng tải)", "Chọn điểm đuôi thủ công" }, "Chọn thanh dầm trên khung (tự gá đẩy vào băng tải)"),
                ParamFieldSpec.Combo("kind", "Loại xi lanh", new[] { "Xi lanh khí nén", "Xi lanh thủy lực" }, "Xi lanh khí nén"),
                ParamFieldSpec.Num("bore", "Đường kính nòng (Bore)", 50.0),
                ParamFieldSpec.Num("stroke", "Hành trình (Stroke)", 150.0),
                ParamFieldSpec.Num("rod", "Đường kính ty piston", 20.0),
                ParamFieldSpec.Num("ext", "Tỷ lệ thò ty (0.1 - 1.0)", 0.5, ""),
                ParamFieldSpec.Check("withBracket", "Tạo kèm khung đỡ xi lanh", true),
                ParamFieldSpec.Check("is3d", "Tạo khối 3D Solid", true));
            if (dlg == null) return;

            bool withBracket = dlg.GetBool("withBracket", true);

            var p = new PneumaticCylinderParams
            {
                IsHydraulic = dlg.GetString("kind").Contains("thủy lực"),
                BoreDiameter = dlg.GetDouble("bore", 50.0),
                Stroke = dlg.GetDouble("stroke", 150.0),
                RodDiameter = dlg.GetDouble("rod", 20.0),
                ExtendedRatio = dlg.GetDouble("ext", 0.5),
                Is3D = dlg.GetBool("is3d", true)
            };

            if (dlg.GetString("placeMode").StartsWith("Chọn thanh"))
            {
                var doc = Application.DocumentManager.MdiActiveDocument;
                if (doc == null) return;
                var ed = doc.Editor;
                if (!DrawingUnitsGuard.Confirm(doc)) return;

                var pick = ed.GetEntity("\nChọn thanh dầm ngang trên khung để gá xi lanh đẩy vào băng tải: ");
                if (pick.Status != PromptStatus.OK) return;

                using (doc.LockDocument())
                using (var tr = doc.Database.TransactionManager.StartTransaction())
                {
                    if (tr.GetObject(pick.ObjectId, OpenMode.ForRead) is not Entity beamEnt) return;
                    MechanicalMetadataService.TryReadPartMeta(tr, pick.ObjectId, out var beamMeta);
                    var beamExt = beamEnt.GeometricExtents;
                    var beamDir = BarDirOf(beamMeta, beamExt);
                    var beamMid = new Point3d((beamExt.MinPoint.X + beamExt.MaxPoint.X) * 0.5, (beamExt.MinPoint.Y + beamExt.MaxPoint.Y) * 0.5, beamExt.MaxPoint.Z);
                    var pickedWcs = pick.PickedPoint.TransformBy(ed.CurrentUserCoordinateSystem);

                    // Tìm tâm khung để xác định hướng đẩy vào trong băng tải
                    var ms = (BlockTableRecord)tr.GetObject(SymbolUtilityServices.GetBlockModelSpaceId(doc.Database), OpenMode.ForRead);
                    double sx = 0, sy = 0; int cnt = 0;
                    foreach (ObjectId oid in ms)
                    {
                        if (oid.IsErased || tr.GetObject(oid, OpenMode.ForRead) is not Entity e) continue;
                        if (e.Layer != "MECH_FRAME" && e.Layer != "STEEL_STRUCTURAL") continue;
                        try { var ex = e.GeometricExtents; sx += (ex.MinPoint.X + ex.MaxPoint.X) * 0.5; sy += (ex.MinPoint.Y + ex.MaxPoint.Y) * 0.5; cnt++; } catch { }
                    }
                    var frameCenterXY = cnt > 0 ? new Point3d(sx / cnt, sy / cnt, beamExt.MaxPoint.Z) : beamMid;

                    var horiz = new Vector3d(beamDir.X, beamDir.Y, 0);
                    if (horiz.Length < 1e-6) horiz = Vector3d.XAxis;
                    horiz = horiz.GetNormal();
                    // Chiếu tia nhìn từ điểm click lên đúng mặt phẳng Z của dầm để không bị lệch khi click ở góc nhìn 3D
                    var hitOnBeam = pickedWcs;
                    using (var view = ed.GetCurrentView())
                    {
                        var viewDir = view.ViewDirection;
                        if (Math.Abs(viewDir.Z) > 1e-6)
                            hitOnBeam = pickedWcs + viewDir * ((beamMid.Z - pickedWcs.Z) / viewDir.Z);
                    }
                    double beamSpan = Math.Max(0, Math.Abs((beamExt.MaxPoint - beamExt.MinPoint).DotProduct(horiz)) - 120.0);
                    double along = Math.Clamp((hitOnBeam - beamMid).DotProduct(horiz), -beamSpan * 0.5, beamSpan * 0.5);
                    var anchorOnBeam = beamMid + horiz * along;
                    var perp = new Vector3d(-horiz.Y, horiz.X, 0);
                    var toCenter = new Vector3d(frameCenterXY.X - anchorOnBeam.X, frameCenterXY.Y - anchorOnBeam.Y, 0);
                    var pushDir = perp.DotProduct(toCenter) >= 0 ? perp : -perp;
                    var yAxis = Vector3d.ZAxis.CrossProduct(pushDir).GetNormal();

                    double bodyDia = p.BoreDiameter * (p.IsHydraulic ? 1.32 : 1.24);
                    double bodyLen = p.Stroke + (p.IsHydraulic ? 90.0 : 68.0);
                    double mountZ = beamExt.MaxPoint.Z + bodyDia * 0.5 + 75.0; // cao hơn mặt băng tải ~30mm
                    var tailPt = new Point3d(anchorOnBeam.X, anchorOnBeam.Y, mountZ) - pushDir * bodyLen;

                    var id = PneumaticEngine.GenerateCylinder(doc.Database, tr, p, Point3d.Origin);
                    var align = Matrix3d.AlignCoordinateSystem(
                        Point3d.Origin, Vector3d.XAxis, Vector3d.YAxis, Vector3d.ZAxis,
                        tailPt, pushDir, yAxis, Vector3d.ZAxis);
                    if (tr.GetObject(id, OpenMode.ForWrite) is Entity cylEnt)
                        cylEnt.TransformBy(align);

                    ContextSnapHelper.AttachMeta(doc.Database, tr, id, "Pneumatic",
                        $"{(p.IsHydraulic ? "Xi lanh thủy lực" : "Xi lanh khí nén")} D{p.BoreDiameter:F0}x{p.Stroke:F0}",
                        "Nhôm / Thép mạ", tailPt, pushDir, bodyDia, p.BoreDiameter, bodyLen, "", parentMeta: beamMeta);

                    if (withBracket && p.Is3D)
                    {
                        double armLen = bodyLen + 40.0;
                        double railZ = beamExt.MaxPoint.Z - 20.0;
                        double railOffsetY = Math.Max(40.0, bodyDia * 0.75);
                        double riserH = (mountZ - bodyDia * 0.5) - beamExt.MaxPoint.Z;

                        // 2 thanh vươn ra ngoài dầm chính + thanh ngang nối đuôi
                        foreach (double syOff in new[] { -railOffsetY, railOffsetY })
                        {
                            var railCenter = new Point3d(anchorOnBeam.X, anchorOnBeam.Y, railZ) + yAxis * syOff - pushDir * (armLen * 0.5);
                            var rail = CadSolidPrimitives.MakeBox(armLen, 40.0, 40.0, Point3d.Origin);
                            rail.TransformBy(Matrix3d.AlignCoordinateSystem(Point3d.Origin, Vector3d.XAxis, Vector3d.YAxis, Vector3d.ZAxis, railCenter, pushDir, yAxis, Vector3d.ZAxis));
                            CadSolidPrimitives.SavePart(doc.Database, tr, rail, "MECH_FRAME", 3, "CylinderSupportRail", "Thanh đỡ xi lanh 40x40", new { armLen }, "CYL_SUPPORT");
                        }
                        var endBarCenter = new Point3d(anchorOnBeam.X, anchorOnBeam.Y, railZ) - pushDir * (armLen - 20.0);
                        var endBar = CadSolidPrimitives.MakeBox(40.0, railOffsetY * 2 + 40.0, 40.0, Point3d.Origin);
                        endBar.TransformBy(Matrix3d.AlignCoordinateSystem(Point3d.Origin, Vector3d.XAxis, Vector3d.YAxis, Vector3d.ZAxis, endBarCenter, pushDir, yAxis, Vector3d.ZAxis));
                        CadSolidPrimitives.SavePart(doc.Database, tr, endBar, "MECH_FRAME", 3, "CylinderSupportCross", "Thanh ngang đỡ xi lanh 40x40", new { width = railOffsetY * 2 + 40.0 }, "CYL_SUPPORT");

                        // 2 gối đỡ đứng từ mặt dầm vươn lên đáy 2 đầu xi lanh
                        if (riserH > 1.0)
                        {
                            double plateW = railOffsetY * 2 + 40.0;
                            var basePlate = CadSolidPrimitives.MakeBox(bodyLen + 20.0, plateW, 8.0, Point3d.Origin);
                            var bpCenter = new Point3d(anchorOnBeam.X, anchorOnBeam.Y, beamExt.MaxPoint.Z + 4.0) - pushDir * (bodyLen * 0.5);
                            basePlate.TransformBy(Matrix3d.AlignCoordinateSystem(Point3d.Origin, Vector3d.XAxis, Vector3d.YAxis, Vector3d.ZAxis, bpCenter, pushDir, yAxis, Vector3d.ZAxis));
                            CadSolidPrimitives.SavePart(doc.Database, tr, basePlate, "STEEL_STRUCTURAL", 252, "CylinderMountPlate", "Tấm đế gá xi lanh", new { bodyLen, plateW }, "CYL_SUPPORT");

                            foreach (double xLocal in new[] { 15.0, bodyLen - 15.0 })
                            {
                                var riser = CadSolidPrimitives.MakeBox(20.0, bodyDia * 1.1, riserH - 8.0, Point3d.Origin);
                                var rCenter = new Point3d(tailPt.X, tailPt.Y, beamExt.MaxPoint.Z + 8.0 + (riserH - 8.0) * 0.5) + pushDir * xLocal;
                                riser.TransformBy(Matrix3d.AlignCoordinateSystem(Point3d.Origin, Vector3d.XAxis, Vector3d.YAxis, Vector3d.ZAxis, rCenter, pushDir, yAxis, Vector3d.ZAxis));
                                CadSolidPrimitives.SavePart(doc.Database, tr, riser, "STEEL_STRUCTURAL", 252, "CylinderRiser", "Gối đỡ xi lanh", new { riserH }, "CYL_SUPPORT");
                            }
                        }
                    }

                    tr.Commit();
                    ed.WriteMessage($"\n[CYLINDER_GEN] Đã gá xi lanh D{p.BoreDiameter:F0}x{p.Stroke:F0} hướng vào băng tải.");
                }
                DrawingEventHub.NotifyManualChange("CYLINDER_GEN");
                return;
            }

            RunAtPoint("\nChọn điểm đuôi đặt xi lanh: ", "CYLINDER_GEN", (db, tr, pt) =>
            {
                PneumaticEngine.GenerateCylinder(db, tr, p, pt);
                return $"Đã tạo xi lanh {(p.IsHydraulic ? "thủy lực" : "khí nén")} D{p.BoreDiameter:F0}x{p.Stroke:F0}.";
            });
        }

        [CommandMethod("VALVE_GEN")]
        public void ValveGen()
        {
            var dlg = ComponentParamsDialog.Prompt(
                "VALVE_GEN",
                "Van điện từ khí nén (VALVE_GEN)",
                "Chọn thanh dầm để tự gá van 5/2 ra mặt ngoài khung",
                ParamFieldSpec.Combo("placeMode", "Cách đặt vị trí", new[] { "Chọn thanh dầm trên khung (tự gá mặt ngoài)", "Chọn 1 điểm thủ công" }, "Chọn thanh dầm trên khung (tự gá mặt ngoài)"),
                ParamFieldSpec.Combo("spec", "Mã van", new[] { "4V210-08 (1 cuộn)", "4V220-08 (2 cuộn)", "4V310-10 (1 cuộn lớn)" }, "4V210-08 (1 cuộn)"),
                ParamFieldSpec.Check("is3d", "Tạo khối 3D Solid", true));
            if (dlg == null) return;

            string spec = dlg.GetString("spec");
            var p = new SolenoidValveParams
            {
                SpecName = spec,
                DualCoil = spec.Contains("2 cuộn"),
                BodyLength = spec.Contains("310") ? 140.0 : 118.0,
                BodyWidth = spec.Contains("310") ? 27.0 : 22.0,
                BodyHeight = spec.Contains("310") ? 42.0 : 35.0,
                Is3D = dlg.GetBool("is3d", true)
            };

            if (dlg.GetString("placeMode").StartsWith("Chọn thanh"))
            {
                var doc = Application.DocumentManager.MdiActiveDocument;
                if (doc == null) return;
                var ed = doc.Editor;
                if (!DrawingUnitsGuard.Confirm(doc)) return;

                var pick = ed.GetEntity("\nChọn thanh dầm ngang trên khung để gá van điện từ: ");
                if (pick.Status != PromptStatus.OK) return;

                using (doc.LockDocument())
                using (var tr = doc.Database.TransactionManager.StartTransaction())
                {
                    if (!TryComputeBeamMount(ed, doc.Database, tr, pick, out var anchorOnBeam, out _, out var outDir, out var beamExt, out var beamMeta))
                        return;

                    double halfProfile = beamMeta != null && beamMeta.SectionSizeMm > 1 ? beamMeta.SectionSizeMm * 0.5 : 20.0;
                    var yAxis = -outDir;
                    var xAxis = yAxis.CrossProduct(Vector3d.ZAxis).GetNormal();
                    var mountPt = new Point3d(anchorOnBeam.X, anchorOnBeam.Y, beamExt.MaxPoint.Z - halfProfile - p.BodyHeight * 0.5)
                                  + outDir * (halfProfile + p.BodyWidth * 0.5 + 4.0);

                    var id = PneumaticEngine.GenerateSolenoidValve(doc.Database, tr, p, Point3d.Origin);
                    var align = Matrix3d.AlignCoordinateSystem(
                        Point3d.Origin, Vector3d.XAxis, Vector3d.YAxis, Vector3d.ZAxis,
                        mountPt, xAxis, yAxis, Vector3d.ZAxis);
                    if (tr.GetObject(id, OpenMode.ForWrite) is Entity valveEnt)
                        valveEnt.TransformBy(align);

                    ContextSnapHelper.AttachMeta(doc.Database, tr, id, "Pneumatic", $"Van điện từ {p.SpecName}", "Nhôm / Cuộn đồng",
                        mountPt, Vector3d.ZAxis, p.BodyWidth, 0, p.BodyLength, "", parentMeta: beamMeta);
                    tr.Commit();
                    ed.WriteMessage($"\n[VALVE_GEN] Đã gá van điện từ {p.SpecName} lên mặt ngoài dầm.");
                }
                DrawingEventHub.NotifyManualChange("VALVE_GEN");
                return;
            }

            RunAtPoint("\nChọn điểm đặt van điện từ: ", "VALVE_GEN", (db, tr, pt) =>
            {
                PneumaticEngine.GenerateSolenoidValve(db, tr, p, pt);
                return $"Đã tạo van điện từ {p.SpecName}.";
            });
        }

        [CommandMethod("FRL_GEN")]
        public void FrlGen()
        {
            var dlg = ComponentParamsDialog.Prompt(
                "FRL_GEN",
                "Bộ lọc điều áp FRL (FRL_GEN)",
                "Chọn thanh dầm để tự gá bộ FRL ra mặt ngoài khung",
                ParamFieldSpec.Combo("placeMode", "Cách đặt vị trí", new[] { "Chọn thanh dầm trên khung (tự gá mặt ngoài)", "Chọn 1 điểm thủ công" }, "Chọn thanh dầm trên khung (tự gá mặt ngoài)"),
                ParamFieldSpec.Combo("spec", "Mã bộ FRL", new[] { "AC2010-02", "AC3010-03", "AC4010-04" }, "AC3010-03"),
                ParamFieldSpec.Check("gauge", "Kèm đồng hồ áp suất", true),
                ParamFieldSpec.Check("is3d", "Tạo khối 3D Solid", true));
            if (dlg == null) return;

            string spec = dlg.GetString("spec", "AC3010-03");
            var p = new FrlUnitParams
            {
                SpecName = spec,
                Width = spec.StartsWith("AC20") ? 95.0 : spec.StartsWith("AC40") ? 150.0 : 120.0,
                Height = spec.StartsWith("AC20") ? 160.0 : spec.StartsWith("AC40") ? 230.0 : 190.0,
                IncludeGauge = dlg.GetBool("gauge", true),
                Is3D = dlg.GetBool("is3d", true)
            };

            if (dlg.GetString("placeMode").StartsWith("Chọn thanh"))
            {
                var doc = Application.DocumentManager.MdiActiveDocument;
                if (doc == null) return;
                var ed = doc.Editor;
                if (!DrawingUnitsGuard.Confirm(doc)) return;

                var pick = ed.GetEntity("\nChọn thanh dầm ngang trên khung để gá bộ FRL: ");
                if (pick.Status != PromptStatus.OK) return;

                using (doc.LockDocument())
                using (var tr = doc.Database.TransactionManager.StartTransaction())
                {
                    if (!TryComputeBeamMount(ed, doc.Database, tr, pick, out var anchorOnBeam, out _, out var outDir, out var beamExt, out var beamMeta))
                        return;

                    double halfProfile = beamMeta != null && beamMeta.SectionSizeMm > 1 ? beamMeta.SectionSizeMm * 0.5 : 20.0;
                    var yAxis = -outDir; // mặt đồng hồ (-Y) hướng ra ngoài khung
                    var xAxis = yAxis.CrossProduct(Vector3d.ZAxis).GetNormal();
                    var mountPt = new Point3d(anchorOnBeam.X, anchorOnBeam.Y, beamExt.MaxPoint.Z - halfProfile - p.Height * 0.78) + outDir * (halfProfile + 28.0);

                    var id = PneumaticEngine.GenerateFrlUnit(doc.Database, tr, p, Point3d.Origin);
                    var align = Matrix3d.AlignCoordinateSystem(
                        Point3d.Origin, Vector3d.XAxis, Vector3d.YAxis, Vector3d.ZAxis,
                        mountPt, xAxis, yAxis, Vector3d.ZAxis);
                    if (tr.GetObject(id, OpenMode.ForWrite) is Entity frlEnt)
                        frlEnt.TransformBy(align);

                    ContextSnapHelper.AttachMeta(doc.Database, tr, id, "Pneumatic", $"Bộ lọc điều áp {p.SpecName}", "Nhôm / Polycarbonate",
                        mountPt, Vector3d.ZAxis, p.Width, 0, p.Height, "", parentMeta: beamMeta);
                    tr.Commit();
                    ed.WriteMessage($"\n[FRL_GEN] Đã gá bộ lọc điều áp {p.SpecName} lên mặt ngoài dầm.");
                }
                DrawingEventHub.NotifyManualChange("FRL_GEN");
                return;
            }

            RunAtPoint("\nChọn điểm đặt bộ lọc FRL: ", "FRL_GEN", (db, tr, pt) =>
            {
                PneumaticEngine.GenerateFrlUnit(db, tr, p, pt);
                return $"Đã tạo bộ lọc điều áp {p.SpecName}.";
            });
        }

        private static bool TryComputeBeamMount(
            Editor ed, Database db, Transaction tr, PromptEntityResult pick,
            out Point3d anchorOnBeam, out Vector3d horiz, out Vector3d outDir,
            out Extents3d beamExt, out MechanicalPartMeta? beamMeta)
        {
            anchorOnBeam = Point3d.Origin;
            horiz = Vector3d.XAxis;
            outDir = Vector3d.YAxis;
            beamExt = default;
            beamMeta = null;

            if (tr.GetObject(pick.ObjectId, OpenMode.ForRead) is not Entity beamEnt) return false;
            MechanicalMetadataService.TryReadPartMeta(tr, pick.ObjectId, out beamMeta);
            beamExt = beamEnt.GeometricExtents;
            var beamDir = BarDirOf(beamMeta, beamExt);
            var beamMid = new Point3d((beamExt.MinPoint.X + beamExt.MaxPoint.X) * 0.5, (beamExt.MinPoint.Y + beamExt.MaxPoint.Y) * 0.5, beamExt.MaxPoint.Z);
            var pickedWcs = pick.PickedPoint.TransformBy(ed.CurrentUserCoordinateSystem);

            var ms = (BlockTableRecord)tr.GetObject(SymbolUtilityServices.GetBlockModelSpaceId(db), OpenMode.ForRead);
            double sx = 0, sy = 0; int cnt = 0;
            foreach (ObjectId oid in ms)
            {
                if (oid.IsErased || tr.GetObject(oid, OpenMode.ForRead) is not Entity e) continue;
                if (e.Layer != "MECH_FRAME" && e.Layer != "STEEL_STRUCTURAL") continue;
                try { var ex = e.GeometricExtents; sx += (ex.MinPoint.X + ex.MaxPoint.X) * 0.5; sy += (ex.MinPoint.Y + ex.MaxPoint.Y) * 0.5; cnt++; } catch { }
            }
            var frameCenterXY = cnt > 0 ? new Point3d(sx / cnt, sy / cnt, beamExt.MaxPoint.Z) : beamMid;

            horiz = new Vector3d(beamDir.X, beamDir.Y, 0);
            if (horiz.Length < 1e-6) horiz = Vector3d.XAxis;
            horiz = horiz.GetNormal();

            var hitOnBeam = pickedWcs;
            using (var view = ed.GetCurrentView())
            {
                var viewDir = view.ViewDirection;
                if (Math.Abs(viewDir.Z) > 1e-6)
                    hitOnBeam = pickedWcs + viewDir * ((beamMid.Z - pickedWcs.Z) / viewDir.Z);
            }
            double beamSpan = Math.Max(0, Math.Abs((beamExt.MaxPoint - beamExt.MinPoint).DotProduct(horiz)) - 120.0);
            double along = Math.Clamp((hitOnBeam - beamMid).DotProduct(horiz), -beamSpan * 0.5, beamSpan * 0.5);
            anchorOnBeam = beamMid + horiz * along;

            var perp = new Vector3d(-horiz.Y, horiz.X, 0);
            var toCenter = new Vector3d(frameCenterXY.X - anchorOnBeam.X, frameCenterXY.Y - anchorOnBeam.Y, 0);
            outDir = perp.DotProduct(toCenter) <= 0 ? perp : -perp;
            return true;
        }

        // ============================================================
        // 5. ĐỘNG CƠ & ĐIỀU KHIỂN (MOTORS & CONTROL)
        // ============================================================
        [CommandMethod("MOTOR_GEN")]
        public void MotorGen()
        {
            var dlg = ComponentParamsDialog.Prompt(
                "MOTOR_GEN",
                "Động cơ điện / Stepper / Servo (MOTOR_GEN)",
                "Chọn dòng động cơ và thanh dầm muốn gá lên",
                ParamFieldSpec.Combo("placeMode", "Cách đặt vị trí", new[] { "Chọn entity rồi đặt có xem trước + xoay", "Chọn 1 điểm thủ công" }, "Chọn entity rồi đặt có xem trước + xoay"),
                ParamFieldSpec.Combo("kind", "Loại động cơ", new[] { "Motor AC 3 Pha (0.75kW)", "Stepper NEMA 17", "Stepper NEMA 23", "Stepper NEMA 34", "AC Servo 400W", "AC Servo 750W" }, "Motor AC 3 Pha (0.75kW)"),
                ParamFieldSpec.Num("bodyLen", "Chiều dài thân", 210.0),
                ParamFieldSpec.Num("shaftDia", "ĐK trục ra", 24.0),
                ParamFieldSpec.Check("is3d", "Tạo khối 3D Solid", true));
            if (dlg == null) return;

            string kind = dlg.GetString("kind");
            var p = kind switch
            {
                "Stepper NEMA 17" => new MotorParams { Type = MotorType.StepperNema, SpecName = kind, FrameSize = 42.0, BodyLength = 48.0, ShaftDiameter = 5.0, ShaftLength = 20.0 },
                "Stepper NEMA 23" => new MotorParams { Type = MotorType.StepperNema, SpecName = kind, FrameSize = 57.0, BodyLength = 76.0, ShaftDiameter = 8.0, ShaftLength = 22.0 },
                "Stepper NEMA 34" => new MotorParams { Type = MotorType.StepperNema, SpecName = kind, FrameSize = 86.0, BodyLength = 115.0, ShaftDiameter = 14.0, ShaftLength = 32.0 },
                "AC Servo 400W" => new MotorParams { Type = MotorType.ServoMotor, SpecName = kind, FrameSize = 60.0, BodyLength = 115.0, ShaftDiameter = 14.0, ShaftLength = 30.0 },
                "AC Servo 750W" => new MotorParams { Type = MotorType.ServoMotor, SpecName = kind, FrameSize = 80.0, BodyLength = 145.0, ShaftDiameter = 19.0, ShaftLength = 35.0 },
                _ => new MotorParams { Type = MotorType.AcInduction, SpecName = kind, FrameSize = 130.0, BodyLength = dlg.GetDouble("bodyLen", 210.0), ShaftDiameter = dlg.GetDouble("shaftDia", 24.0), ShaftLength = 50.0 }
            };
            p.Is3D = dlg.GetBool("is3d", true);

            if (dlg.GetString("placeMode").StartsWith("Chọn entity"))
            {
                var doc = Application.DocumentManager.MdiActiveDocument;
                if (doc == null) return;
                var ed = doc.Editor;
                if (!DrawingUnitsGuard.Confirm(doc)) return;

                var pick = ed.GetEntity("\nChọn thanh dầm / tấm đỡ muốn đặt động cơ lên: ");
                if (pick.Status != PromptStatus.OK) return;

                using (doc.LockDocument())
                using (var tr = doc.Database.TransactionManager.StartTransaction())
                {
                    if (tr.GetObject(pick.ObjectId, OpenMode.ForRead) is not Entity targetEnt) return;
                    MechanicalMetadataService.TryReadPartMeta(tr, pick.ObjectId, out var targetMeta);
                    var targetExt = targetEnt.GeometricExtents;
                    var targetDir = BarDirOf(targetMeta, targetExt);
                    var horiz = new Vector3d(targetDir.X, targetDir.Y, 0);
                    if (horiz.Length < 1e-6) horiz = Vector3d.XAxis;
                    horiz = horiz.GetNormal();
                    var yAxis = Vector3d.ZAxis.CrossProduct(horiz).GetNormal();
                    var planeOrigin = new Point3d(
                        (targetExt.MinPoint.X + targetExt.MaxPoint.X) * 0.5,
                        (targetExt.MinPoint.Y + targetExt.MaxPoint.Y) * 0.5,
                        targetExt.MaxPoint.Z);
                    var planeUcs = Matrix3d.AlignCoordinateSystem(
                        Point3d.Origin, Vector3d.XAxis, Vector3d.YAxis, Vector3d.ZAxis,
                        planeOrigin, horiz, yAxis, Vector3d.ZAxis);

                    using var tracker = new AppendTracker(doc.Database);
                    var id = MotorControlEngine.GenerateMotor(doc.Database, tr, p, Point3d.Origin);
                    ContextSnapHelper.AttachMeta(doc.Database, tr, id, "Electrical", p.SpecName, "Gang / Nhôm đúc",
                        Point3d.Origin, Vector3d.XAxis, p.FrameSize, p.ShaftDiameter, p.BodyLength, "", parentMeta: targetMeta);

                    if (!PreviewPlacement.PlaceOnPlane(doc, tr, tracker, planeUcs, "Chọn vị trí đặt động cơ (gõ X để xoay 90°)", out _))
                    {
                        ed.WriteMessage("\n[MOTOR_GEN] Đã hủy.");
                        return;
                    }
                    tr.Commit();
                    ed.WriteMessage($"\n[MOTOR_GEN] Đã đặt {p.SpecName} lên mặt entity đã chọn.");
                }
                DrawingEventHub.NotifyManualChange("MOTOR_GEN");
                return;
            }

            RunAtPoint("\nChọn điểm đặt động cơ: ", "MOTOR_GEN", (db, tr, pt) =>
            {
                MotorControlEngine.GenerateMotor(db, tr, p, pt);
                return $"Đã tạo động cơ {p.SpecName}.";
            });
        }

        [CommandMethod("SENSOR_GEN")]
        public void SensorGen()
        {
            var dlg = ComponentParamsDialog.Prompt(
                "SENSOR_GEN",
                "Cảm biến công nghiệp (SENSOR_GEN)",
                "Chọn thanh dầm để tự gá cảm biến tại vị trí click",
                ParamFieldSpec.Combo("placeMode", "Cách đặt vị trí", new[] { "Chọn thanh dầm trên khung (tự gá)", "Chọn 1 điểm thủ công" }, "Chọn thanh dầm trên khung (tự gá)"),
                ParamFieldSpec.Combo("kind", "Loại cảm biến", new[] { "Tiệm cận M12", "Tiệm cận M18", "Công tắc hành trình" }, "Tiệm cận M18"),
                ParamFieldSpec.Check("bracket", "Kèm gá kẹp cảm biến", true),
                ParamFieldSpec.Check("is3d", "Tạo khối 3D Solid", true));
            if (dlg == null) return;

            string kind = dlg.GetString("kind");
            var p = new SensorParams
            {
                IsLimitSwitch = kind.Contains("hành trình"),
                SpecName = kind,
                Diameter = kind.Contains("M12") ? 12.0 : 18.0,
                Length = kind.Contains("M12") ? 50.0 : 60.0,
                IncludeBracket = dlg.GetBool("bracket", true),
                Is3D = dlg.GetBool("is3d", true)
            };

            if (dlg.GetString("placeMode").StartsWith("Chọn thanh"))
            {
                var doc = Application.DocumentManager.MdiActiveDocument;
                if (doc == null) return;
                var ed = doc.Editor;
                if (!DrawingUnitsGuard.Confirm(doc)) return;

                var pick = ed.GetEntity("\nChọn thanh dầm ngang trên khung để gá cảm biến: ");
                if (pick.Status != PromptStatus.OK) return;

                using (doc.LockDocument())
                using (var tr = doc.Database.TransactionManager.StartTransaction())
                {
                    if (!TryComputeBeamMount(ed, doc.Database, tr, pick, out var anchorOnBeam, out _, out var outDir, out var beamExt, out var beamMeta))
                        return;

                    double halfProfile = beamMeta != null && beamMeta.SectionSizeMm > 1 ? beamMeta.SectionSizeMm * 0.5 : 20.0;
                    var yAxis = -outDir;
                    var xAxis = yAxis.CrossProduct(Vector3d.ZAxis).GetNormal();
                    var planeOrigin = new Point3d(anchorOnBeam.X, anchorOnBeam.Y, beamExt.MaxPoint.Z + 12.0) + outDir * (halfProfile + 10.0);
                    var planeUcs = Matrix3d.AlignCoordinateSystem(
                        Point3d.Origin, Vector3d.XAxis, Vector3d.YAxis, Vector3d.ZAxis,
                        planeOrigin, xAxis, yAxis, Vector3d.ZAxis);

                    using var tracker = new AppendTracker(doc.Database);
                    var id = MotorControlEngine.GenerateSensor(doc.Database, tr, p, Point3d.Origin);
                    ContextSnapHelper.AttachMeta(doc.Database, tr, id, "Electrical", p.SpecName, "Đồng mạ / Nhựa",
                        Point3d.Origin, Vector3d.ZAxis, p.Diameter, p.Diameter, p.Length, "", parentMeta: beamMeta);

                    if (!PreviewPlacement.PlaceOnPlane(doc, tr, tracker, planeUcs, "Chọn vị trí đặt cảm biến trên dầm", out _))
                    {
                        ed.WriteMessage("\n[SENSOR_GEN] Đã hủy.");
                        return;
                    }
                    tr.Commit();
                    ed.WriteMessage($"\n[SENSOR_GEN] Đã gá {p.SpecName} lên thanh dầm.");
                }
                DrawingEventHub.NotifyManualChange("SENSOR_GEN");
                return;
            }

            RunAtPoint("\nChọn điểm đặt cảm biến: ", "SENSOR_GEN", (db, tr, pt) =>
            {
                MotorControlEngine.GenerateSensor(db, tr, p, pt);
                return $"Đã tạo {p.SpecName}.";
            });
        }

        [CommandMethod("CONTROLBOX_GEN")]
        public void ControlBoxGen()
        {
            var dlg = ComponentParamsDialog.Prompt(
                "CONTROLBOX_GEN",
                "Module PLC & Hộp nút nhấn (CONTROLBOX_GEN)",
                "Chọn thanh dầm để tự gá tủ/hộp điều khiển ra mặt ngoài khung",
                ParamFieldSpec.Combo("placeMode", "Cách đặt vị trí", new[] { "Chọn thanh dầm trên khung (tự gá mặt ngoài)", "Chọn 1 điểm thủ công" }, "Chọn thanh dầm trên khung (tự gá mặt ngoài)"),
                ParamFieldSpec.Combo("kind", "Loại thiết bị", new[] { "PLC Module", "Hộp nút nhấn Start/Stop/E-Stop" }, "Hộp nút nhấn Start/Stop/E-Stop"),
                ParamFieldSpec.Str("name", "Tên / Mã thiết bị", "Hộp nút nhấn Start/Stop/E-Stop"),
                ParamFieldSpec.Num("w", "Chiều rộng W", 160.0),
                ParamFieldSpec.Num("h", "Chiều cao H", 90.0),
                ParamFieldSpec.Num("d", "Độ sâu D", 86.0),
                ParamFieldSpec.Num("btns", "Số nút nhấn (nếu là hộp nút)", 3.0, "nút"),
                ParamFieldSpec.Check("is3d", "Tạo khối 3D Solid", true));
            if (dlg == null) return;

            bool isBox = dlg.GetString("kind").Contains("nút nhấn");
            var p = new ControlModuleParams
            {
                IsPushButtonBox = isBox,
                SpecName = dlg.GetString("name", isBox ? "Hộp nút nhấn" : "PLC FX3U-32M"),
                Width = dlg.GetDouble("w", 160.0),
                Height = dlg.GetDouble("h", 90.0),
                Depth = dlg.GetDouble("d", 86.0),
                ButtonCount = Math.Max(1, dlg.GetInt("btns", 3)),
                Is3D = dlg.GetBool("is3d", true)
            };

            if (dlg.GetString("placeMode").StartsWith("Chọn thanh"))
            {
                var doc = Application.DocumentManager.MdiActiveDocument;
                if (doc == null) return;
                var ed = doc.Editor;
                if (!DrawingUnitsGuard.Confirm(doc)) return;

                var pick = ed.GetEntity("\nChọn thanh dầm ngang trên khung để gá tủ/hộp điều khiển: ");
                if (pick.Status != PromptStatus.OK) return;

                using (doc.LockDocument())
                using (var tr = doc.Database.TransactionManager.StartTransaction())
                {
                    if (!TryComputeBeamMount(ed, doc.Database, tr, pick, out var anchorOnBeam, out _, out var outDir, out var beamExt, out var beamMeta))
                        return;

                    double halfProfile = beamMeta != null && beamMeta.SectionSizeMm > 1 ? beamMeta.SectionSizeMm * 0.5 : 20.0;
                    var yAxis = -outDir;
                    var xAxis = yAxis.CrossProduct(Vector3d.ZAxis).GetNormal();
                    var mountPt = new Point3d(anchorOnBeam.X, anchorOnBeam.Y, beamExt.MaxPoint.Z - halfProfile - p.Height * 0.5)
                                  + outDir * (halfProfile + p.Depth * 0.5 + 4.0);

                    var id = MotorControlEngine.GenerateControlModule(doc.Database, tr, p, Point3d.Origin);
                    var align = Matrix3d.AlignCoordinateSystem(
                        Point3d.Origin, Vector3d.XAxis, Vector3d.YAxis, Vector3d.ZAxis,
                        mountPt, xAxis, yAxis, Vector3d.ZAxis);
                    if (tr.GetObject(id, OpenMode.ForWrite) is Entity boxEnt)
                        boxEnt.TransformBy(align);

                    ContextSnapHelper.AttachMeta(doc.Database, tr, id, "Electrical", p.SpecName, "Thép sơn tĩnh điện / Nhựa",
                        mountPt, Vector3d.ZAxis, p.Depth, 0, p.Width, "", parentMeta: beamMeta);
                    tr.Commit();
                    ed.WriteMessage($"\n[CONTROLBOX_GEN] Đã gá {p.SpecName} lên mặt ngoài dầm.");
                }
                DrawingEventHub.NotifyManualChange("CONTROLBOX_GEN");
                return;
            }

            RunAtPoint("\nChọn điểm đặt module điều khiển: ", "CONTROLBOX_GEN", (db, tr, pt) =>
            {
                MotorControlEngine.GenerateControlModule(db, tr, p, pt);
                return $"Đã tạo {p.SpecName}.";
            });
        }

        // ============================================================
        // 6. CHI TIẾT LẮP GHÉP BỔ SUNG (CIRCLIP & KEY/PIN)
        // ============================================================
        [CommandMethod("CIRCLIP_GEN")]
        public void CirclipGen()
        {
            var parentMeta = TryPickParent("\nChọn trục cần lắp vòng phe (hoặc Enter để bỏ qua): ");
            double defDia = parentMeta?.DiameterMm > 0 ? parentMeta.DiameterMm : 25.0;

            var dlg = ComponentParamsDialog.Prompt(
                "CIRCLIP_GEN",
                "Vòng phe chặn (CIRCLIP_GEN)",
                parentMeta != null ? $"Lắp lên {parentMeta.Category} ({parentMeta.Spec})" : "Chọn vòng phe trục (DIN 471) hoặc lỗ (DIN 472)",
                ParamFieldSpec.Combo("placeMode", "Cách đặt vị trí", new[] { "Chọn điểm thủ công (Snap)", "Quét chọn các đầu trục / lỗ có sẵn" }, "Chọn điểm thủ công (Snap)"),
                ParamFieldSpec.Combo("kind", "Kiểu vòng phe", new[] { "Vòng phe trục (DIN 471)", "Vòng phe lỗ (DIN 472)" }, "Vòng phe trục (DIN 471)"),
                ParamFieldSpec.Num("dia", "Đường kính danh nghĩa D", defDia),
                ParamFieldSpec.Num("t", "Độ dày", 1.5),
                ParamFieldSpec.Check("is3d", "Tạo khối 3D Solid", true));
            if (dlg == null) return;

            var p = new CirclipParams
            {
                IsInternal = dlg.GetString("kind").Contains("lỗ"),
                NominalDiameter = dlg.GetDouble("dia", defDia),
                Thickness = dlg.GetDouble("t", 1.5),
                Is3D = dlg.GetBool("is3d", true)
            };

            bool bySel = dlg.GetString("placeMode").StartsWith("Quét");
            RunBatchOrPoint(bySel, "\nQuét chọn các trục / lỗ cần gắn vòng phe: ", "\nChọn tâm đặt vòng phe: ",
                "CIRCLIP_GEN", true, parentMeta, (db, tr, pt, meta) =>
            {
                var id = FastenerExtraEngine.GenerateCirclip(db, tr, p, pt);
                ContextSnapHelper.AttachMeta(db, tr, id, "Fastener", $"Phe {(p.IsInternal ? "DIN472" : "DIN471")} D{p.NominalDiameter:F0}", "Thép đàn hồi 65Mn",
                    pt, Vector3d.XAxis, p.Thickness, p.NominalDiameter, 0, "", parentMeta: meta);
                return $"Đã tạo vòng phe D{p.NominalDiameter:F0}.";
            });
        }

        [CommandMethod("KEY_GEN")]
        public void KeyGen()
        {
            var parentMeta = TryPickParent("\nChọn trục cần lắp then bằng (hoặc Enter để bỏ qua): ");
            // Suggest key width b based on shaft diameter per DIN 6885
            double defW = parentMeta?.DiameterMm switch
            {
                <= 22 and > 0 => 6.0,
                <= 30 and > 22 => 8.0,
                <= 38 and > 30 => 10.0,
                <= 44 and > 38 => 12.0,
                > 44 => 14.0,
                _ => 8.0
            };

            var dlg = ComponentParamsDialog.Prompt(
                "KEY_GEN",
                "Then bằng & Chốt định vị (KEY_GEN)",
                parentMeta != null ? $"Lắp lên {parentMeta.Category} ({parentMeta.Spec})" : "Chọn then bằng DIN 6885 hoặc chốt định vị trụ",
                ParamFieldSpec.Combo("placeMode", "Cách đặt vị trí", new[] { "Chọn điểm thủ công (Snap)", "Quét chọn các trục / lỗ có sẵn" }, "Chọn điểm thủ công (Snap)"),
                ParamFieldSpec.Combo("kind", "Loại chi tiết", new[] { "Then bằng (DIN 6885)", "Chốt định vị (Dowel Pin)" }, "Then bằng (DIN 6885)"),
                ParamFieldSpec.Num("w", "Bề rộng b / Đường kính D", defW),
                ParamFieldSpec.Num("h", "Chiều cao h (cho Then)", Math.Max(6.0, defW - 1.0)),
                ParamFieldSpec.Num("len", "Chiều dài L", 40.0),
                ParamFieldSpec.Check("is3d", "Tạo khối 3D Solid", true));
            if (dlg == null) return;

            var p = new KeyPinParams
            {
                IsDowelPin = dlg.GetString("kind").Contains("Chốt"),
                WidthOrDiameter = dlg.GetDouble("w", defW),
                Height = dlg.GetDouble("h", 7.0),
                Length = dlg.GetDouble("len", 40.0),
                Is3D = dlg.GetBool("is3d", true)
            };

            bool bySel = dlg.GetString("placeMode").StartsWith("Quét");
            RunBatchOrPoint(bySel, "\nQuét chọn các trục / lỗ cần gắn then hoặc chốt: ", "\nChọn điểm đặt then / chốt định vị: ",
                "KEY_GEN", true, parentMeta, (db, tr, pt, meta) =>
            {
                var id = FastenerExtraEngine.GenerateKeyOrPin(db, tr, p, pt);
                string specStr = p.IsDowelPin
                    ? $"Chốt D{p.WidthOrDiameter:F0}x{p.Length:F0}"
                    : $"Then {p.WidthOrDiameter:F0}x{p.Height:F0}x{p.Length:F0}";
                ContextSnapHelper.AttachMeta(db, tr, id, "Fastener", specStr, "Thép C45",
                    pt, Vector3d.XAxis, p.Length, p.WidthOrDiameter, 0, "", parentMeta: meta);
                return $"Đã tạo {specStr}.";
            });
        }

        // ============================================================
        // 7. LẮP GHÉP CỤM MÁY BĂNG TẢI & XUẤT BOM
        // ============================================================
        [CommandMethod("CONVEYOR_ASSY")]
        public void ConveyorAssy()
        {
            var presets = new[]
            {
                ParamPreset.Create("Băng tải nhẹ 2m", ("l", "2000"), ("w", "500"), ("h", "800"), ("rollers", "8"), ("rDia", "60"), ("beltT", "6"), ("includeFrame", "True")),
                ParamPreset.Create("Băng tải tải vừa 4m", ("l", "4000"), ("w", "600"), ("h", "850"), ("rollers", "14"), ("rDia", "60"), ("beltT", "8"), ("includeFrame", "True")),
                ParamPreset.Create("Cụm cấp phôi 1m", ("l", "1000"), ("w", "350"), ("h", "750"), ("rollers", "5"), ("rDia", "50"), ("beltT", "4"), ("includeFrame", "False"))
            };
            var dlg = ComponentParamsDialog.PromptWithPresets(
                "CONVEYOR_ASSY",
                "Lắp ghép Cụm Băng Tải (CONVEYOR_ASSY)",
                "Chọn 4 thanh khung trên để tự khớp kích thước & đặt băng tải lên mặt khung",
                presets,
                ParamFieldSpec.Combo("placeMode", "Cách đặt vị trí", new[] { "Chọn 4 thanh khung (tự khớp kích thước)", "Chọn 1 điểm gốc thủ công" }, "Chọn 4 thanh khung (tự khớp kích thước)"),
                ParamFieldSpec.Num("l", "Chiều dài băng tải L (0 = theo khung)", 2000.0),
                ParamFieldSpec.Num("w", "Chiều rộng băng tải W (0 = theo khung)", 500.0),
                ParamFieldSpec.Num("h", "Chiều cao mặt băng H (nếu có khung)", 800.0),
                ParamFieldSpec.Num("rollers", "Số lượng con lăn", 8.0, "cái"),
                ParamFieldSpec.Num("rDia", "Đường kính con lăn", 60.0),
                ParamFieldSpec.Num("beltT", "Độ dày dây băng", 6.0),
                ParamFieldSpec.Check("includeFrame", "Tạo kèm khung chân đế", false));
            if (dlg == null) return;

            bool includeFrame = dlg.GetBool("includeFrame", false);
            var p = new ConveyorAssemblyParams
            {
                Length = dlg.GetDouble("l", 2000.0),
                Width = dlg.GetDouble("w", 500.0),
                Height = dlg.GetDouble("h", 800.0),
                RollerCount = Math.Max(3, dlg.GetInt("rollers", 8)),
                RollerDiameter = dlg.GetDouble("rDia", 60.0),
                BeltThickness = dlg.GetDouble("beltT", 6.0)
            };

            if (dlg.GetString("placeMode").StartsWith("Chọn 4"))
            {
                var doc = Application.DocumentManager.MdiActiveDocument;
                if (doc == null) return;
                var ed = doc.Editor;
                if (!DrawingUnitsGuard.Confirm(doc)) return;

                var selRes = ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\nChọn 4 thanh khung mặt trên để đặt băng tải lên: " });
                if (selRes.Status != PromptStatus.OK || selRes.Value == null) return;

                using (doc.LockDocument())
                using (var tr = doc.Database.TransactionManager.StartTransaction())
                {
                    double minX = double.MaxValue, minY = double.MaxValue;
                    double maxX = double.MinValue, maxY = double.MinValue, maxZ = double.MinValue;
                    int barCount = 0;
                    foreach (ObjectId id in selRes.Value.GetObjectIds())
                    {
                        if (tr.GetObject(id, OpenMode.ForRead) is not Entity ent) continue;
                        var ext = ent.GeometricExtents;
                        minX = Math.Min(minX, ext.MinPoint.X);
                        minY = Math.Min(minY, ext.MinPoint.Y);
                        maxX = Math.Max(maxX, ext.MaxPoint.X);
                        maxY = Math.Max(maxY, ext.MaxPoint.Y);
                        maxZ = Math.Max(maxZ, ext.MaxPoint.Z);
                        barCount++;
                    }
                    if (barCount == 0) return;

                    double xSpan = Math.Max(200.0, maxX - minX);
                    double ySpan = Math.Max(200.0, maxY - minY);
                    bool alongX = xSpan >= ySpan;
                    double longSpan = alongX ? xSpan : ySpan;
                    double shortSpan = alongX ? ySpan : xSpan;

                    p.Length = longSpan;
                    p.Width = shortSpan;

                    if (alongX)
                    {
                        var origin = new Point3d(minX, (minY + maxY - p.Width) * 0.5, maxZ);
                        var ids = MachineAssemblyEngine.GenerateConveyorAssembly(doc.Database, tr, p, origin, includeFrame);
                        ed.WriteMessage($"\n[CONVEYOR_ASSY] Đã đặt băng tải {p.Length:F0}x{p.Width:F0}mm lên {barCount} thanh khung ({ids.Count} linh kiện).");
                    }
                    else
                    {
                        var ids = MachineAssemblyEngine.GenerateConveyorAssembly(doc.Database, tr, p, Point3d.Origin, includeFrame);
                        var rot = Matrix3d.Rotation(Math.PI * 0.5, Vector3d.ZAxis, Point3d.Origin);
                        var shift = Matrix3d.Displacement(new Vector3d((minX + maxX + p.Width) * 0.5, minY, maxZ));
                        var xform = shift * rot;
                        foreach (var id in ids)
                        {
                            if (tr.GetObject(id, OpenMode.ForWrite) is Entity ent)
                                ent.TransformBy(xform);
                        }
                        ed.WriteMessage($"\n[CONVEYOR_ASSY] Đã đặt băng tải (xoay theo trục Y) {p.Length:F0}x{p.Width:F0}mm lên {barCount} thanh khung ({ids.Count} linh kiện).");
                    }
                    tr.Commit();
                }
                DrawingEventHub.NotifyManualChange("CONVEYOR_ASSY");
                return;
            }

            RunAtPoint("\nChọn điểm gốc đặt cụm Băng Tải: ", "CONVEYOR_ASSY", (db, tr, pt) =>
            {
                var ids = MachineAssemblyEngine.GenerateConveyorAssembly(db, tr, p, pt, includeFrame);
                return $"Đã lắp ghép Cụm Băng Tải ({ids.Count} linh kiện). Chạy MACHINE_BOM để xuất bảng vật tư!";
            });
        }

        // MACHINE_BOM đã chuyển sang ProductionCommands (BOM chuẩn xưởng + tối ưu cắt + Excel).

        // ============================================================
        // 8. GRID CHÂN ĐẾ + BOLT & NỐI THANH KHUNG TỰ ĐỘNG
        // ============================================================
        [CommandMethod("GRID_FOOT_BOLT")]
        public void GridFootBolt()
        {
            var dlg = ComponentParamsDialog.Prompt(
                "GRID_FOOT_BOLT",
                "Tạo Grid Chân Đế & Bu Lông (GRID_FOOT_BOLT)",
                "Tạo lưới chân máy kèm bu lông & điểm nút để nối thanh khung",
                ParamFieldSpec.Num("rows", "Số hàng (theo Y)", 2.0, "hàng"),
                ParamFieldSpec.Num("cols", "Số cột (theo X)", 3.0, "cột"),
                ParamFieldSpec.Num("dx", "Bước cột X", 600.0),
                ParamFieldSpec.Num("dy", "Bước hàng Y", 400.0),
                ParamFieldSpec.Num("padDia", "ĐK đế chân", 70.0),
                ParamFieldSpec.Num("footH", "Chiều cao chân", 80.0),
                ParamFieldSpec.Num("boltDia", "ĐK Bu lông (M)", 12.0),
                ParamFieldSpec.Check("bolt", "Chèn kèm Bu lông + Đai ốc", true),
                ParamFieldSpec.Check("is3d", "Tạo khối 3D Solid", true));
            if (dlg == null) return;

            var p = new GridFootBoltParams
            {
                Rows = Math.Max(1, dlg.GetInt("rows", 2)),
                Cols = Math.Max(1, dlg.GetInt("cols", 3)),
                SpacingX = dlg.GetDouble("dx", 600.0),
                SpacingY = dlg.GetDouble("dy", 400.0),
                PadDiameter = dlg.GetDouble("padDia", 70.0),
                FootHeight = dlg.GetDouble("footH", 80.0),
                BoltDiameter = dlg.GetDouble("boltDia", 12.0),
                IncludeBolt = dlg.GetBool("bolt", true),
                Is3D = dlg.GetBool("is3d", true)
            };

            RunAtPoint("\nChọn điểm gốc đặt Grid chân đế & bu lông: ", "GRID_FOOT_BOLT", (db, tr, pt) =>
            {
                var ids = GridConnectorEngine.GenerateGridFootBolts(db, tr, p, pt);
                return $"Đã tạo Grid {p.Rows}x{p.Cols} chân đế & bu lông ({ids.Count} đối tượng). Dùng lệnh CONNECT_MEMBERS để nối thanh!";
            }, pickEntityFirst: false);
            ZoomFitView(p.Is3D);
        }

        [CommandMethod("CONNECT_MEMBERS")]
        public void ConnectMembers()
        {
            var dlg = ComponentParamsDialog.Prompt(
                "CONNECT_MEMBERS",
                "Nối Thanh Khung Tự Động (CONNECT_MEMBERS)",
                "Quét chọn các chân/bolt hoặc pick từng điểm Snap để nối thanh dầm",
                ParamFieldSpec.Combo("profile", "Loại thanh nối", new[] { "Nhôm 40x40", "Nhôm 30x30", "Nhôm 20x20", "Thép hộp 40x40", "Thép hộp 50x50" }, "Nhôm 40x40"),
                ParamFieldSpec.Combo("input", "Cách chọn vị trí", new[] { "Quét chọn đối tượng (Grid/Chân/Bolt)", "Chọn điểm bằng Snap Point" }, "Quét chọn đối tượng (Grid/Chân/Bolt)"),
                ParamFieldSpec.Combo("topology", "Kiểu nối (khi quét chân)", new[] { MemberConnectParams.FullGridMode, "Bao lồi (Convex Hull)", "Chu vi ngoài", "Nối tuần tự" }, MemberConnectParams.FullGridMode),
                ParamFieldSpec.Num("zOffset", "Nâng cao độ Z (offset)", 20.0),
                ParamFieldSpec.Num("cutback", "Lùi mỗi đầu (Cut-back)", 0.0),
                ParamFieldSpec.Check("is3d", "Tạo khối 3D Solid", true));
            if (dlg == null) return;

            var p = new MemberConnectParams
            {
                ProfileType = dlg.GetString("profile"),
                ConnectMode = dlg.GetString("topology", MemberConnectParams.FullGridMode),
                ElevationOffsetZ = dlg.GetDouble("zOffset", 20.0),
                CutbackEachEndMm = dlg.GetDouble("cutback", 0.0),
                Is3D = dlg.GetBool("is3d", true)
            };
            bool bySelection = dlg.GetString("input").StartsWith("Quét");

            var doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var ed = doc.Editor;

            var segments = new System.Collections.Generic.List<(Point3d Start, Point3d End)>();

            if (bySelection)
            {
                var selFilter = new SelectionFilter(new[]
                {
                    new TypedValue((int)DxfCode.LayerName, "MECH_FOOT,MECH_FASTENER,MECH_GRID_NODE,STEEL_GUSSET,MECH_PLATE,MECH_CASTER,MECH_FRAME")
                });
                var selRes = ed.GetSelection(new PromptSelectionOptions
                {
                    MessageForAdding = "\nQuét chọn các chân đế / bu lông / điểm nút cần nối thanh: "
                }, selFilter);
                if (selRes.Status != PromptStatus.OK || selRes.Value == null) return;

                using (doc.LockDocument())
                using (var tr = doc.Database.TransactionManager.StartTransaction())
                {
                    var nodes = GridConnectorEngine.ExtractNodesFromSelection(tr, selRes.Value.GetObjectIds());
                    segments = GridConnectorEngine.BuildSegments(nodes, p.ConnectMode);
                    if (segments.Count == 0)
                    {
                        ed.WriteMessage(nodes.Count < 2
                            ? "\n[CONNECT_MEMBERS] Cần ít nhất 2 vị trí chân/nút khác nhau để nối thanh."
                            : AutoCAD.Shared.Localization.LocalizationService.T("\n[CONNECT_MEMBERS] Không có cặp chân/nút cùng hàng hoặc cột. Kiểm tra vị trí đã chọn.",
                                "\n[CONNECT_MEMBERS] No selected feet or nodes share a row or column. Check the selected positions."));
                        return;
                    }

                    var created = GridConnectorEngine.ConnectSegments(doc.Database, tr, segments, p);
                    tr.Commit();
                    ed.WriteMessage($"\n[CONNECT_MEMBERS] Đã tự động nối {created.Count} thanh {p.ProfileType} từ {nodes.Count} điểm chân!");
                }
                DrawingEventHub.NotifyManualChange("CONNECT_MEMBERS");
            }
            else
            {
                var p1Res = ed.GetPointWcs("\nChọn điểm đầu thanh nối (Snap Point): ");
                if (p1Res.Status != PromptStatus.OK) return;

                var prevPt = p1Res.Value;       // WCS cho dựng thanh
                var prevUcs = p1Res.UcsValue;   // UCS cho BasePoint (đường kéo theo con trỏ)
                while (true)
                {
                    var opt = new PromptPointOptions("\nChọn điểm tiếp theo (Enter để kết thúc): ")
                    {
                        UseBasePoint = true,
                        BasePoint = prevUcs,
                        AllowNone = true
                    };
                    var pNextRes = ed.GetPointWcs(opt);
                    if (pNextRes.Status != PromptStatus.OK) break;

                    segments.Add((prevPt, pNextRes.Value));
                    prevPt = pNextRes.Value;
                    prevUcs = pNextRes.UcsValue;
                }

                if (segments.Count == 0) return;

                using (doc.LockDocument())
                using (var tr = doc.Database.TransactionManager.StartTransaction())
                {
                    var created = GridConnectorEngine.ConnectSegments(doc.Database, tr, segments, p);
                    tr.Commit();
                    ed.WriteMessage($"\n[CONNECT_MEMBERS] Đã nối {created.Count} thanh {p.ProfileType} theo các điểm Snap!");
                }
                DrawingEventHub.NotifyManualChange("CONNECT_MEMBERS");
            }
        }

        // ============================================================
        // 9. XEM & CHỈNH SỬA THÔNG SỐ CẤU KIỆN (RIGHT PALETTESET)
        // ============================================================
        private static PartInspectorControl? _inspectorControl;

        private static PartInspectorControl GetOrCreateInspector()
        {
            _inspectorControl ??= new PartInspectorControl();
            return _inspectorControl;
        }

        [CommandMethod("EDIT_PART_PARAMS")]
        public void EditPartParams()
        {
            var doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var ed = doc.Editor;

            PaletteSetManager.RegisterRightTab("PartInspector", "Thông số", () => GetOrCreateInspector());
            PaletteSetManager.ShowRightTab("PartInspector");

            var implied = ed.SelectImplied();
            if (implied.Status == PromptStatus.OK && implied.Value != null && implied.Value.Count > 0)
            {
                GetOrCreateInspector().LoadEntity(implied.Value[implied.Value.Count - 1].ObjectId);
                return;
            }

            ed.WriteMessage("\n[EDIT_PART_PARAMS] Bảng Thông số đã mở bên phải — hãy click chọn bất kỳ đối tượng nào trên bản vẽ để xem & sửa.");
        }

        // ============================================================
        // 10. TIÊU CHUẨN KỸ THUẬT, KHUNG TÊN & TÍNH TOÁN (ISO / MASS / FIT)
        // ============================================================
        [CommandMethod("ISO_LAYERS")]
        public void IsoLayersCommand()
        {
            var doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            using (doc.LockDocument())
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                int count = EngineeringStandardsEngine.EnsureIsoMechanicalLayers(doc.Database, tr);
                tr.Commit();
                doc.Editor.WriteMessage($"\n[ISO_LAYERS] Đã khởi tạo/chuẩn hóa {count} Layer cơ khí theo chuẩn ISO 128 / ISO 13567.");
            }
            DrawingEventHub.NotifyManualChange("ISO_LAYERS");
        }

        [CommandMethod("TITLE_BLOCK")]
        public void TitleBlockCommand()
        {
            var dlg = ComponentParamsDialog.Prompt(
                "TITLE_BLOCK",
                "Khung Tên & Khổ Giấy Chuẩn (ISO 5457 / ISO 7200)",
                "Chọn khổ giấy A0–A4 và điền thông tin khung tên bản vẽ",
                ParamFieldSpec.Combo("paper", "Khổ giấy (ISO 5457)", new[] { "A4", "A3", "A2", "A1", "A0" }, "A3"),
                ParamFieldSpec.Str("no", "Mã bản vẽ", "MC-2025-001"),
                ParamFieldSpec.Str("name", "Tên chi tiết / Cụm", "KHUNG MÁY CHẾ TẠO"),
                ParamFieldSpec.Str("mat", "Vật liệu", "Thép SS400 / Nhôm 6063-T5"),
                ParamFieldSpec.Str("scale", "Tỷ lệ (ISO 5455)", "1:1"),
                ParamFieldSpec.Str("author", "Người thiết kế", "Kỹ sư CAD"));
            if (dlg == null) return;

            RunAtPoint("\nChọn góc dưới-trái đặt khung bản vẽ: ", "TITLE_BLOCK", (db, tr, pt) =>
            {
                EngineeringStandardsEngine.GenerateTitleBlock(
                    db, tr,
                    dlg.GetString("paper", "A3"),
                    dlg.GetString("no", "MC-2025-001"),
                    dlg.GetString("name", "KHUNG MÁY"),
                    dlg.GetString("mat", "Thép SS400"),
                    dlg.GetString("scale", "1:1"),
                    dlg.GetString("author", "Kỹ sư CAD"),
                    pt);
                return $"Đã tạo khung tên {dlg.GetString("paper")} ({dlg.GetString("no")}).";
            }, pickEntityFirst: false);
        }

        // MASS_CALC đã chuyển sang ProductionCommands (khối lượng riêng theo vật liệu từng chi tiết).

        [CommandMethod("TOL_FIT_CHECK")]
        public void TolFitCheckCommand()
        {
            var dlg = ComponentParamsDialog.Prompt(
                "TOL_FIT_CHECK",
                "Tra Dung Sai ISO 286 & Ký Hiệu Độ Nhám / GD&T",
                "Tra kiểu lắp ISO 286 (H7/g6, H7/p6...) và tùy chọn chèn ký hiệu lên bản vẽ",
                ParamFieldSpec.Num("dia", "Đường kính lắp ghép D", 30.0),
                ParamFieldSpec.Combo("fit", "Kiểu lắp (ISO 286)", new[] { "H7/g6", "H7/h6", "H7/js6", "H7/k6", "H7/p6", "H8/f7" }, "H7/g6"),
                ParamFieldSpec.Combo("ra", "Độ nhám bề mặt (ISO 21920)", new[] { "Ra 0.8", "Ra 1.6", "Ra 3.2", "Ra 6.3", "Ra 12.5" }, "Ra 1.6"),
                ParamFieldSpec.Check("place", "Chèn ký hiệu độ nhám & GD&T lên bản vẽ", true));
            if (dlg == null) return;

            double dia = dlg.GetDouble("dia", 30.0);
            string fit = dlg.GetString("fit", "H7/g6");
            string ra = dlg.GetString("ra", "Ra 1.6");
            bool place = dlg.GetBool("place", true);

            var res = EngineeringStandardsEngine.LookupIso286Fit(dia, fit);

            var doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var ed = doc.Editor;

            ed.WriteMessage($"\n[ISO 286] Ø{res.NominalDia:F0} {res.FitCode} => {res.FitType} | Lỗ: +{res.HoleUpperUm}/+{res.HoleLowerUm} µm | Trục: {res.ShaftUpperUm:+0.#;-0.#;0}/{res.ShaftLowerUm:+0.#;-0.#;0} µm | Khe hở/độ dôi: {res.MinClearanceUm:+0.#;-0.#;0} .. {res.MaxClearanceUm:+0.#;-0.#;0} µm");

            if (!place) return;

            var ptRes = ed.GetPointWcs("\nChọn vị trí đặt ký hiệu độ nhám & khung GD&T: ");
            if (ptRes.Status != PromptStatus.OK) return;

            using (doc.LockDocument())
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                EngineeringStandardsEngine.CreateSurfaceFinishSymbol(doc.Database, tr, ptRes.Value, ra);
                EngineeringStandardsEngine.CreateGdtFrame(doc.Database, tr,
                    new Point3d(ptRes.Value.X + 26, ptRes.Value.Y, ptRes.Value.Z), "⌖", "0.05", "A");
                tr.Commit();
            }
            DrawingEventHub.NotifyManualChange("TOL_FIT_CHECK");
        }

        [CommandMethod("AI_FRAME")]
        public void AiFrameCommand()
        {
            var dlg = ComponentParamsDialog.Prompt(
                "AI_FRAME",
                "AI Tạo Khung Máy Từ Mô Tả Tiếng Việt (AI_FRAME)",
                "Nhập mô tả ngắn để tự phân tích sang thông số L, W, H, vật liệu & chân đế",
                ParamFieldSpec.Str("prompt", "Mô tả khung máy", "khung nhôm 4040 dài 1500 rộng 800 cao 750 có chân tăng chỉnh"));
            if (dlg == null) return;

            string text = dlg.GetString("prompt").ToLowerInvariant();
            bool useAlu = !text.Contains("thép");
            double sec = text.Contains("2020") ? 20.0
                       : text.Contains("3030") ? 30.0
                       : text.Contains("50x50") || text.Contains("5050") ? 50.0
                       : 40.0;

            double length = ExtractDimension(text, new[] { "dài", "dai", "l=", "l " }, 1500.0);
            double width = ExtractDimension(text, new[] { "rộng", "rong", "w=", "w " }, 800.0);
            double height = ExtractDimension(text, new[] { "cao", "h=", "h " }, 750.0);
            bool hasFeet = text.Contains("chân") || text.Contains("chan") || !text.Contains("không chân");
            bool hasTop = text.Contains("mặt bàn") || text.Contains("mat ban") || text.Contains("tấm") || text.Contains("tam");

            var p = new MachineFrameParams
            {
                Length = length,
                Width = width,
                Height = height,
                SectionSize = sec,
                UseAluminumProfile = useAlu,
                IncludeFeet = hasFeet,
                IncludeTopPlate = hasTop
            };

            RunAtPoint($"\n[AI_FRAME] Đã hiểu: {(useAlu ? "Nhôm" : "Thép")} {sec:F0}x{sec:F0} | {length:F0}x{width:F0}x{height:F0} — Chọn điểm gốc: ", "AI_FRAME", (db, tr, pt) =>
            {
                var ids = MachineFrameEngine.GenerateMachineFrame(db, tr, p, pt);
                string spec = useAlu ? $"{sec:F0}{sec:F0}" : $"SHS {sec:F0}x{sec:F0}";
                string mat = useAlu ? "Nhôm 6063-T5" : "Thép SS400";
                ContextSnapHelper.AttachMetaToList(db, tr, ids, "FrameMember", spec, mat, pt, Vector3d.ZAxis, p.Height, 0, sec);
                return $"Đã dựng xong khung {(useAlu ? "Nhôm" : "Thép")} {length:F0}x{width:F0}x{height:F0} ({ids.Count} cấu kiện).";
            }, pickEntityFirst: false);
        }

        private static double ExtractDimension(string text, string[] keywords, double fallback)
        {
            foreach (var kw in keywords)
            {
                int idx = text.IndexOf(kw, StringComparison.Ordinal);
                if (idx < 0) continue;
                int start = idx + kw.Length;
                while (start < text.Length && !char.IsDigit(text[start])) start++;
                int end = start;
                while (end < text.Length && (char.IsDigit(text[end]) || text[end] == '.')) end++;
                if (end > start && double.TryParse(text[start..end], NumberStyles.Float, CultureInfo.InvariantCulture, out double val))
                {
                    return val;
                }
            }
            return fallback;
        }
    }
}
