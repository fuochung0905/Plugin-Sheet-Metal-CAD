using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using AutoCAD.Shared.Extensions;
using AutoCAD.Shared.Persistence;
using AutoCAD.Shared.Utils;
using Cad.Contracts.Common;
using Cad.Geometry.Mechanical;

namespace MechanicalToolkit.Core
{
    public sealed class HoleCutResult
    {
        public ObjectId MarkerId { get; init; }
        public double GripMm { get; init; }
        public int SolidsCut { get; init; }
        public List<string> Warnings { get; } = new();
    }

    /// <summary>
    /// Khoét lỗ thật vào Solid3d + đặt đường tròn đánh dấu mang metadata (cỡ ren, hướng, chiều dày kẹp);
    /// dựng cụm bu lông/vòng đệm/đai ốc lục giác theo DIN từ <see cref="FastenerStack"/>.
    /// Quy ước trục: <c>axisOut</c> hướng RA khỏi mặt vào (phía đầu bu lông); vật liệu nằm phía −axisOut.
    /// </summary>
    public static class HoleBoltEngine
    {
        public const string HoleLayer = "MECH_HOLE";
        /// <summary>Đường tròn bậc (không phải dấu lỗ) — BOLT_GEN bỏ qua layer này.</summary>
        public const string CounterboreLayer = "MECH_HOLE_CB";
        public const string FastenerLayer = "MECH_FASTENER";
        private const double Overcut = 0.5; // nhô dụng cụ cắt ra ngoài mặt vào để boolean ổn định

        // ------------------------------------------------------------------ LỖ
        /// <param name="targets">Các Solid3d bị khoan (có thể chồng nhiều tấm). Rỗng = chỉ đặt dấu lỗ 2D.</param>
        /// <param name="depthMm">0 = khoan xuyên suốt các tấm đã chọn.</param>
        public static HoleCutResult CutHole(
            Database db, Transaction tr, IReadOnlyList<ObjectId> targets,
            Point3d entry, Vector3d axisOut, HoleSpec spec, double depthMm, string holeLabel)
        {
            LayerHelper.EnsureLayer(db, tr, HoleLayer, 4);
            var axis = axisOut.Length > 1e-9 ? axisOut.GetNormal() : Vector3d.ZAxis;
            var frame = AxisFrame(entry, axis);
            double r = spec.DrillDiameter / 2.0;

            // Chiều dài dụng cụ khoan xuyên: đủ vượt toàn bộ các tấm
            double through = 10.0;
            foreach (var id in targets)
            {
                if (tr.GetObject(id, OpenMode.ForRead) is Entity e)
                {
                    try { through = Math.Max(through, (e.GeometricExtents.MaxPoint - e.GeometricExtents.MinPoint).Length * 2.0 + 10.0); }
                    catch { }
                }
            }
            double toolLen = depthMm > 0 ? depthMm : through;

            var warnings = new List<string>();
            double grip = 0;
            int cut = 0;
            MechanicalPartMeta? parentMeta = null;

            foreach (var id in targets)
            {
                if (tr.GetObject(id, OpenMode.ForRead) is not Solid3d target) continue;
                parentMeta ??= MechanicalMetadataService.TryReadPartMeta(tr, id, out var pm) ? pm : null;

                // 1) Đo chiều dày vật liệu dọc trục lỗ: V(trụ ∩ tấm) / (π r²)
                try
                {
                    using var probe = MakeCylinderAlongAxis(r, -toolLen, Overcut, frame);
                    using var copy = (Solid3d)target.Clone();
                    probe.BooleanOperation(BooleanOperationType.BoolIntersect, copy);
                    double vol = probe.IsNull ? 0 : SafeVolume(probe);
                    if (vol > 1e-6)
                    {
                        grip += vol / (Math.PI * r * r);
                    }
                    else
                    {
                        warnings.Add($"Tâm lỗ không nằm trên khối {id.Handle} theo hướng khoan — bỏ qua khối này.");
                        continue;
                    }
                }
                catch (Exception ex)
                {
                    warnings.Add($"Không đo được chiều dày khối {id.Handle}: {ex.Message}");
                }

                // 2) Khoét lỗ (+ bậc nếu có)
                try
                {
                    target.UpgradeOpen();
                    var tool = MakeCylinderAlongAxis(r, -toolLen, Overcut, frame);
                    if (spec.Kind == HoleKind.Counterbore && spec.CounterboreDiameter > spec.DrillDiameter && cut == 0)
                    {
                        using var cb = MakeCylinderAlongAxis(spec.CounterboreDiameter / 2.0, -spec.CounterboreDepth, Overcut, frame);
                        tool.BooleanOperation(BooleanOperationType.BoolUnite, cb);
                    }
                    target.BooleanOperation(BooleanOperationType.BoolSubtract, tool);
                    tool.Dispose();
                    cut++;
                }
                catch (Exception ex)
                {
                    warnings.Add($"Khoét lỗ vào khối {id.Handle} thất bại: {ex.Message}");
                }
            }

            if (depthMm > 0) grip = Math.Min(grip > 0 ? grip : depthMm, depthMm);
            double seat = spec.Kind == HoleKind.Counterbore ? spec.CounterboreDepth : 0.0;
            double clampGrip = Math.Max(0, grip - seat);

            // 3) Đường tròn đánh dấu tại mặt vào, pháp tuyến = hướng ra
            var marker = new Circle(entry, axis, r) { Layer = HoleLayer };
            var markerId = db.AppendToModelSpace(tr, marker);
            if (spec.Kind == HoleKind.Counterbore)
            {
                LayerHelper.EnsureLayer(db, tr, CounterboreLayer, 8);
                db.AppendToModelSpace(tr, new Circle(entry, axis, spec.CounterboreDiameter / 2.0) { Layer = CounterboreLayer });
            }

            var meta = MechanicalMetadataService.CreateMeta("Hole", holeLabel, "-", parentMeta,
                module: MechModule.MechPart, role: PartRole.Feature,
                standard: spec.Kind == HoleKind.Tapped ? "Ren hệ mét ISO 261" : spec.Kind == HoleKind.Counterbore ? "DIN 974" : "ISO 273");
            meta.DiameterMm = spec.DrillDiameter;
            meta.LengthMm = clampGrip;         // chiều dày kẹp dùng cho BOLT_GEN
            meta.StationMm = seat;             // đầu bu lông ngồi sâu dưới mặt vào (lỗ bậc)
            meta.SectionSizeMm = spec.Thread.Size;
            SetAxis(meta, entry, axis);
            MechanicalMetadataService.WritePartMeta(db, tr, markerId, meta);

            var res = new HoleCutResult { MarkerId = markerId, GripMm = Math.Round(clampGrip, 2), SolidsCut = cut };
            res.Warnings.AddRange(warnings);
            return res;
        }

        // ------------------------------------------------------------------ BU LÔNG
        /// <summary>Dựng cụm bu lông. Trả về ObjectId từng chi tiết (bu lông, vòng đệm, đai ốc).</summary>
        public static List<ObjectId> InsertStack(
            Database db, Transaction tr, FastenerStack stack, Point3d entry, Vector3d axisOut, MechanicalPartMeta? holeMeta)
        {
            LayerHelper.EnsureLayer(db, tr, FastenerLayer, 7);
            var axis = axisOut.Length > 1e-9 ? axisOut.GetNormal() : Vector3d.ZAxis;
            var frame = AxisFrame(entry, axis);
            var ids = new List<ObjectId>();
            MechanicalPartMeta? boltMeta = null;

            // Bu lông trước để làm cha cho vòng đệm/đai ốc
            foreach (var c in stack.Components.OrderBy(c => c.Kind == FastenerKind.Bolt ? 0 : 1))
            {
                Solid3d? solid = c.Kind switch
                {
                    FastenerKind.Bolt => BuildBolt(c),
                    FastenerKind.Nut => BuildNut(c),
                    _ => BuildWasher(c)
                };
                if (solid == null) continue;
                solid.TransformBy(frame);
                solid.Layer = FastenerLayer;
                var id = db.AppendToModelSpace(tr, solid);

                var parent = c.Kind == FastenerKind.Bolt ? holeMeta : boltMeta;
                var meta = MechanicalMetadataService.CreateMeta("Fastener", c.Spec, c.Material, parent,
                    module: MechModule.MechPart, role: PartRole.Fastener, standard: c.Standard);
                meta.DiameterMm = stack.Thread.Size;
                meta.LengthMm = c.Kind == FastenerKind.Bolt ? c.ShankLength : c.TEnd - c.TStart;
                meta.UnitMassKg = c.MassKg;
                meta.StationMm = c.TStart;
                SetAxis(meta, entry, axis);
                MechanicalMetadataService.WritePartMeta(db, tr, id, meta);
                if (c.Kind == FastenerKind.Bolt) boltMeta = meta;
                ids.Add(id);
            }
            return ids;
        }

        private static Solid3d? BuildBolt(FastenerComponent c)
        {
            double headStart = c.TEnd - c.HeadHeight;
            Solid3d head;
            if (c.HexAcrossFlats > 0)
            {
                head = HexPrism(c.HexAcrossFlats, c.HeadHeight, headStart);
            }
            else
            {
                head = Cylinder(c.OuterDiameter / 2, headStart, c.TEnd);
                // lục giác chìm (sâu ~0.6k)
                double s = Math.Max(1.0, c.OuterDiameter * 0.45);
                using var socket = HexPrism(s, c.HeadHeight * 0.6 + 0.1, c.TEnd - c.HeadHeight * 0.6);
                TryBool(head, socket, BooleanOperationType.BoolSubtract);
            }
            using var shank = Cylinder(c.ShankDiameter / 2, c.TStart, headStart + 0.01);
            TryBool(head, shank, BooleanOperationType.BoolUnite);
            return head;
        }

        private static Solid3d? BuildNut(FastenerComponent c)
        {
            var nut = HexPrism(c.HexAcrossFlats, c.TEnd - c.TStart, c.TStart);
            using var hole = Cylinder(c.InnerDiameter / 2, c.TStart - 1, c.TEnd + 1);
            TryBool(nut, hole, BooleanOperationType.BoolSubtract);
            return nut;
        }

        private static Solid3d? BuildWasher(FastenerComponent c)
        {
            var w = Cylinder(c.OuterDiameter / 2, c.TStart, c.TEnd);
            using var hole = Cylinder(c.InnerDiameter / 2, c.TStart - 1, c.TEnd + 1);
            TryBool(w, hole, BooleanOperationType.BoolSubtract);
            return w;
        }

        // ------------------------------------------------------------------ HÌNH HỌC CƠ BẢN (hệ trục cục bộ: trục lỗ = Z)
        /// <summary>Trụ bán kính r từ z0 đến z1 trên trục Z cục bộ.</summary>
        private static Solid3d Cylinder(double r, double z0, double z1)
        {
            double h = Math.Max(0.01, Math.Abs(z1 - z0));
            var s = new Solid3d();
            s.CreateFrustum(h, r, r, r);
            s.TransformBy(Matrix3d.Displacement(new Vector3d(0, 0, (z0 + z1) / 2)));
            return s;
        }

        /// <summary>Lăng trụ lục giác (s = khoảng cách 2 cạnh song song), đáy tại z0, cao h theo +Z.</summary>
        private static Solid3d HexPrism(double s, double h, double z0)
        {
            double R = s / Math.Sqrt(3); // bán kính ngoại tiếp
            using var pl = new Polyline();
            for (int i = 0; i < 6; i++)
            {
                double a = Math.PI / 6 + i * Math.PI / 3;
                pl.AddVertexAt(i, new Point2d(R * Math.Cos(a), R * Math.Sin(a)), 0, 0, 0);
            }
            pl.Closed = true;
            var solid = CadSolidPrimitives.ExtrudePolyline(pl, Math.Max(0.01, h)) ?? Cylinder(s / 2, 0, h);
            solid.TransformBy(Matrix3d.Displacement(new Vector3d(0, 0, z0)));
            return solid;
        }

        /// <summary>Trụ dụng cụ khoan: từ t = zIn (âm, trong vật liệu) đến t = zOut (dương, nhô ra), đã chuyển sang toạ độ thế giới.</summary>
        private static Solid3d MakeCylinderAlongAxis(double r, double zIn, double zOut, Matrix3d frame)
        {
            var s = Cylinder(r, zIn, zOut);
            s.TransformBy(frame);
            return s;
        }

        public static Matrix3d AxisFrame(Point3d origin, Vector3d axis)
        {
            var z = axis.GetNormal();
            var x = z.GetPerpendicularVector().GetNormal();
            var y = z.CrossProduct(x).GetNormal();
            return Matrix3d.AlignCoordinateSystem(
                Point3d.Origin, Vector3d.XAxis, Vector3d.YAxis, Vector3d.ZAxis,
                origin, x, y, z);
        }

        private static void TryBool(Solid3d target, Solid3d tool, BooleanOperationType op)
        {
            try { target.BooleanOperation(op, tool); }
            catch { /* giữ hình đơn giản nếu boolean lỗi */ }
        }

        private static double SafeVolume(Solid3d s)
        {
            try { return s.MassProperties.Volume; }
            catch { return 0; }
        }

        private static void SetAxis(MechanicalPartMeta m, Point3d o, Vector3d d)
        {
            m.AxisOriginX = o.X; m.AxisOriginY = o.Y; m.AxisOriginZ = o.Z;
            m.AxisDirX = d.X; m.AxisDirY = d.Y; m.AxisDirZ = d.Z;
        }
    }
}
