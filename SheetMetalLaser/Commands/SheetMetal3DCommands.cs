using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using AutoCAD.Shared.Events;
using AutoCAD.Shared.Persistence;
using AutoCAD.Shared.UI;
using AutoCAD.Shared.Utils;
using Cad.Geometry.Drafting;
using Cad.Geometry.SheetMetal;
using SheetMetalLaser.Core;

namespace SheetMetalLaser
{
    /// <summary>Tôn chấn thực tế: trải phẳng trực tiếp từ khối 3D, kiểm tra khả năng chấn trên máy.</summary>
    public class SheetMetal3DCommands
    {
        private static double _lastKFactor;           // 0 = DIN 6935
        private static double _lastSharpRadius;       // 0 = bằng chiều dày
        private static double _pressCapacityTons = 100, _pressLength = 3200, _dieOpening;

        // ============================================================
        // SHEET_UNFOLD3D — chi tiết chấn dựng 3D (đùn theo bề rộng) → phôi phẳng
        // ============================================================
        [CommandMethod("SHEET_UNFOLD3D", CommandFlags.UsePickSet)]
        public void SheetUnfold3D()
        {
            var document = Application.DocumentManager.MdiActiveDocument;
            if (document == null) return;
            var editor = document.Editor;
            var database = document.Database;

            var options = new PromptEntityOptions("\nChọn chi tiết tôn chấn 3D (khối đặc, đường chấn song song): ");
            options.SetRejectMessage("\nChỉ nhận khối 3D (3DSOLID).");
            options.AddAllowedClass(typeof(Solid3d), true);
            var pick = editor.GetEntity(options);
            if (pick.Status != PromptStatus.OK) return;

            List<LoopSegment> segments;
            double width, volume, sectionArea;
            string material;
            string partName;
            using (var readTransaction = database.TransactionManager.StartOpenCloseTransaction())
            {
                var solid = (Solid3d)readTransaction.GetObject(pick.ObjectId, OpenMode.ForRead);
                MechanicalMetadataService.TryReadPartMeta(readTransaction, pick.ObjectId, out var meta);
                var settings = ProjectSettingsService.Read(database);
                material = !string.IsNullOrWhiteSpace(meta?.Material) && meta!.Material != "Tiêu chuẩn" ? meta.Material : settings.SheetMaterial;
                partName = !string.IsNullOrWhiteSpace(meta?.PartNumber) ? meta!.PartNumber : "CT3D";
                try { volume = solid.MassProperties.Volume; }
                catch (Autodesk.AutoCAD.Runtime.Exception)
                {
                    editor.WriteMessage("\n[SHEET_UNFOLD3D] Không đọc được thể tích khối.");
                    return;
                }

                // Làm việc trong hệ UCS hiện hành: chi tiết nằm theo trục UCS (xoay UCS theo chi tiết nếu cần)
                using var localSolid = (Solid3d)solid.Clone();
                localSolid.TransformBy(editor.CurrentUserCoordinateSystem.Inverse());
                var bounds = localSolid.GeometricExtents;
                var center = bounds.MinPoint + (bounds.MaxPoint - bounds.MinPoint) * 0.5;

                (Vector3d Axis, double Extent, double Area, Region? Section)? best = null;
                foreach (var axis in new[] { Vector3d.XAxis, Vector3d.YAxis, Vector3d.ZAxis })
                {
                    double extent = Math.Abs((bounds.MaxPoint - bounds.MinPoint).DotProduct(axis));
                    Region? section = null;
                    try { section = localSolid.GetSection(new Plane(center, axis)); }
                    catch (Autodesk.AutoCAD.Runtime.Exception) { }
                    if (section == null) continue;
                    double area = section.Area;
                    double ratio = area * extent / volume;
                    if (ratio < 0.85 || ratio > 1.15 || (best != null && Math.Abs(ratio - 1) >= Math.Abs(best.Value.Area * best.Value.Extent / volume - 1)))
                    {
                        section.Dispose();
                        continue;
                    }
                    best?.Section?.Dispose();
                    best = (axis, extent, area, section);
                }
                if (best == null || best.Value.Section == null)
                {
                    editor.WriteMessage("\n[SHEET_UNFOLD3D] Khối không phải tấm chấn đùn theo một trục của UCS. Xoay UCS cho trục X/Y/Z dọc theo đường chấn rồi thử lại.");
                    return;
                }

                width = best.Value.Extent;
                sectionArea = best.Value.Area;
                var sectionPlane = new Plane(center, best.Value.Axis);
                segments = new List<LoopSegment>();
                var exploded = new DBObjectCollection();
                using (var region = best.Value.Section) region.Explode(exploded);
                var worldToPlane = Matrix3d.WorldToPlane(sectionPlane);
                bool unsupportedCurve = false;
                foreach (DBObject piece in exploded)
                {
                    switch (piece)
                    {
                        case Line line:
                        {
                            var start = line.StartPoint.TransformBy(worldToPlane);
                            var end = line.EndPoint.TransformBy(worldToPlane);
                            segments.Add(new LoopSegment(start.X, start.Y, end.X, end.Y));
                            break;
                        }
                        case Arc arc:
                        {
                            var start = arc.StartPoint.TransformBy(worldToPlane);
                            var end = arc.EndPoint.TransformBy(worldToPlane);
                            double sweep = arc.EndAngle - arc.StartAngle;
                            if (sweep < 0) sweep += 2 * Math.PI;
                            double orientation = arc.Normal.DotProduct(sectionPlane.Normal) >= 0 ? 1 : -1;
                            segments.Add(new LoopSegment(start.X, start.Y, end.X, end.Y, Math.Tan(sweep / 4) * orientation));
                            break;
                        }
                        default:
                            unsupportedCurve = true;
                            break;
                    }
                    piece.Dispose();
                }
                readTransaction.Commit();
                if (unsupportedCurve)
                {
                    editor.WriteMessage("\n[SHEET_UNFOLD3D] Mặt cắt có đường cong không phải cung tròn (spline/elip) — chưa hỗ trợ.");
                    return;
                }
            }

            var profile = SectionProfileExtractor.ExtractCenterline(segments);
            foreach (var warning in profile.Warnings) editor.WriteMessage($"\n   ! {warning}");
            if (!profile.Success) return;
            double thickness = Math.Round(profile.Thickness, 3);

            if (_lastSharpRadius <= 0) _lastSharpRadius = thickness;
            var radiusOptions = new PromptDoubleOptions($"\nChiều dày đo được t = {thickness:0.###} mm, bề rộng {width:0.#} mm. Bán kính trong cho góc nhọn <{_lastSharpRadius:0.###}>: ")
            {
                AllowNone = true, AllowNegative = false, AllowZero = true, DefaultValue = _lastSharpRadius, UseDefaultValue = true
            };
            var radiusAnswer = editor.GetDouble(radiusOptions);
            if (radiusAnswer.Status == PromptStatus.Cancel) return;
            if (radiusAnswer.Status == PromptStatus.OK) _lastSharpRadius = radiusAnswer.Value;
            var kOptions = new PromptDoubleOptions($"\nHệ số K (0.2–0.5) hoặc [DIN] <{(_lastKFactor > 0 ? _lastKFactor.ToString("0.###") : "DIN")}>: ") { AllowNone = true, AllowNegative = false, AllowZero = false };
            kOptions.Keywords.Add("DIN");
            var kAnswer = editor.GetDouble(kOptions);
            if (kAnswer.Status == PromptStatus.Cancel) return;
            if (kAnswer.Status == PromptStatus.Keyword) _lastKFactor = 0;
            else if (kAnswer.Status == PromptStatus.OK) _lastKFactor = Math.Clamp(kAnswer.Value, 0.15, 0.5);

            var unfold = MultiBendUnfoldCalculator.Unfold(new UnfoldInput
            {
                Vertices = profile.Centerline,
                Thickness = thickness,
                InnerRadius = _lastSharpRadius,
                Reference = DimensionReference.Centerline,
                KFactor = _lastKFactor > 0 ? _lastKFactor : null
            });
            editor.WriteMessage($"\n[SHEET_UNFOLD3D] Phôi phẳng {unfold.FlatLength:0.##} × {width:0.##} × t{thickness:0.##} ({material}), {unfold.BendCount} nhát chấn.");
            foreach (var bend in unfold.Bends)
                editor.WriteMessage($"\n   Chấn {bend.Index}: {bend.Direction} {Math.Abs(bend.AngleDeg):0.##}° R{bend.InnerRadius:0.##} K={bend.KFactor:0.###} | đường chấn cách đầu {bend.LinePosition:0.##} mm");
            foreach (var warning in unfold.Warnings) editor.WriteMessage($"\n   ! {warning}");
            if (volume < sectionArea * width * 0.98)
                editor.WriteMessage($"\n   ! Khối có lỗ/khoét (thể tích nhỏ hơn {100 - volume / (sectionArea * width) * 100:0.#}% so với tấm đặc) — phôi phẳng chỉ có biên ngoài, vẽ bổ sung lỗ trên phôi.");
            if (unfold.FlatLength <= 0) return;

            var press = PressBrakeChecker.Check(new PressBrakeCheckInput
            {
                Thickness = thickness, Material = material, InnerRadius = _lastSharpRadius, FlatFlanges = unfold.FlatFlanges,
                BendLines = unfold.Bends.Select(bend => new DimensionLine(bend.LinePosition, 0, bend.LinePosition, width)).ToList(),
                PressCapacityTons = _pressCapacityTons, PressMaximumLengthMillimeters = _pressLength
            });
            ReportPress(editor, press, "SHEET_UNFOLD3D");

            var placement = editor.GetPointWcs("\nĐiểm đặt phôi phẳng (góc dưới-trái) <Enter = không vẽ>: ");
            if (placement.Status != PromptStatus.OK) return;
            using (document.LockDocument())
            using (var transaction = database.TransactionManager.StartTransaction())
            {
                SheetMetalUnfolder.GenerateFlatPattern(database, transaction, unfold, width, thickness, material, placement.Value, partName, _lastKFactor <= 0);
                transaction.Commit();
            }
            DrawingEventHub.NotifyManualChange("SHEET_UNFOLD3D");
        }

        // ============================================================
        // BEND_CHECK — kiểm tra phôi phẳng trên máy chấn
        // ============================================================
        [CommandMethod("BEND_CHECK", CommandFlags.UsePickSet)]
        public void BendCheck()
        {
            var document = Application.DocumentManager.MdiActiveDocument;
            if (document == null) return;
            var editor = document.Editor;
            var database = document.Database;

            ObjectId[]? selectedIds = null;
            var implied = editor.SelectImplied();
            if (implied.Status == PromptStatus.OK && implied.Value != null && implied.Value.Count > 0) selectedIds = implied.Value.GetObjectIds();
            if (selectedIds == null)
            {
                var selection = editor.GetSelection(new PromptSelectionOptions { MessageForAdding = "\nChọn phôi phẳng (biên, lỗ, đường chấn): " });
                if (selection.Status != PromptStatus.OK) return;
                selectedIds = selection.Value.GetObjectIds();
            }

            var bendLines = new List<DimensionLine>();
            var holes = new List<DimensionHole>();
            double thickness = 0;
            string material = ProjectSettingsService.Read(database).SheetMaterial;
            Extents3d? outline = null;
            double outlineArea = 0;
            using (var readTransaction = database.TransactionManager.StartOpenCloseTransaction())
            {
                foreach (var entityId in selectedIds)
                {
                    if (readTransaction.GetObject(entityId, OpenMode.ForRead) is not Curve curve) continue;
                    if (ContourOptimizer.IsBendLayer(curve.Layer))
                    {
                        bendLines.Add(new DimensionLine(curve.StartPoint.X, curve.StartPoint.Y, curve.EndPoint.X, curve.EndPoint.Y));
                        continue;
                    }
                    if (curve is Circle circle)
                    {
                        holes.Add(new DimensionHole(circle.Center.X, circle.Center.Y, circle.Radius * 2));
                        continue;
                    }
                    if (!curve.Closed) continue;
                    try
                    {
                        var bounds = curve.GeometricExtents;
                        double area = (bounds.MaxPoint.X - bounds.MinPoint.X) * (bounds.MaxPoint.Y - bounds.MinPoint.Y);
                        if (area > outlineArea)
                        {
                            outlineArea = area;
                            outline = bounds;
                            if (MechanicalMetadataService.TryReadPartMeta(readTransaction, entityId, out var meta) && meta?.Category == "SheetPart")
                            {
                                thickness = meta.DiameterMm;
                                if (!string.IsNullOrWhiteSpace(meta.Material)) material = meta.Material;
                            }
                        }
                    }
                    catch (Autodesk.AutoCAD.Runtime.Exception) { }
                }
                readTransaction.Commit();
            }
            if (bendLines.Count == 0)
            {
                editor.WriteMessage("\n[BEND_CHECK] Không có đường chấn (layer chứa BEND/CHAN) trong vùng chọn.");
                return;
            }
            if (thickness <= 0) thickness = ProjectSettingsService.Read(database).SheetThicknessMillimeters;

            if (!AskDouble(editor, "\nChiều dày t", ref thickness, false)) return;
            if (_lastSharpRadius <= 0) _lastSharpRadius = thickness;
            if (!AskDouble(editor, "\nBán kính chấn trong R", ref _lastSharpRadius, true)) return;
            if (!AskDouble(editor, "\nKhuôn V (0 = tự chọn theo t)", ref _dieOpening, true)) return;
            if (!AskDouble(editor, "\nCông suất máy chấn (tấn)", ref _pressCapacityTons, false)) return;
            if (!AskDouble(editor, "\nChiều dài bàn chấn (mm)", ref _pressLength, false)) return;

            // Cánh phẳng ước lượng giữa các đường chấn song song (chấn 90°)
            var flanges = new List<double>();
            if (outline.HasValue && bendLines.All(line => Math.Abs(line.EndX - line.StartX) < 1e-6))
            {
                double bendAllowance = Math.PI / 2 * (_lastSharpRadius + MultiBendUnfoldCalculator.KFactorDin6935(_lastSharpRadius, thickness) * thickness);
                var positions = new List<double> { outline.Value.MinPoint.X };
                positions.AddRange(bendLines.Select(line => line.StartX).OrderBy(position => position));
                positions.Add(outline.Value.MaxPoint.X);
                for (int index = 0; index < positions.Count - 1; index++)
                {
                    int bendSides = (index > 0 ? 1 : 0) + (index < positions.Count - 2 ? 1 : 0);
                    flanges.Add(positions[index + 1] - positions[index] - bendSides * bendAllowance / 2);
                }
            }

            var result = PressBrakeChecker.Check(new PressBrakeCheckInput
            {
                Thickness = thickness, Material = material, InnerRadius = _lastSharpRadius, DieOpening = _dieOpening,
                BendLines = bendLines, Holes = holes, FlatFlanges = flanges,
                PressCapacityTons = _pressCapacityTons, PressMaximumLengthMillimeters = _pressLength
            });
            ReportPress(editor, result, "BEND_CHECK");
        }

        private static void ReportPress(Editor editor, PressBrakeCheckResult result, string source)
        {
            editor.WriteMessage($"\n[{source}] Máy chấn: khuôn V{result.DieOpening:0}, Rm {result.TensileStrengthMpa:0} MPa, R tự nhiên ≈ {result.NaturalInnerRadius:0.#}, " +
                                $"cánh tối thiểu {result.MinimumFlange:0.#} mm, lỗ cách đường chấn ≥ {result.MinimumHoleDistance:0.#} mm.");
            foreach (var bend in result.Bends)
                editor.WriteMessage($"\n   Đường chấn {bend.Index}: dài {bend.LengthMillimeters:0} mm → lực ≈ {bend.ForceTons:0.#} tấn");
            if (result.Passed) editor.WriteMessage("\n   ✓ Chấn được với máy đã khai báo.");
            foreach (var warning in result.Warnings)
            {
                editor.WriteMessage($"\n   ! {warning}");
                WarningCenter.Add(source, warning);
            }
        }

        private static bool AskDouble(Editor editor, string message, ref double value, bool allowZero)
        {
            var options = new PromptDoubleOptions($"{message} <{value:0.###}>: ")
            {
                AllowNone = true, AllowNegative = false, AllowZero = allowZero, DefaultValue = value, UseDefaultValue = true
            };
            var answer = editor.GetDouble(options);
            if (answer.Status == PromptStatus.OK) { value = answer.Value; return true; }
            return answer.Status == PromptStatus.None;
        }
    }
}
