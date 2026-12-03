using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Runtime;
using System.Linq;
using AutoCAD.Shared.Events;
using AutoCAD.Shared.Persistence;
using AutoCAD.Shared.UI;
using Cad.Contracts.Common;
using Cad.Contracts.Mechanical;
using MechanicalToolkit.Core;
using MechanicalToolkit.UI;
using ParamFieldSpec = MechanicalToolkit.UI.ParamFieldSpec;

namespace MechanicalToolkit
{
    public static class MechanicalModule
    {
        public static void RegisterUi()
        {
            PaletteSetManager.RegisterTab("Mechanical", "Cơ khí", () => new MechanicalToolkitControl());
        }
    }

    public class Commands
    {
        [CommandMethod("MECH_APP")]
        public void ShowMechApp()
        {
            MechanicalModule.RegisterUi();
            PaletteSetManager.ShowTab("Mechanical");
        }

        // ============================================================
        // HOLE_GEN — Khoan lỗ thật vào khối 3D theo cỡ ren chuẩn
        // ============================================================
        private static readonly string[] ThreadSizes = Cad.Geometry.Mechanical.MechanicalStandardsCatalog.MetricThreads.Select(t => t.Code).ToArray();

        [CommandMethod("HOLE_GEN", CommandFlags.UsePickSet)]
        public void HoleGenCommand()
        {
            var doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var ed = doc.Editor;
            if (!DrawingUnitsGuard.Confirm(doc)) return;

            var dlg = ComponentParamsDialog.Prompt(
                "HOLE_GEN",
                "Khoan Lỗ Theo Cỡ Ren (HOLE_GEN)",
                "Hướng khoan = trục Z của UCS hiện tại (UCS → Face để đặt lên mặt tấm). Lỗ được khoét thật vào khối, để lại đường tròn đánh dấu cho BOLT_GEN.",
                ParamFieldSpec.Combo("size", "Cỡ ren", ThreadSizes, "M8"),
                ParamFieldSpec.Combo("kind", "Kiểu lỗ", new[] { "Lỗ thông (bu lông + đai ốc)", "Lỗ taro (ren trong)", "Lỗ bậc cho DIN 912" }, "Lỗ thông (bu lông + đai ốc)"),
                ParamFieldSpec.Combo("fit", "Dãy lỗ thông ISO 273", new[] { "Tinh", "Trung bình", "Thô" }, "Trung bình"),
                ParamFieldSpec.Num("depth", "Chiều sâu (0 = xuyên suốt)", 0.0),
                ParamFieldSpec.Combo("placeMode", "Vị trí lỗ", new[] { "Chọn điểm (theo UCS)", "Theo đường tròn có sẵn" }, "Chọn điểm (theo UCS)"),
                ParamFieldSpec.Check("flip", "Đảo chiều khoan", false));
            if (dlg == null) return;

            var thread = Cad.Geometry.Mechanical.MechanicalStandardsCatalog.ParseThread(dlg.GetString("size", "M8"))
                         ?? Cad.Geometry.Mechanical.MechanicalStandardsCatalog.FindThread(8)!;
            string kindText = dlg.GetString("kind");
            var kind = kindText.Contains("taro") ? Cad.Geometry.Mechanical.HoleKind.Tapped
                     : kindText.Contains("bậc") ? Cad.Geometry.Mechanical.HoleKind.Counterbore
                     : Cad.Geometry.Mechanical.HoleKind.Clearance;
            var fit = dlg.GetString("fit") switch
            {
                "Tinh" => Cad.Geometry.Mechanical.HoleFit.Fine,
                "Thô" => Cad.Geometry.Mechanical.HoleFit.Coarse,
                _ => Cad.Geometry.Mechanical.HoleFit.Medium
            };
            var spec = Cad.Geometry.Mechanical.FastenerStackPlanner.PlanHole(thread, kind, fit);
            double depth = Math.Max(0, dlg.GetDouble("depth", 0));
            bool flip = dlg.GetBool("flip", false);

            // 1) Khối cần khoan (bỏ qua = chỉ đặt dấu lỗ 2D)
            var targets = new List<ObjectId>();
            var solidFilter = new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "3DSOLID") });
            var tSel = ed.GetSelection(new PromptSelectionOptions
            {
                MessageForAdding = "\nChọn tấm/khối cần khoan (chọn nhiều tấm chồng nhau để khoan xuyên) <Enter = chỉ đặt dấu lỗ 2D>: "
            }, solidFilter);
            if (tSel.Status == PromptStatus.OK) targets.AddRange(tSel.Value.GetObjectIds());
            else if (tSel.Status == PromptStatus.Cancel) return;

            // 2) Vị trí + hướng
            var placements = new List<(Autodesk.AutoCAD.Geometry.Point3d Pt, Autodesk.AutoCAD.Geometry.Vector3d Axis)>();
            var ucs = ed.CurrentUserCoordinateSystem;
            var ucsZ = Autodesk.AutoCAD.Geometry.Vector3d.ZAxis.TransformBy(ucs);

            if (dlg.GetString("placeMode").StartsWith("Theo"))
            {
                var cSel = ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\nChọn các đường tròn đánh dấu tâm lỗ: " },
                    new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "CIRCLE") }));
                if (cSel.Status != PromptStatus.OK) return;
                using (var trR = doc.Database.TransactionManager.StartOpenCloseTransaction())
                {
                    foreach (var id in cSel.Value.GetObjectIds())
                        if (trR.GetObject(id, OpenMode.ForRead) is Autodesk.AutoCAD.DatabaseServices.Circle c)
                            placements.Add((c.Center, c.Normal));
                    trR.Commit();
                }
            }
            else
            {
                ed.WriteMessage($"\n[HOLE_GEN] {spec.Label} — hướng khoan theo -Z của UCS. Enter để kết thúc.");
                while (true)
                {
                    var pr = ed.GetPoint(new PromptPointOptions($"\nChọn tâm lỗ #{placements.Count + 1} <Enter = xong>: ") { AllowNone = true });
                    if (pr.Status != PromptStatus.OK) break;
                    placements.Add((pr.Value.TransformBy(ucs), ucsZ));
                }
            }
            if (placements.Count == 0) return;

            // 3) Khoan
            using (doc.LockDocument())
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                int ok = 0;
                var grips = new List<double>();
                foreach (var (pt, axis0) in placements)
                {
                    var axis = flip ? axis0.Negate() : axis0;
                    var res = HoleBoltEngine.CutHole(doc.Database, tr, targets, pt, axis, spec, depth, spec.Label);
                    foreach (var w in res.Warnings)
                    {
                        ed.WriteMessage($"\n  ! {w}");
                        AutoCAD.Shared.UI.WarningCenter.Add("HOLE_GEN", w.ToString() ?? string.Empty);
                    }
                    if (targets.Count > 0 && res.SolidsCut == 0) continue;
                    ok++;
                    grips.Add(res.GripMm);
                }
                tr.Commit();
                string gripInfo = grips.Count > 0 && targets.Count > 0
                    ? $" | chiều dày kẹp đo được: {string.Join(", ", grips.Select(g => g.ToString("0.#")).Distinct())} mm"
                    : "";
                ed.WriteMessage($"\n[HOLE_GEN] Đã tạo {ok}/{placements.Count} lỗ {spec.Label}{gripInfo}. → Chọn các đường tròn đánh dấu rồi chạy BOLT_GEN.");
            }
            DrawingEventHub.NotifyManualChange("HOLE_GEN");
        }

        // ============================================================
        // BOLT_GEN — Bu lông tự nhận lỗ: cỡ M, chiều dài theo chiều dày kẹp, DIN 933/912/934/125
        // ============================================================
        [CommandMethod("BOLT_GEN", CommandFlags.UsePickSet)]
        public void BoltGenCommand()
        {
            var doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var ed = doc.Editor;
            if (!DrawingUnitsGuard.Confirm(doc)) return;

            ObjectId[]? holes = null;
            var implied = ed.SelectImplied();
            if (implied.Status == PromptStatus.OK && implied.Value != null) holes = implied.Value.GetObjectIds();

            var projectSettings = ProjectSettingsService.Read(doc.Database);
            var dlg = ComponentParamsDialog.Prompt(
                "BOLT_GEN",
                "Lắp Bu Lông Tự Động (BOLT_GEN)",
                "Chọn đường tròn đánh dấu lỗ (từ HOLE_GEN) hoặc đường tròn bất kỳ: cỡ ren lấy theo đường kính lỗ, chiều dài theo chiều dày kẹp.",
                ParamFieldSpec.Combo("size", "Cỡ ren", new[] { "Tự động theo lỗ" }.Concat(ThreadSizes).ToArray(), "Tự động theo lỗ"),
                ParamFieldSpec.Combo("head", "Kiểu bu lông", new[] { "Lục giác ngoài DIN 933", "Lục giác chìm DIN 912" }, "Lục giác ngoài DIN 933"),
                ParamFieldSpec.Combo("grade", "Cấp bền / vật liệu", new[] { "8.8", "10.9", "12.9", "A2-70", "A4-80" }, projectSettings.FastenerGrade),
                ParamFieldSpec.Check("wHead", "Vòng đệm dưới đầu", true),
                ParamFieldSpec.Check("wNut", "Vòng đệm dưới đai ốc", true),
                ParamFieldSpec.Num("grip", "Chiều dày kẹp (0 = lấy từ lỗ)", 0.0),
                ParamFieldSpec.Num("len", "Chiều dài bu lông (0 = tự tính)", 0.0),
                ParamFieldSpec.Combo("tapMat", "Vật liệu lỗ taro", new[] { "Thép (1.0d)", "Gang (1.25d)", "Nhôm (1.5d)" }, "Thép (1.0d)"));
            if (dlg == null) return;

            if (holes == null || holes.Length == 0)
            {
                var sel = ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\nChọn các đường tròn đánh dấu lỗ: " },
                    new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "CIRCLE") }));
                if (sel.Status != PromptStatus.OK) return;
                holes = sel.Value.GetObjectIds();
            }

            string sizeText = dlg.GetString("size", "Tự động theo lỗ");
            var forcedThread = sizeText.StartsWith("M") ? Cad.Geometry.Mechanical.MechanicalStandardsCatalog.ParseThread(sizeText) : null;
            var head = dlg.GetString("head").Contains("912") ? Cad.Geometry.Mechanical.BoltHeadKind.Socket : Cad.Geometry.Mechanical.BoltHeadKind.Hex;
            string grade = dlg.GetString("grade", projectSettings.FastenerGrade);
            double gripOverride = Math.Max(0, dlg.GetDouble("grip", 0));
            double lenOverride = Math.Max(0, dlg.GetDouble("len", 0));
            double engage = dlg.GetString("tapMat").StartsWith("Nhôm") ? 1.5 : dlg.GetString("tapMat").StartsWith("Gang") ? 1.25 : 1.0;

            using (doc.LockDocument())
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                int placed = 0, skipped = 0;
                var summary = new Dictionary<string, int>();
                foreach (var id in holes)
                {
                    if (tr.GetObject(id, OpenMode.ForRead) is not Autodesk.AutoCAD.DatabaseServices.Circle circle) { skipped++; continue; }
                    if (string.Equals(circle.Layer, HoleBoltEngine.CounterboreLayer, StringComparison.OrdinalIgnoreCase)) continue; // vòng bậc, không phải lỗ
                    MechanicalMetadataService.TryReadPartMeta(tr, id, out var holeMeta);
                    bool isHoleMarker = holeMeta != null && holeMeta.Category == "Hole";
                    bool tapped = isHoleMarker && (holeMeta!.Spec.Contains("taro", StringComparison.OrdinalIgnoreCase));

                    var thread = forcedThread
                                 ?? (isHoleMarker && holeMeta!.SectionSizeMm > 0 ? Cad.Geometry.Mechanical.MechanicalStandardsCatalog.FindThread((int)Math.Round(holeMeta.SectionSizeMm)) : null)
                                 ?? Cad.Geometry.Mechanical.MechanicalStandardsCatalog.MatchThreadFromHole(circle.Radius * 2, out tapped);
                    if (thread == null)
                    {
                        ed.WriteMessage($"\n  ! Lỗ Ø{circle.Radius * 2:0.##} [{id.Handle}] không khớp cỡ ren nào — chọn cỡ ren cố định trong hộp thoại.");
                        skipped++;
                        continue;
                    }

                    double grip = gripOverride > 0 ? gripOverride : (isHoleMarker ? holeMeta!.LengthMm : 0);
                    var stack = Cad.Geometry.Mechanical.FastenerStackPlanner.Plan(thread, grip, new Cad.Geometry.Mechanical.FastenerOptions
                    {
                        Head = head,
                        Tapped = tapped,
                        Grade = grade,
                        WasherUnderHead = dlg.GetBool("wHead", true) && !(isHoleMarker && holeMeta!.StationMm > 0), // lỗ bậc: không đệm dưới đầu
                        WasherUnderNut = dlg.GetBool("wNut", true),
                        TappedEngagementFactor = engage,
                        ForcedLengthMm = lenOverride
                    });

                    // Lỗ bậc: mặt tựa đầu bu lông nằm sâu StationMm dưới mặt vào
                    var axis = circle.Normal.GetNormal();
                    var seat = circle.Center - axis * (isHoleMarker ? holeMeta!.StationMm : 0);
                    HoleBoltEngine.InsertStack(doc.Database, tr, stack, seat, axis, isHoleMarker ? holeMeta : null);

                    foreach (var w in stack.Warnings)
                    {
                        ed.WriteMessage($"\n  ! [{id.Handle}] {w}");
                        AutoCAD.Shared.UI.WarningCenter.Add("BOLT_GEN", w.ToString() ?? string.Empty);
                    }
                    foreach (var c in stack.Components)
                        summary[c.Spec] = summary.TryGetValue(c.Spec, out int n) ? n + 1 : 1;
                    placed++;
                }
                tr.Commit();

                ed.WriteMessage($"\n[BOLT_GEN] Đã lắp {placed} cụm bu lông" + (skipped > 0 ? $" (bỏ qua {skipped})" : "") + ":");
                foreach (var kv in summary.OrderBy(k => k.Key)) ed.WriteMessage($"\n   {kv.Value,3} × {kv.Key}");
            }
            DrawingEventHub.NotifyManualChange("BOLT_GEN");
        }

        [CommandMethod("FLANGE_GEN")]
        public void FlangeGenCommand()
        {
            var doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var ed = doc.Editor;
            if (!DrawingUnitsGuard.Confirm(doc)) return;
            bool ucsPlace = false;

            var parentMeta = ContextSnapHelper.TryPickParent(ed, doc.Database, "\nChọn ống/trục nối mặt bích (hoặc Enter để bỏ qua): ");
            double defId = parentMeta?.DiameterMm > 0 ? parentMeta.DiameterMm : 100.0;
            double defOd = Math.Round(defId * 1.8 + 20.0, 0);
            double defPcd = Math.Round((defOd + defId) * 0.5 + 10.0, 0);

            var dlg = ComponentParamsDialog.Prompt(
                "FLANGE_GEN",
                "Mặt Bích Vòng Chia Lỗ PCD (FLANGE_GEN)",
                parentMeta != null ? $"Nối tiếp {parentMeta.Category} ({parentMeta.Spec})" : "Nhập đường kính ngoài, trong, PCD và số lỗ bu lông",
                ParamFieldSpec.Num("od", "ĐK ngoài OD", defOd),
                ParamFieldSpec.Num("id", "ĐK trong ID", defId),
                ParamFieldSpec.Num("pcd", "ĐK vòng chia lỗ PCD", defPcd),
                ParamFieldSpec.Num("count", "Số lỗ bu lông", 8.0, "lỗ"),
                ParamFieldSpec.Num("holeDia", "ĐK lỗ bu lông", 14.0),
                ParamFieldSpec.Num("thick", "Độ dày mặt bích", 20.0),
                ParamFieldSpec.Check("is3d", "Tạo khối 3D Solid", true));
            if (dlg == null) return;

            var insertPt = parentMeta != null
                ? MechanicalMetadataService.GetAxisEndPoint(parentMeta)
                : default;

            if (parentMeta == null)
            {
                var ptPrompt = ed.GetPoint("\nChọn tâm mặt bích (Pick flange center): ");
                if (ptPrompt.Status != PromptStatus.OK) return;
                insertPt = ptPrompt.Value;
                ucsPlace = true;
            }

            var p = new FlangePatternParams
            {
                OuterDiameter = dlg.GetDouble("od", 200.0),
                InnerDiameter = dlg.GetDouble("id", 100.0),
                PCD = dlg.GetDouble("pcd", 160.0),
                HoleCount = Math.Max(2, dlg.GetInt("count", 8)),
                HoleDiameter = dlg.GetDouble("holeDia", 14.0),
                Thickness = dlg.GetDouble("thick", 20.0),
                Is3D = dlg.GetBool("is3d", true)
            };
            using (doc.LockDocument())
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                using var ucsScope = ucsPlace ? new UcsPlacementScope(doc.Database, ed) : null;
                var ids = FlangePatternEngine.GenerateFlangeWithHoles(doc.Database, tr, p, insertPt);
                var axisDir = parentMeta != null ? MechanicalMetadataService.GetAxisDir(parentMeta) : Autodesk.AutoCAD.Geometry.Vector3d.ZAxis;
                ContextSnapHelper.AttachMetaToList(doc.Database, tr, ids, "Flange", $"OD{p.OuterDiameter:F0}/ID{p.InnerDiameter:F0} PCD{p.PCD:F0}", "Thép SS400 / A105",
                    insertPt, axisDir, p.Thickness, p.InnerDiameter, 0, "", parentMeta: parentMeta);
                ucsScope?.Apply(tr);
                tr.Commit();
                ed.WriteMessage($"\n[FLANGE_GEN] Đã tạo mặt bích PCD={p.PCD}mm với {p.HoleCount} lỗ.");
            }
            DrawingEventHub.NotifyManualChange("FLANGE_GEN");
        }

        [CommandMethod("SHAFT_GEN")]
        public void ShaftGenCommand()
        {
            var dlg = ComponentParamsDialog.Prompt(
                "SHAFT_GEN",
                "Trục Bậc Cơ Khí (SHAFT_GEN)",
                "Nhập chuỗi cấu hình các đoạn trục (ví dụ: D30xL40, D40xL60)",
                ParamFieldSpec.Str("cfg", "Các đoạn trục (DxL)", "D30xL40, D40xL60, D50xL80, D35xL30"),
                ParamFieldSpec.Check("is3d", "Tạo khối 3D Solid", true));
            if (dlg == null) return;

            var segs = new List<ShaftSegment>();
            foreach (var part in dlg.GetString("cfg").Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string clean = part.Trim().ToUpperInvariant();
                int dIdx = clean.IndexOf('D');
                int xIdx = clean.IndexOf('X');
                int lIdx = clean.IndexOf('L');
                if (dIdx >= 0 && xIdx > dIdx)
                {
                    string dStr = clean.Substring(dIdx + 1, xIdx - dIdx - 1);
                    string lStr = lIdx > xIdx ? clean.Substring(lIdx + 1) : clean.Substring(xIdx + 1);
                    if (double.TryParse(dStr, NumberStyles.Float, CultureInfo.InvariantCulture, out double dia) &&
                        double.TryParse(lStr, NumberStyles.Float, CultureInfo.InvariantCulture, out double len))
                    {
                        segs.Add(new ShaftSegment { Diameter = dia, Length = len });
                    }
                }
            }
            if (segs.Count == 0)
            {
                segs.Add(new ShaftSegment { Diameter = 30, Length = 40 });
                segs.Add(new ShaftSegment { Diameter = 40, Length = 60 });
                segs.Add(new ShaftSegment { Diameter = 50, Length = 80 });
                segs.Add(new ShaftSegment { Diameter = 35, Length = 30 });
            }

            var doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var ed = doc.Editor;
            if (!DrawingUnitsGuard.Confirm(doc)) return;

            // Vị trí chọn bằng xem trước (jig) sau khi dựng tại gốc
            var ptPrompt = new { Value = Autodesk.AutoCAD.Geometry.Point3d.Origin };

            bool is3d = dlg.GetBool("is3d", true);
            using (doc.LockDocument())
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                using var placeTracker = new AppendTracker(doc.Database);
                var id = ShaftGenerator.GenerateShaft(doc.Database, tr, segs, ptPrompt.Value, is3d);
                double totalLen = segs.Sum(s => s.Length);
                double maxDia = segs.Max(s => s.Diameter);
                ContextSnapHelper.AttachMeta(doc.Database, tr, id, "Shaft", dlg.GetString("cfg"), "Thép 45# / C45",
                    ptPrompt.Value, Autodesk.AutoCAD.Geometry.Vector3d.XAxis, totalLen, maxDia);
                if (!PreviewPlacement.Place(doc, tr, placeTracker, "Chọn điểm đầu trục bậc", out _))
                {
                    ed.WriteMessage("\n[SHAFT_GEN] Đã hủy.");
                    return;
                }
                tr.Commit();
                ed.WriteMessage($"\n[SHAFT_GEN] Đã tạo trục bậc {segs.Count} đoạn (Dmax={maxDia:F0}, L={totalLen:F0}mm).");
            }
            DrawingEventHub.NotifyManualChange("SHAFT_GEN");
        }

        [CommandMethod("STEEL_GEN")]
        public void SteelGenCommand()
        {
            var dlg = ComponentParamsDialog.Prompt(
                "STEEL_GEN",
                "Thép Hình Kết Cấu (STEEL_GEN)",
                "Chọn loại tiết diện H/I, U/C, L hoặc thép hộp",
                ParamFieldSpec.Combo("type", "Loại thép hình", new[] { "HBeam (H/I)", "CChannel (U/C)", "AngleL (Thép góc V)", "BoxSection (Thép hộp)" }, "HBeam (H/I)"),
                ParamFieldSpec.Num("h", "Chiều cao H", 200.0),
                ParamFieldSpec.Num("w", "Bề rộng cánh B", 200.0),
                ParamFieldSpec.Num("tw", "Dày bụng tw", 8.0),
                ParamFieldSpec.Num("tf", "Dày cánh tf", 12.0),
                ParamFieldSpec.Num("len", "Chiều dài L", 2000.0),
                ParamFieldSpec.Check("is3d", "Tạo khối 3D Solid", true));
            if (dlg == null) return;

            var secType = dlg.GetString("type") switch
            {
                string s when s.Contains("CChannel") => SteelSectionType.CChannel,
                string s when s.Contains("AngleL") => SteelSectionType.AngleL,
                string s when s.Contains("Box") => SteelSectionType.BoxSection,
                _ => SteelSectionType.HBeam
            };

            var doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var ed = doc.Editor;
            if (!DrawingUnitsGuard.Confirm(doc)) return;

            // Vị trí chọn bằng xem trước (jig) sau khi dựng tại gốc
            var ptPrompt = new { Value = Autodesk.AutoCAD.Geometry.Point3d.Origin };

            var p = new SteelSectionParams
            {
                Type = secType,
                Height = dlg.GetDouble("h", 200.0),
                Width = dlg.GetDouble("w", 200.0),
                WebThick = dlg.GetDouble("tw", 8.0),
                FlangeThick = dlg.GetDouble("tf", 12.0),
                Length = dlg.GetDouble("len", 2000.0),
                Is3D = dlg.GetBool("is3d", true)
            };
            p.StandardName = $"{secType} {p.Height:F0}x{p.Width:F0}";

            using (doc.LockDocument())
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                using var placeTracker = new AppendTracker(doc.Database);
                var id = StructuralSteelEngine.GenerateSteelBeam(doc.Database, tr, p, ptPrompt.Value);
                ContextSnapHelper.AttachMeta(doc.Database, tr, id, "FrameMember", p.StandardName, "Thép SS400",
                    ptPrompt.Value, Autodesk.AutoCAD.Geometry.Vector3d.ZAxis, p.Length, 0, Math.Max(p.Height, p.Width));
                if (!PreviewPlacement.Place(doc, tr, placeTracker, "Chọn điểm đặt dầm thép", out _))
                {
                    ed.WriteMessage("\n[STEEL_GEN] Đã hủy.");
                    return;
                }
                tr.Commit();
                ed.WriteMessage($"\n[STEEL_GEN] Đã tạo {p.StandardName} L={p.Length:F0}mm.");
            }
            DrawingEventHub.NotifyManualChange("STEEL_GEN");
        }

        [CommandMethod("GUSSET_PLATE")]
        public void GussetPlateCommand()
        {
            var doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var ed = doc.Editor;
            if (!DrawingUnitsGuard.Confirm(doc)) return;

            var dlg = ComponentParamsDialog.Prompt(
                "GUSSET_PLATE",
                "Bản Mã Liên Kết (GUSSET_PLATE)",
                "Chọn 2 thanh giao nhau để đặt đúng 1 bản mã tại góc",
                ParamFieldSpec.Combo("placeMode", "Cách đặt vị trí", new[] { "Chọn 2 thanh giao nhau (1 góc = 1 cái)", "Chọn điểm thủ công (Xem trước)" }, "Chọn 2 thanh giao nhau (1 góc = 1 cái)"),
                ParamFieldSpec.Combo("faceSide", "Mặt đặt trên khung", new[] { "Mặt ngoài khung", "Mặt trong góc" }, "Mặt ngoài khung"),
                ParamFieldSpec.Num("w", "Chiều rộng W", 80.0),
                ParamFieldSpec.Num("h", "Chiều cao H", 80.0),
                ParamFieldSpec.Num("t", "Độ dày t", 6.0),
                ParamFieldSpec.Num("rows", "Số hàng lỗ", 2.0, "lỗ"),
                ParamFieldSpec.Num("cols", "Số cột lỗ", 2.0, "lỗ"),
                ParamFieldSpec.Num("hole", "ĐK lỗ bu lông", 9.0),
                ParamFieldSpec.Check("withBolts", "Tạo kèm bu lông 3D", true),
                ParamFieldSpec.Check("is3d", "Tạo khối 3D Solid", true));
            if (dlg == null) return;

            double w = dlg.GetDouble("w", 80.0);
            double h = dlg.GetDouble("h", 80.0);
            int rows = Math.Max(1, dlg.GetInt("rows", 2));
            int cols = Math.Max(1, dlg.GetInt("cols", 2));
            double holeDia = dlg.GetDouble("hole", 9.0);
            double marginX = Math.Max(holeDia * 1.4, w * 0.18);
            double marginY = Math.Max(holeDia * 1.4, h * 0.18);
            var p = new GussetPlateParams
            {
                Width = w,
                Height = h,
                Thickness = dlg.GetDouble("t", 6.0),
                CornerCut = Math.Min(50.0, Math.Min(w, h) * 0.2),
                BoltRows = rows,
                BoltCols = cols,
                HoleDia = holeDia,
                SpacingX = cols > 1 ? Math.Max(holeDia * 1.5, (w - 2 * marginX) / (cols - 1)) : 0,
                SpacingY = rows > 1 ? Math.Max(holeDia * 1.5, (h - 2 * marginY) / (rows - 1)) : 0,
                Is3D = dlg.GetBool("is3d", true)
            };
            bool withBolts = dlg.GetBool("withBolts", true);

            bool pickTwoBars = dlg.GetString("placeMode").StartsWith("Chọn 2");
            bool placeInside = dlg.GetString("faceSide").Contains("trong");
            if (pickTwoBars)
            {
                var pick1 = ed.GetEntity("\nChọn thanh thứ 1 tại góc (dầm hoặc cột): ");
                if (pick1.Status != PromptStatus.OK) return;
                var pick2 = ed.GetEntity("\nChọn thanh thứ 2 giao với thanh 1: ");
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
                    var frameCenter = ComputeFrameCenter(doc.Database, tr, ext1);

                    var dir1 = BarDirection(meta1, ext1);
                    var dir2 = BarDirection(meta2, ext2);

                    // Ưu tiên thanh ngang làm X', thanh đứng làm Y'
                    bool firstIsVertical = Math.Abs(dir1.Z) > 0.7 && Math.Abs(dir2.Z) <= 0.7;
                    var hExt = firstIsVertical ? ext2 : ext1;
                    var vExt = firstIsVertical ? ext1 : ext2;
                    var hDir = firstIsVertical ? dir2 : dir1;
                    var vDir = firstIsVertical ? dir1 : dir2;
                    var hMeta = firstIsVertical ? meta2 : meta1;
                    var vMeta = firstIsVertical ? meta1 : meta2;

                    // Giao điểm 2 thanh = điểm chung gần nhất giữa 2 hộp bao
                    var cornerCenter = new Autodesk.AutoCAD.Geometry.Point3d(
                        (Math.Max(hExt.MinPoint.X, vExt.MinPoint.X) + Math.Min(hExt.MaxPoint.X, vExt.MaxPoint.X)) * 0.5,
                        (Math.Max(hExt.MinPoint.Y, vExt.MinPoint.Y) + Math.Min(hExt.MaxPoint.Y, vExt.MaxPoint.Y)) * 0.5,
                        (Math.Max(hExt.MinPoint.Z, vExt.MinPoint.Z) + Math.Min(hExt.MaxPoint.Z, vExt.MaxPoint.Z)) * 0.5);

                    // X' hướng từ góc vào tâm thanh ngang; Y' hướng từ góc vào tâm thanh đứng
                    var hCenter = BoxCenter(hExt);
                    var vCenter = BoxCenter(vExt);
                    var xAxis = hDir.DotProduct(hCenter - cornerCenter) >= 0 ? hDir : -hDir;
                    var yAxis = vDir.DotProduct(vCenter - cornerCenter) >= 0 ? vDir : -vDir;
                    // Đảm bảo X' và Y' vuông góc
                    yAxis = (yAxis - xAxis * yAxis.DotProduct(xAxis)).GetNormal();
                    var normalAxis = xAxis.CrossProduct(yAxis).GetNormal();

                    double halfProfile = (hMeta?.SectionSizeMm > 1 ? hMeta.SectionSizeMm : vMeta?.SectionSizeMm > 1 ? vMeta.SectionSizeMm : 40.0) * 0.5;
                    var toFrameCenter = frameCenter - cornerCenter;
                    var outDir = normalAxis.DotProduct(toFrameCenter) <= 0 ? normalAxis : -normalAxis;
                    var sideDir = placeInside ? -outDir : outDir;

                    // Đưa gốc bản mã ra mép ngoài cùng của góc (chỉ dịch theo X'/Y' ra mép thanh ngoài, dịch theo sideDir ra mặt thanh)
                    var cornerOrigin = cornerCenter - xAxis * halfProfile - yAxis * halfProfile + sideDir * halfProfile;
                    if (normalAxis.DotProduct(sideDir) < 0)
                        cornerOrigin -= normalAxis * p.Thickness;

                    var id = StructuralSteelEngine.GenerateGussetPlate(doc.Database, tr, p, Autodesk.AutoCAD.Geometry.Point3d.Origin);
                    var align = Autodesk.AutoCAD.Geometry.Matrix3d.AlignCoordinateSystem(
                        Autodesk.AutoCAD.Geometry.Point3d.Origin,
                        Autodesk.AutoCAD.Geometry.Vector3d.XAxis,
                        Autodesk.AutoCAD.Geometry.Vector3d.YAxis,
                        Autodesk.AutoCAD.Geometry.Vector3d.ZAxis,
                        cornerOrigin, xAxis, yAxis, normalAxis);
                    if (tr.GetObject(id, OpenMode.ForWrite) is Entity ent)
                        ent.TransformBy(align);

                    ContextSnapHelper.AttachMeta(doc.Database, tr, id, "Plate", $"Bản mã {p.Width:F0}x{p.Height:F0}xt{p.Thickness:F0}", "Thép SS400",
                        cornerOrigin, normalAxis, p.Thickness, 0, p.Width, "", parentMeta: hMeta ?? vMeta);

                    if (withBolts && p.Is3D)
                    {
                        MechanicalMetadataService.TryReadPartMeta(tr, id, out var plateMeta);
                        var thread = Cad.Geometry.Mechanical.MechanicalStandardsCatalog.MatchThreadFromHole(p.HoleDia, out _)
                                     ?? Cad.Geometry.Mechanical.MechanicalStandardsCatalog.FindThread(8)!;
                        var stack = Cad.Geometry.Mechanical.FastenerStackPlanner.Plan(thread, p.Thickness + 6.0, new Cad.Geometry.Mechanical.FastenerOptions
                        {
                            Head = Cad.Geometry.Mechanical.BoltHeadKind.Socket,
                            Tapped = true,
                            Grade = "8.8",
                            WasherUnderHead = true,
                            WasherUnderNut = false
                        });
                        double startX = (p.Width - ((p.BoltCols - 1) * p.SpacingX)) * 0.5;
                        double startY = (p.Height - ((p.BoltRows - 1) * p.SpacingY)) * 0.4;
                        double localZ = normalAxis.DotProduct(sideDir) >= 0 ? p.Thickness : 0.0;
                        for (int r = 0; r < p.BoltRows; r++)
                        {
                            for (int c = 0; c < p.BoltCols; c++)
                            {
                                var localSeat = new Autodesk.AutoCAD.Geometry.Point3d(startX + c * p.SpacingX, startY + r * p.SpacingY, localZ);
                                var worldSeat = localSeat.TransformBy(align);
                                HoleBoltEngine.InsertStack(doc.Database, tr, stack, worldSeat, sideDir, plateMeta);
                            }
                        }
                    }

                    tr.Commit();
                    ed.WriteMessage($"\n[GUSSET_PLATE] Đã tạo 1 bản mã {p.Width}x{p.Height}xt={p.Thickness}mm ({(placeInside ? "mặt trong" : "mặt ngoài")}).");
                }
                DrawingEventHub.NotifyManualChange("GUSSET_PLATE");
                return;
            }

            // Vị trí chọn bằng xem trước (jig) sau khi dựng tại gốc
            var ptPrompt = new { Value = Autodesk.AutoCAD.Geometry.Point3d.Origin };
            using (doc.LockDocument())
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                using var placeTracker = new AppendTracker(doc.Database);
                var id = StructuralSteelEngine.GenerateGussetPlate(doc.Database, tr, p, ptPrompt.Value);
                ContextSnapHelper.AttachMeta(doc.Database, tr, id, "Plate", $"Bản mã {p.Width:F0}x{p.Height:F0}xt{p.Thickness:F0}", "Thép SS400",
                    ptPrompt.Value, Autodesk.AutoCAD.Geometry.Vector3d.ZAxis, p.Thickness, 0, p.Width, "");
                if (!PreviewPlacement.Place(doc, tr, placeTracker, "Chọn góc đặt bản mã liên kết", out _))
                {
                    ed.WriteMessage("\n[GUSSET_PLATE] Đã hủy.");
                    return;
                }
                tr.Commit();
                ed.WriteMessage($"\n[GUSSET_PLATE] Đã tạo bản mã liên kết {p.Width}x{p.Height}xt={p.Thickness}mm.");
            }
            DrawingEventHub.NotifyManualChange("GUSSET_PLATE");
        }

        private static Autodesk.AutoCAD.Geometry.Point3d ComputeFrameCenter(Database db, Transaction tr, Extents3d fallbackBounds)
        {
            var ms = (BlockTableRecord)tr.GetObject(SymbolUtilityServices.GetBlockModelSpaceId(db), OpenMode.ForRead);
            double sumX = 0, sumY = 0, sumZ = 0;
            int count = 0;
            foreach (ObjectId id in ms)
            {
                if (id.IsErased || tr.GetObject(id, OpenMode.ForRead) is not Entity ent) continue;
                if (ent.Layer != "MECH_FRAME" && ent.Layer != "STEEL_STRUCTURAL") continue;
                try
                {
                    var ext = ent.GeometricExtents;
                    sumX += (ext.MinPoint.X + ext.MaxPoint.X) * 0.5;
                    sumY += (ext.MinPoint.Y + ext.MaxPoint.Y) * 0.5;
                    sumZ += (ext.MinPoint.Z + ext.MaxPoint.Z) * 0.5;
                    count++;
                }
                catch { }
            }
            if (count > 0) return new Autodesk.AutoCAD.Geometry.Point3d(sumX / count, sumY / count, sumZ / count);
            return new Autodesk.AutoCAD.Geometry.Point3d(
                (fallbackBounds.MinPoint.X + fallbackBounds.MaxPoint.X) * 0.5,
                (fallbackBounds.MinPoint.Y + fallbackBounds.MaxPoint.Y) * 0.5,
                (fallbackBounds.MinPoint.Z + fallbackBounds.MaxPoint.Z) * 0.5);
        }

        private static Autodesk.AutoCAD.Geometry.Point3d BoxCenter(Extents3d ext) =>
            new((ext.MinPoint.X + ext.MaxPoint.X) * 0.5, (ext.MinPoint.Y + ext.MaxPoint.Y) * 0.5, (ext.MinPoint.Z + ext.MaxPoint.Z) * 0.5);

        private static Autodesk.AutoCAD.Geometry.Vector3d BarDirection(MechanicalPartMeta? meta, Extents3d ext)
        {
            if (meta != null)
            {
                var d = new Autodesk.AutoCAD.Geometry.Vector3d(meta.AxisDirX, meta.AxisDirY, meta.AxisDirZ);
                if (d.Length > 1e-6) return d.GetNormal();
            }
            double dx = ext.MaxPoint.X - ext.MinPoint.X;
            double dy = ext.MaxPoint.Y - ext.MinPoint.Y;
            double dz = ext.MaxPoint.Z - ext.MinPoint.Z;
            if (dz >= dx && dz >= dy) return Autodesk.AutoCAD.Geometry.Vector3d.ZAxis;
            return dx >= dy ? Autodesk.AutoCAD.Geometry.Vector3d.XAxis : Autodesk.AutoCAD.Geometry.Vector3d.YAxis;
        }

        [CommandMethod("PIPE_GEN")]
        public void PipeGenCommand()
        {
            var doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var ed = doc.Editor;
            if (!DrawingUnitsGuard.Confirm(doc)) return;
            bool ucsPlace = false;

            var parentMeta = ContextSnapHelper.TryPickParent(ed, doc.Database, "\nChọn ống/co trước để nối tiếp (hoặc Enter để chọn điểm mới): ");
            string defDn = "DN100";
            if (parentMeta != null && !string.IsNullOrWhiteSpace(parentMeta.Spec))
            {
                var tok = parentMeta.Spec.Split(' ')[0];
                if (tok.StartsWith("DN")) defDn = tok;
            }

            var dlg = ComponentParamsDialog.Prompt(
                "PIPE_GEN",
                "Đoạn Ống Tiêu Chuẩn (PIPE_GEN)",
                parentMeta != null ? $"Nối tiếp {parentMeta.Spec}" : "Chọn cỡ ống DN và chiều dài đoạn ống",
                ParamFieldSpec.Combo("dn", "Cỡ ống ASME SCH40", new[] { "DN25", "DN40", "DN50", "DN65", "DN80", "DN100", "DN150", "DN200" }, defDn),
                ParamFieldSpec.Num("len", "Chiều dài đoạn ống L", 1500.0),
                ParamFieldSpec.Check("is3d", "Tạo khối 3D Solid", true));
            if (dlg == null) return;

            string dn = dlg.GetString("dn", defDn);
            double len = dlg.GetDouble("len", 1500.0);
            bool is3d = dlg.GetBool("is3d", true);

            var startPt = parentMeta != null
                ? MechanicalMetadataService.GetAxisEndPoint(parentMeta)
                : default;

            if (parentMeta == null)
            {
                var ptPrompt = ed.GetPoint("\nChọn điểm đầu đoạn ống (Pick pipe start point): ");
                if (ptPrompt.Status != PromptStatus.OK) return;
                startPt = ptPrompt.Value;
                ucsPlace = true;
            }

            using (doc.LockDocument())
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                using var ucsScope = ucsPlace ? new UcsPlacementScope(doc.Database, ed) : null;
                var id = PipingEngine.GeneratePipeSegment(doc.Database, tr, dn, len, startPt, is3d);
                double od = PipingEngine.StandardPipes.TryGetValue(dn, out var spec) ? spec.OD : 114.3;
                ContextSnapHelper.AttachMeta(doc.Database, tr, id, "Pipe", $"{dn} SCH40", "Thép A106B / Inox",
                    startPt, Autodesk.AutoCAD.Geometry.Vector3d.XAxis, len, od, 0, "", parentMeta: parentMeta);
                ucsScope?.Apply(tr);
                tr.Commit();
                ed.WriteMessage($"\n[PIPE_GEN] Đã tạo đoạn ống {dn} SCH40 chiều dài {len:F0}mm.");
            }
            DrawingEventHub.NotifyManualChange("PIPE_GEN");
        }

        [CommandMethod("ELBOW_GEN")]
        public void ElbowGenCommand()
        {
            var doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var ed = doc.Editor;
            if (!DrawingUnitsGuard.Confirm(doc)) return;
            bool ucsPlace = false;

            var parentMeta = ContextSnapHelper.TryPickParent(ed, doc.Database, "\nChọn đoạn ống trước để nối co 90° (hoặc Enter để chọn điểm mới): ");
            string defDn = "DN100";
            if (parentMeta != null && !string.IsNullOrWhiteSpace(parentMeta.Spec))
            {
                var tok = parentMeta.Spec.Split(' ')[0];
                if (tok.StartsWith("DN")) defDn = tok;
            }

            var dlg = ComponentParamsDialog.Prompt(
                "ELBOW_GEN",
                "Co Hàn 90° (ELBOW_GEN)",
                parentMeta != null ? $"Nối tiếp {parentMeta.Spec}" : "Chọn cỡ ống DN cho cút/co hàn 90 độ",
                ParamFieldSpec.Combo("dn", "Cỡ ống ASME", new[] { "DN25", "DN40", "DN50", "DN65", "DN80", "DN100", "DN150", "DN200" }, defDn),
                ParamFieldSpec.Check("is3d", "Tạo khối 3D Solid", false));
            if (dlg == null) return;

            string dn = dlg.GetString("dn", defDn);
            bool is3d = dlg.GetBool("is3d", false);

            var cornerPt = parentMeta != null
                ? MechanicalMetadataService.GetAxisEndPoint(parentMeta)
                : default;

            if (parentMeta == null)
            {
                var ptPrompt = ed.GetPoint("\nChọn điểm góc co ống 90 độ (Pick 90 deg elbow point): ");
                if (ptPrompt.Status != PromptStatus.OK) return;
                cornerPt = ptPrompt.Value;
                ucsPlace = true;
            }

            using (doc.LockDocument())
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                using var ucsScope = ucsPlace ? new UcsPlacementScope(doc.Database, ed) : null;
                var id = PipingEngine.GenerateElbow90(doc.Database, tr, dn, cornerPt, is3d);
                double od = PipingEngine.StandardPipes.TryGetValue(dn, out var spec) ? spec.OD : 114.3;
                ContextSnapHelper.AttachMeta(doc.Database, tr, id, "PipeFitting", $"Co 90° {dn} R=1.5D", "Thép A234 WPB",
                    cornerPt, Autodesk.AutoCAD.Geometry.Vector3d.YAxis, od * 1.5, od, 0, "", parentMeta: parentMeta);
                ucsScope?.Apply(tr);
                tr.Commit();
                ed.WriteMessage($"\n[ELBOW_GEN] Đã tạo cút/co hàn 90 độ {dn} R=1.5D.");
            }
            DrawingEventHub.NotifyManualChange("ELBOW_GEN");
        }

        // HOLE_CHART đã chuyển sang ManufacturingDrawingCommands (gom lỗ theo đường kính).

        // AUTO_BALLOON đã chuyển sang DraftingCommands (số balloon lấy theo dòng BOM).

        [CommandMethod("WELD_SYMBOL")]
        public void WeldSymbolCommand()
        {
            var doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var ed = doc.Editor;

            var arrowPrompt = ed.GetPointWcs("\nChọn điểm mũi tên chỉ vào mối hàn (Pick weld joint): ");
            if (arrowPrompt.Status != PromptStatus.OK) return;

            var refPrompt = ed.GetPointWcs("\nChọn điểm bắt đầu đường chuẩn (Pick reference line start): ");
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

            var arcCircleFilter = new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "CIRCLE,ARC") });
            var selPrompt = ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\nChọn các đường tròn/cung tròn để vẽ đường tâm tự động: " }, arcCircleFilter);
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
