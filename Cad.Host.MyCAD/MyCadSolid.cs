using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace Cad.Host.MyCAD
{
    internal static class MyCadConvert
    {
        public static double[] ToArr(Point3 p) => new[] { p.X, p.Y, p.Z };
        public static double[] ToArr(Vector3 v) => new[] { v.X, v.Y, v.Z };

        public static Point3 ToPoint3(JsonElement el) =>
            new(el[0].GetDouble(), el[1].GetDouble(), el[2].GetDouble());

        public static Vector3 ToVector3(JsonElement el) =>
            new(el[0].GetDouble(), el[1].GetDouble(), el[2].GetDouble());

        public static Extents3 ToExtents3(JsonElement el) =>
            new(ToPoint3(el.GetProperty("Min")), ToPoint3(el.GetProperty("Max")));

        public static Matrix4 ToMatrix4(JsonElement el)
        {
            var arr = new double[16];
            for (int i = 0; i < 16; i++) arr[i] = el[i].GetDouble();
            return new Matrix4(arr);
        }

        public static object SerializeLoop(ProfileLoop loop) => new
        {
            PlaneOrigin = ToArr(loop.PlaneOrigin),
            PlaneXAxis = ToArr(loop.PlaneXAxis),
            PlaneNormal = ToArr(loop.PlaneNormal),
            IsCircle = loop.IsCircle,
            CircleCenter = new[] { 0.0, 0.0 },
            CircleRadius = loop.CircleRadius,
            Vertices = loop.Vertices.Select(v => new { v.X, v.Y, v.Bulge }).ToArray()
        };

        public static object? SerializeStyle(EntityStyle? style) => style == null ? null : new
        {
            style.Layer,
            style.ColorIndex,
            style.Linetype,
            style.LineWeight,
            style.TransparencyPercent
        };

        public static EntityInfo ToEntityInfo(JsonElement el)
        {
            var id = el.TryGetProperty("Id", out var idEl) && idEl.GetInt64() > 0
                ? new CadEntityId(idEl.GetInt64(), el.TryGetProperty("Handle", out var hEl) ? hEl.GetInt64() : 0)
                : CadEntityId.Null;

            var kindStr = el.TryGetProperty("Kind", out var kEl) ? kEl.GetString() : "Unknown";
            if (!Enum.TryParse<CadEntityKind>(kindStr, out var kind)) kind = CadEntityKind.Other;

            var verts = new List<PolylineVertex>();
            if (el.TryGetProperty("Vertices", out var vArr) && vArr.ValueKind == JsonValueKind.Array)
            {
                foreach (var v in vArr.EnumerateArray())
                    verts.Add(new PolylineVertex(v.GetProperty("X").GetDouble(), v.GetProperty("Y").GetDouble(), v.GetProperty("Bulge").GetDouble()));
            }

            var pts = new List<Point3>();
            if (el.TryGetProperty("Points", out var pArr) && pArr.ValueKind == JsonValueKind.Array)
            {
                foreach (var pt in pArr.EnumerateArray())
                    pts.Add(ToPoint3(pt));
            }

            Extents3? bounds = null;
            if (el.TryGetProperty("Bounds", out var bEl) && bEl.ValueKind == JsonValueKind.Object)
                bounds = ToExtents3(bEl);

            return new EntityInfo
            {
                Id = id,
                Kind = kind,
                NativeTypeName = el.TryGetProperty("NativeTypeName", out var nt) ? nt.GetString() ?? "" : "",
                Layer = el.TryGetProperty("Layer", out var lyr) ? lyr.GetString() ?? "" : "",
                ColorIndex = el.TryGetProperty("ColorIndex", out var ci) ? ci.GetInt32() : 256,
                Linetype = el.TryGetProperty("Linetype", out var lt) ? lt.GetString() ?? "" : "",
                Bounds = bounds,
                IsErased = el.TryGetProperty("IsErased", out var er) && er.GetBoolean(),
                IsCurve = el.TryGetProperty("IsCurve", out var ic) && ic.GetBoolean(),
                IsClosed = el.TryGetProperty("IsClosed", out var cl) && cl.GetBoolean(),
                StartPoint = el.TryGetProperty("StartPoint", out var sp) ? ToPoint3(sp) : Point3.Origin,
                EndPoint = el.TryGetProperty("EndPoint", out var ep) ? ToPoint3(ep) : Point3.Origin,
                Length = el.TryGetProperty("Length", out var len) ? len.GetDouble() : 0.0,
                Center = el.TryGetProperty("Center", out var ce) ? ToPoint3(ce) : Point3.Origin,
                Radius = el.TryGetProperty("Radius", out var ra) ? ra.GetDouble() : 0.0,
                Normal = el.TryGetProperty("Normal", out var nr) ? ToVector3(nr) : Vector3.ZAxis,
                StartAngle = el.TryGetProperty("StartAngle", out var sa) ? sa.GetDouble() : 0.0,
                EndAngle = el.TryGetProperty("EndAngle", out var ea) ? ea.GetDouble() : 0.0,
                Vertices = verts,
                Elevation = el.TryGetProperty("Elevation", out var ev) ? ev.GetDouble() : 0.0,
                Points = pts,
                Text = el.TryGetProperty("Text", out var tx) ? tx.GetString() ?? "" : "",
                TextHeight = el.TryGetProperty("TextHeight", out var th) ? th.GetDouble() : 0.0,
                Position = el.TryGetProperty("Position", out var po) ? ToPoint3(po) : Point3.Origin,
                BlockName = el.TryGetProperty("BlockName", out var bn) ? bn.GetString() ?? "" : "",
                BlockTransform = el.TryGetProperty("BlockTransform", out var bt) ? ToMatrix4(bt) : Matrix4.Identity,
                TableTitle = el.TryGetProperty("TableTitle", out var tt) ? tt.GetString() ?? "" : "",
            };
        }
    }

    internal sealed class MyCadSolid : ICadSolid
    {
        private readonly MyCadRpcClient _rpc;
        internal string SolidId { get; private set; }
        private bool _disposed;

        public MyCadSolid(MyCadRpcClient rpc, string solidId, bool isInDrawing = false, CadEntityId id = default)
        {
            _rpc = rpc;
            SolidId = solidId;
            IsInDrawing = isInDrawing;
            Id = id;
        }

        public bool IsInDrawing { get; }
        public CadEntityId Id { get; }

        private JsonElement Props() => _rpc.Call("solids.getProps", new { solidId = SolidId });

        public bool IsEmpty => Props().GetProperty("IsEmpty").GetBoolean();
        public double Volume => Props().GetProperty("Volume").GetDouble();
        public Point3 Centroid => MyCadConvert.ToPoint3(Props().GetProperty("Centroid"));
        public Extents3 Bounds => MyCadConvert.ToExtents3(Props().GetProperty("Bounds"));

        public void Transform(Matrix4 transform) =>
            _rpc.Call("solids.transform", new { solidId = SolidId, transform = transform.ToArray() });

        public void Unite(ICadSolid tool)
        {
            if (tool is not MyCadSolid other) throw new ArgumentException("Tool must be a MyCadSolid.", nameof(tool));
            _rpc.Call("solids.unite", new { solidId = SolidId, toolId = other.SolidId });
        }

        public void Subtract(ICadSolid tool)
        {
            if (tool is not MyCadSolid other) throw new ArgumentException("Tool must be a MyCadSolid.", nameof(tool));
            _rpc.Call("solids.subtract", new { solidId = SolidId, toolId = other.SolidId });
        }

        public void Intersect(ICadSolid tool)
        {
            if (tool is not MyCadSolid other) throw new ArgumentException("Tool must be a MyCadSolid.", nameof(tool));
            _rpc.Call("solids.intersect", new { solidId = SolidId, toolId = other.SolidId });
        }

        public ICadSolid Clone()
        {
            var newId = _rpc.Call("solids.clone", new { solidId = SolidId }).GetString()!;
            return new MyCadSolid(_rpc, newId);
        }

        public ICadSolid? Slice(Plane3 plane, bool returnOtherHalf)
        {
            var res = _rpc.Call("solids.slice", new
            {
                solidId = SolidId,
                origin = MyCadConvert.ToArr(plane.Origin),
                normal = MyCadConvert.ToArr(plane.Normal),
                returnOtherHalf
            });
            if (res.ValueKind == JsonValueKind.Null) return null;
            var otherId = res.GetString();
            return string.IsNullOrEmpty(otherId) ? null : new MyCadSolid(_rpc, otherId);
        }

        public SectionResult Section(Plane3 plane)
        {
            var res = _rpc.Call("solids.section", new
            {
                solidId = SolidId,
                origin = MyCadConvert.ToArr(plane.Origin),
                normal = MyCadConvert.ToArr(plane.Normal)
            });
            double area = res.GetProperty("Area").GetDouble();
            var edges = new List<EntityInfo>();
            foreach (var e in res.GetProperty("Edges").EnumerateArray())
                edges.Add(MyCadConvert.ToEntityInfo(e));
            return new SectionResult { Area = area, Edges = edges };
        }

        public InterferenceResult CheckInterference(ICadSolid other, bool createCommonSolid)
        {
            if (other is not MyCadSolid o) throw new ArgumentException("Other must be a MyCadSolid.", nameof(other));
            var res = _rpc.Call("solids.checkInterference", new
            {
                solidId = SolidId,
                otherId = o.SolidId,
                createCommonSolid
            });
            bool interferes = res.GetProperty("Interferes").GetBoolean();
            ICadSolid? common = null;
            if (res.TryGetProperty("CommonSolidId", out var cid) && cid.ValueKind == JsonValueKind.String)
                common = new MyCadSolid(_rpc, cid.GetString()!);
            return new InterferenceResult(interferes, common);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (!IsInDrawing)
            {
                try { _rpc.Call("solids.dispose", new { solidId = SolidId }); } catch { }
            }
        }
    }

    internal sealed class MyCadSolidFactory : ISolidFactory
    {
        private readonly MyCadRpcClient _rpc;
        public MyCadSolidFactory(MyCadRpcClient rpc) => _rpc = rpc;

        public ICadSolid CreateBox(double lengthX, double widthY, double heightZ) =>
            new MyCadSolid(_rpc, _rpc.Call("solids.createBox", new { lengthX, widthY, heightZ }).GetString()!);

        public ICadSolid CreateFrustum(double height, double bottomRadius, double topRadius) =>
            new MyCadSolid(_rpc, _rpc.Call("solids.createFrustum", new { height, bottomRadius, topRadius }).GetString()!);

        public ICadSolid CreateCylinder(double radius, double height) =>
            new MyCadSolid(_rpc, _rpc.Call("solids.createCylinder", new { radius, height }).GetString()!);

        public ICadSolid CreateSphere(double radius) =>
            new MyCadSolid(_rpc, _rpc.Call("solids.createSphere", new { radius }).GetString()!);

        public ICadSolid CreateExtruded(IReadOnlyList<ProfileLoop> loops, double height, double taperAngle = 0) =>
            new MyCadSolid(_rpc, _rpc.Call("solids.createExtruded", new
            {
                loops = loops.Select(MyCadConvert.SerializeLoop).ToArray(),
                height,
                taperAngle
            }).GetString()!);

        public ICadSolid CreateRevolved(IReadOnlyList<ProfileLoop> loops, Point3 axisPoint, Vector3 axisDirection, double angle) =>
            new MyCadSolid(_rpc, _rpc.Call("solids.createRevolved", new
            {
                loops = loops.Select(MyCadConvert.SerializeLoop).ToArray(),
                axisPoint = MyCadConvert.ToArr(axisPoint),
                axisDirection = MyCadConvert.ToArr(axisDirection),
                angle
            }).GetString()!);

        public ICadSolid? CreateFromMesh(IReadOnlyList<Point3> vertices, IReadOnlyList<int[]> faces, bool smooth = false)
        {
            var res = _rpc.Call("solids.createFromMesh", new
            {
                vertices = vertices.Select(MyCadConvert.ToArr).ToArray(),
                faces,
                smooth
            });
            if (res.ValueKind == JsonValueKind.Null) return null;
            var sid = res.GetString();
            return string.IsNullOrEmpty(sid) ? null : new MyCadSolid(_rpc, sid);
        }
    }
}
