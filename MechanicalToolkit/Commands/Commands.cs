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

        [CommandMethod("HOLE_GEN")]
        public void HoleGenCommand()
        {
            var doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var ed = doc.Editor;

            var parentMeta = ContextSnapHelper.TryPickParent(ed, doc.Database, "\nChọn tấm/khung cha cần khoan lỗ (hoặc Enter để bỏ qua): ");

            var dlg = ComponentParamsDialog.Prompt(
                "HOLE_GEN",
                "Tạo Lỗ Khoan Tham Số (HOLE_GEN)",
                parentMeta != null ? $"Bám theo: {parentMeta.Category} ({parentMeta.Spec})" : "Chọn kiểu lỗ và kích thước trước khi chọn tâm đặt",
                ParamFieldSpec.Combo("placeMode", "Cách đặt vị trí", new[] { "Chọn điểm thủ công (Snap)", "Quét chọn đối tượng có sẵn" }, "Chọn điểm thủ công (Snap)"),
                ParamFieldSpec.Combo("type", "Kiểu lỗ", new[] { "Standard Through", "Standard Blind", "Counterbore", "Countersink", "Tapped" }, "Counterbore"),
                ParamFieldSpec.Num("dia", "Đường kính d", parentMeta?.DiameterMm > 0 ? parentMeta.DiameterMm : 12.0),
                ParamFieldSpec.Num("depth", "Chiều sâu L", 25.0),
                ParamFieldSpec.Num("cbDia", "ĐK bậc D (Counterbore)", 20.0),
                ParamFieldSpec.Num("cbDepth", "Sâu bậc H", 10.0),
                ParamFieldSpec.Check("is3d", "Tạo khối 3D Solid", true));
            if (dlg == null) return;

            var holeType = dlg.GetString("type") switch
            {
                "Standard Through" => HoleType.StandardThrough,
                "Standard Blind" => HoleType.StandardBlind,
                "Countersink" => HoleType.Countersink,
                "Tapped" => HoleType.Tapped,
                _ => HoleType.Counterbore
            };

            var p = new HoleParameters
            {
                Type = holeType,
                Diameter = dlg.GetDouble("dia", 12.0),
                Depth = dlg.GetDouble("depth", 25.0),
                CboreDiameter = dlg.GetDouble("cbDia", 20.0),
                CboreDepth = dlg.GetDouble("cbDepth", 10.0),
                Is3D = dlg.GetBool("is3d", true)
            };

            bool bySelection = dlg.GetString("placeMode").StartsWith("Quét");
            if (bySelection)
            {
                var holeFilter = new SelectionFilter(new[]
                {
                    new TypedValue((int)DxfCode.LayerName, "MECH_FASTENER,MECH_GRID_NODE,STEEL_GUSSET,MECH_PLATE,STEEL_BOLT_HOLE,MECH_FLANGE,MECH_FOOT,MECH_CASTER")
                });
                var selRes = ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\nQuét chọn các bu lông / lỗ / điểm mốc cần tạo lỗ hàng loạt: " }, holeFilter);
                if (selRes.Status != PromptStatus.OK || selRes.Value == null) return;

                using (doc.LockDocument())
                using (var tr = doc.Database.TransactionManager.StartTransaction())
                {
                    var targets = ContextSnapHelper.ExtractTargetsFromSelection(tr, selRes.Value.GetObjectIds());
                    foreach (var (pt, targetMeta) in targets)
                    {
                        var id = HoleGenerator.GenerateHole(doc.Database, tr, p, pt);
                        ContextSnapHelper.AttachMeta(doc.Database, tr, id, "Hole", $"{p.Type} d={p.Diameter:F0}", "Gia công lỗ",
                            pt, Autodesk.AutoCAD.Geometry.Vector3d.ZAxis, p.Depth, p.Diameter, 0, targetMeta?.PartId ?? parentMeta?.PartId ?? "");
                    }
                    tr.Commit();
                    ed.WriteMessage($"\n[HOLE_GEN] Đã tạo {targets.Count} lỗ {p.Type} d={p.Diameter}mm.");
                }
            }
            else
            {
                var ptPrompt = ed.GetPoint("\nChọn tâm đặt lỗ (Pick hole center): ");
                if (ptPrompt.Status != PromptStatus.OK) return;

                using (doc.LockDocument())
                using (var tr = doc.Database.TransactionManager.StartTransaction())
                {
                    var id = HoleGenerator.GenerateHole(doc.Database, tr, p, ptPrompt.Value);
                    ContextSnapHelper.AttachMeta(doc.Database, tr, id, "Hole", $"{p.Type} d={p.Diameter:F0}", "Gia công lỗ",
                        ptPrompt.Value, Autodesk.AutoCAD.Geometry.Vector3d.ZAxis, p.Depth, p.Diameter, 0, parentMeta?.PartId ?? "");
                    tr.Commit();
                    ed.WriteMessage($"\n[HOLE_GEN] Đã tạo lỗ {p.Type} d={p.Diameter}mm.");
                }
            }
            DrawingEventHub.NotifyManualChange("HOLE_GEN");
        }

        [CommandMethod("BOLT_GEN")]
        public void BoltGenCommand()
        {
            var doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var ed = doc.Editor;

            var parentMeta = ContextSnapHelper.TryPickParent(ed, doc.Database, "\nChọn khung/bản mã/lỗ cha (hoặc Enter để bỏ qua): ");
            string defaultSize = parentMeta?.SectionSizeMm switch
            {
                >= 38 => "M8",
                >= 28 => "M6",
                _ => "M12"
            };

            var dlg = ComponentParamsDialog.Prompt(
                "BOLT_GEN",
                "Lắp Cụm Bu Lông (BOLT_GEN)",
                parentMeta != null ? $"Bám theo: {parentMeta.Category} ({parentMeta.Spec})" : "Chọn kiểu đầu, quy cách M và chiều dài bu lông",
                ParamFieldSpec.Combo("placeMode", "Cách đặt vị trí", new[] { "Chọn điểm thủ công (Snap)", "Quét chọn lỗ / đối tượng có sẵn" }, "Chọn điểm thủ công (Snap)"),
                ParamFieldSpec.Combo("type", "Kiểu bu lông", new[] { "HexBolt (DIN 933)", "SocketHead (DIN 912)", "StudBolt" }, "HexBolt (DIN 933)"),
                ParamFieldSpec.Combo("size", "Cỡ ren", new[] { "M6", "M8", "M10", "M12", "M16", "M20", "M24" }, defaultSize),
                ParamFieldSpec.Num("len", "Chiều dài L", 50.0),
                ParamFieldSpec.Check("nut", "Kèm đai ốc (DIN 934)", true),
                ParamFieldSpec.Check("washer", "Kèm vòng đệm (DIN 125)", true),
                ParamFieldSpec.Check("is3d", "Tạo khối 3D Solid", true));
            if (dlg == null) return;

            string sz = dlg.GetString("size", "M12");
            double dia = double.TryParse(sz.TrimStart('M', 'm'), out double d) ? d : 12.0;
            var boltType = dlg.GetString("type") switch
            {
                string s when s.Contains("Socket") => BoltType.SocketHeadCap,
                string s when s.Contains("Stud") => BoltType.StudBolt,
                _ => BoltType.HexBolt
            };

            var p = new BoltParameters
            {
                Type = boltType,
                SizeName = sz,
                NominalDiameter = dia,
                Length = dlg.GetDouble("len", 50.0),
                IncludeNut = dlg.GetBool("nut", true),
                IncludeWasher = dlg.GetBool("washer", true),
                Is3D = dlg.GetBool("is3d", true)
            };

            bool bySelection = dlg.GetString("placeMode").StartsWith("Quét");
            if (bySelection)
            {
                var boltFilter = new SelectionFilter(new[]
                {
                    new TypedValue((int)DxfCode.LayerName, "MECH_HOLE,STEEL_BOLT_HOLE,MECH_FOOT,STEEL_GUSSET,MECH_PLATE,MECH_FLANGE,MECH_GRID_NODE,MECH_FRAME")
                });
                var selRes = ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\nQuét chọn các lỗ / chân đế / bản mã cần lắp bu lông hàng loạt: " }, boltFilter);
                if (selRes.Status != PromptStatus.OK || selRes.Value == null) return;

                using (doc.LockDocument())
                using (var tr = doc.Database.TransactionManager.StartTransaction())
                {
                    var targets = ContextSnapHelper.ExtractTargetsFromSelection(tr, selRes.Value.GetObjectIds());
                    foreach (var (pt, targetMeta) in targets)
                    {
                        var id = FastenerGenerator.GenerateBoltAssembly(doc.Database, tr, p, pt);
                        ContextSnapHelper.AttachMeta(doc.Database, tr, id, "Fastener", $"{sz}x{p.Length:F0}", "Thép 8.8 / Inox 304",
                            pt, Autodesk.AutoCAD.Geometry.Vector3d.ZAxis, p.Length, p.NominalDiameter, 0, targetMeta?.PartId ?? parentMeta?.PartId ?? "");
                    }
                    tr.Commit();
                    ed.WriteMessage($"\n[BOLT_GEN] Đã chèn {targets.Count} cụm bu lông {sz}x{p.Length:F0}mm.");
                }
            }
            else
            {
                var ptPrompt = ed.GetPoint("\nChọn điểm đặt bu lông (Pick bolt insertion point): ");
                if (ptPrompt.Status != PromptStatus.OK) return;

                using (doc.LockDocument())
                using (var tr = doc.Database.TransactionManager.StartTransaction())
                {
                    var id = FastenerGenerator.GenerateBoltAssembly(doc.Database, tr, p, ptPrompt.Value);
                    ContextSnapHelper.AttachMeta(doc.Database, tr, id, "Fastener", $"{sz}x{p.Length:F0}", "Thép 8.8 / Inox 304",
                        ptPrompt.Value, Autodesk.AutoCAD.Geometry.Vector3d.ZAxis, p.Length, p.NominalDiameter, 0, parentMeta?.PartId ?? "");
                    tr.Commit();
                    ed.WriteMessage($"\n[BOLT_GEN] Đã chèn bu lông {sz}x{p.Length:F0}mm.");
                }
            }
            DrawingEventHub.NotifyManualChange("BOLT_GEN");
        }

        [CommandMethod("FLANGE_GEN")]
        public void FlangeGenCommand()
        {
            var doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var ed = doc.Editor;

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
                var ids = FlangePatternEngine.GenerateFlangeWithHoles(doc.Database, tr, p, insertPt);
                var axisDir = parentMeta != null ? MechanicalMetadataService.GetAxisDir(parentMeta) : Autodesk.AutoCAD.Geometry.Vector3d.ZAxis;
                ContextSnapHelper.AttachMetaToList(doc.Database, tr, ids, "Flange", $"OD{p.OuterDiameter:F0}/ID{p.InnerDiameter:F0} PCD{p.PCD:F0}", "Thép SS400 / A105",
                    insertPt, axisDir, p.Thickness, p.InnerDiameter, 0, parentMeta?.PartId ?? "");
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

            var ptPrompt = ed.GetPoint("\nChọn điểm đầu trục bậc (Pick shaft starting point): ");
            if (ptPrompt.Status != PromptStatus.OK) return;

            bool is3d = dlg.GetBool("is3d", true);
            using (doc.LockDocument())
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                var id = ShaftGenerator.GenerateShaft(doc.Database, tr, segs, ptPrompt.Value, is3d);
                double totalLen = segs.Sum(s => s.Length);
                double maxDia = segs.Max(s => s.Diameter);
                ContextSnapHelper.AttachMeta(doc.Database, tr, id, "Shaft", dlg.GetString("cfg"), "Thép 45# / C45",
                    ptPrompt.Value, Autodesk.AutoCAD.Geometry.Vector3d.XAxis, totalLen, maxDia);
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

            var ptPrompt = ed.GetPoint("\nChọn điểm đặt dầm thép (Pick steel beam origin): ");
            if (ptPrompt.Status != PromptStatus.OK) return;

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
                var id = StructuralSteelEngine.GenerateSteelBeam(doc.Database, tr, p, ptPrompt.Value);
                ContextSnapHelper.AttachMeta(doc.Database, tr, id, "FrameMember", p.StandardName, "Thép SS400",
                    ptPrompt.Value, Autodesk.AutoCAD.Geometry.Vector3d.ZAxis, p.Length, 0, Math.Max(p.Height, p.Width));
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

            var parentMeta = ContextSnapHelper.TryPickParent(ed, doc.Database, "\nChọn dầm/cột cha cần gắn bản mã (hoặc Enter để bỏ qua): ");

            var dlg = ComponentParamsDialog.Prompt(
                "GUSSET_PLATE",
                "Bản Mã Liên Kết (GUSSET_PLATE)",
                parentMeta != null ? $"Bám theo: {parentMeta.Spec}" : "Nhập kích thước bản mã và số lỗ bu lông",
                ParamFieldSpec.Num("w", "Chiều rộng W", 300.0),
                ParamFieldSpec.Num("h", "Chiều cao H", 250.0),
                ParamFieldSpec.Num("t", "Độ dày t", 16.0),
                ParamFieldSpec.Num("rows", "Số hàng lỗ", 3.0, "lỗ"),
                ParamFieldSpec.Num("cols", "Số cột lỗ", 2.0, "lỗ"),
                ParamFieldSpec.Num("hole", "ĐK lỗ bu lông", 18.0),
                ParamFieldSpec.Check("is3d", "Tạo khối 3D Solid", true));
            if (dlg == null) return;

            var ptPrompt = ed.GetPoint("\nChọn góc đặt bản mã liên kết (Pick gusset plate origin): ");
            if (ptPrompt.Status != PromptStatus.OK) return;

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
            using (doc.LockDocument())
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                var id = StructuralSteelEngine.GenerateGussetPlate(doc.Database, tr, p, ptPrompt.Value);
                ContextSnapHelper.AttachMeta(doc.Database, tr, id, "Plate", $"Bản mã {p.Width:F0}x{p.Height:F0}xt{p.Thickness:F0}", "Thép SS400",
                    ptPrompt.Value, Autodesk.AutoCAD.Geometry.Vector3d.ZAxis, p.Thickness, 0, p.Width, parentMeta?.PartId ?? "");
                tr.Commit();
                ed.WriteMessage($"\n[GUSSET_PLATE] Đã tạo bản mã liên kết {p.Width}x{p.Height}xt={p.Thickness}mm.");
            }
            DrawingEventHub.NotifyManualChange("GUSSET_PLATE");
        }

        [CommandMethod("PIPE_GEN")]
        public void PipeGenCommand()
        {
            var doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var ed = doc.Editor;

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
            }

            using (doc.LockDocument())
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                var id = PipingEngine.GeneratePipeSegment(doc.Database, tr, dn, len, startPt, is3d);
                double od = PipingEngine.StandardPipes.TryGetValue(dn, out var spec) ? spec.OD : 114.3;
                ContextSnapHelper.AttachMeta(doc.Database, tr, id, "Pipe", $"{dn} SCH40", "Thép A106B / Inox",
                    startPt, Autodesk.AutoCAD.Geometry.Vector3d.XAxis, len, od, 0, parentMeta?.PartId ?? "");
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
            }

            using (doc.LockDocument())
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                var id = PipingEngine.GenerateElbow90(doc.Database, tr, dn, cornerPt, is3d);
                double od = PipingEngine.StandardPipes.TryGetValue(dn, out var spec) ? spec.OD : 114.3;
                ContextSnapHelper.AttachMeta(doc.Database, tr, id, "PipeFitting", $"Co 90° {dn} R=1.5D", "Thép A234 WPB",
                    cornerPt, Autodesk.AutoCAD.Geometry.Vector3d.YAxis, od * 1.5, od, 0, parentMeta?.PartId ?? "");
                tr.Commit();
                ed.WriteMessage($"\n[ELBOW_GEN] Đã tạo cút/co hàn 90 độ {dn} R=1.5D.");
            }
            DrawingEventHub.NotifyManualChange("ELBOW_GEN");
        }

        [CommandMethod("HOLE_CHART")]
        public void HoleChartCommand()
        {
            var doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var ed = doc.Editor;

            var originPrompt = ed.GetPoint("\nChọn điểm mốc tọa độ gốc (0,0) cho Bảng Lỗ (Pick Datum Origin): ");
            if (originPrompt.Status != PromptStatus.OK) return;

            var circleFilter = new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "CIRCLE") });
            var selPrompt = ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\nChọn các đường tròn lỗ cần lập bảng thống kê tọa độ: " }, circleFilter);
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
