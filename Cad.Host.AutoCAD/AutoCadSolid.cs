using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;

namespace Cad.Host.AutoCAD
{
    /// <summary>Khối 3D: bọc Solid3d. Khối tạm (chưa thêm vào bản vẽ) được Dispose khi bỏ;
    /// khối đã nằm trong bản vẽ được mở ForWrite trong transaction hiện hành.</summary>
    internal sealed class AutoCadSolid : ICadSolid
    {
        public AutoCadSolid(Solid3d native, CadEntityId id = default)
        {
            Native = native;
            Id = id.IsNull ? CadEntityId.Null : id;
            IsInDrawing = !Id.IsNull;
        }

        public Solid3d Native { get; private set; }
        public bool IsInDrawing { get; private set; }
        public CadEntityId Id { get; private set; }

        internal void MarkInDrawing()
        {
            IsInDrawing = true;
            Id = Native.ObjectId.ToHost();
        }

        public bool IsEmpty
        {
            get { try { return Native.IsNull; } catch { return true; } }
        }

        public double Volume
        {
            get { try { return Native.MassProperties.Volume; } catch { return 0; } }
        }

        public Point3 Centroid
        {
            get { try { return Native.MassProperties.Centroid.ToHost(); } catch { return Bounds.Center; } }
        }

        public Extents3 Bounds => Native.GeometricExtents.ToHost();

        private void EnsureWritable()
        {
            if (IsInDrawing && !Native.IsWriteEnabled) Native.UpgradeOpen();
        }

        public void Transform(Matrix4 transform)
        {
            EnsureWritable();
            Native.TransformBy(transform.ToAcad());
        }

        private void Boolean(ICadSolid tool, BooleanOperationType operation)
        {
            if (tool is not AutoCadSolid other) throw new ArgumentException("Khối không phải của nền AutoCAD.", nameof(tool));
            EnsureWritable();
            other.EnsureWritable();
            try { Native.BooleanOperation(operation, other.Native); }
            catch (Autodesk.AutoCAD.Runtime.Exception exception)
            {
                throw new CadOperationException($"Phép Boolean {operation} thất bại: {exception.ErrorStatus}", exception);
            }
            // Sau BooleanOperation, khối công cụ rỗng: nếu nó nằm trong bản vẽ thì xoá luôn.
            if (other.IsInDrawing && !other.Native.IsErased) other.Native.Erase();
        }

        public void Unite(ICadSolid tool) => Boolean(tool, BooleanOperationType.BoolUnite);
        public void Subtract(ICadSolid tool) => Boolean(tool, BooleanOperationType.BoolSubtract);
        public void Intersect(ICadSolid tool) => Boolean(tool, BooleanOperationType.BoolIntersect);

        public ICadSolid Clone() => new AutoCadSolid((Solid3d)Native.Clone());

        public ICadSolid? Slice(Plane3 plane, bool returnOtherHalf)
        {
            EnsureWritable();
            var otherHalf = Native.Slice(plane.ToAcad(), returnOtherHalf);
            return otherHalf == null ? null : new AutoCadSolid(otherHalf);
        }

        public SectionResult Section(Plane3 plane)
        {
            Region? region = null;
            try { region = Native.GetSection(plane.ToAcad()); }
            catch { return new SectionResult(); }
            if (region == null) return new SectionResult();
            using (region)
            {
                var pieces = new DBObjectCollection();
                try { region.Explode(pieces); } catch { }
                var curves = pieces.Cast<DBObject>().OfType<Entity>().ToList();
                try
                {
                    // Region phức hợp nổ ra các region con → nổ thêm một lần.
                    var flattened = new List<Entity>();
                    foreach (var piece in curves)
                    {
                        if (piece is Region childRegion)
                        {
                            var childPieces = new DBObjectCollection();
                            childRegion.Explode(childPieces);
                            flattened.AddRange(childPieces.Cast<DBObject>().OfType<Entity>());
                            childRegion.Dispose();
                        }
                        else flattened.Add(piece);
                    }
                    return new SectionResult { Area = region.Area, Edges = EntityInfoBuilder.BuildTransient(flattened) };
                }
                finally
                {
                    foreach (var piece in curves) if (!piece.IsDisposed) piece.Dispose();
                }
            }
        }

        public InterferenceResult CheckInterference(ICadSolid other, bool createCommonSolid)
        {
            if (other is not AutoCadSolid otherSolid) throw new ArgumentException("Khối không phải của nền AutoCAD.", nameof(other));
            bool interferes = Native.CheckInterference(otherSolid.Native);
            Solid3d? commonSolid = null;
            if (interferes && createCommonSolid)
            {
                commonSolid = (Solid3d)Native.Clone();
                using var otherCopy = (Solid3d)otherSolid.Native.Clone();
                commonSolid.BooleanOperation(BooleanOperationType.BoolIntersect, otherCopy);
            }
            return new InterferenceResult(interferes, commonSolid == null ? null : new AutoCadSolid(commonSolid));
        }

        public void Dispose()
        {
            if (!IsInDrawing && !Native.IsDisposed) Native.Dispose();
        }
    }

    /// <summary>Tạo khối 3D cơ bản bằng API Solid3d.</summary>
    internal sealed class SolidFactory : ISolidFactory
    {
        public ICadSolid CreateBox(double lengthX, double widthY, double heightZ)
        {
            var solid = new Solid3d();
            solid.CreateBox(lengthX, widthY, heightZ);
            return new AutoCadSolid(solid);
        }

        public ICadSolid CreateFrustum(double height, double bottomRadius, double topRadius)
        {
            var solid = new Solid3d();
            solid.CreateFrustum(height, bottomRadius, bottomRadius, topRadius);
            return new AutoCadSolid(solid);
        }

        public ICadSolid CreateCylinder(double radius, double height) => CreateFrustum(height, radius, radius);

        public ICadSolid CreateSphere(double radius)
        {
            var solid = new Solid3d();
            solid.CreateSphere(radius);
            return new AutoCadSolid(solid);
        }

        /// <summary>Dựng Region từ các vòng biên dạng: vòng có diện tích lớn nhất là biên ngoài, các vòng còn lại bị trừ (lỗ).</summary>
        private static Region BuildRegion(IReadOnlyList<ProfileLoop> loops)
        {
            if (loops.Count == 0) throw new CadOperationException("Biên dạng rỗng.");
            var regions = new List<Region>();
            foreach (var loop in loops)
            {
                using Curve curve = BuildCurve(loop);
                var created = Region.CreateFromCurves(new DBObjectCollection { curve });
                foreach (DBObject item in created)
                    if (item is Region region) regions.Add(region);
            }
            if (regions.Count == 0) throw new CadOperationException("Không dựng được Region từ biên dạng (biên hở hoặc tự cắt).");

            var outer = regions.OrderByDescending(region => region.Area).First();
            foreach (var hole in regions.Where(region => !ReferenceEquals(region, outer)))
            {
                outer.BooleanOperation(BooleanOperationType.BoolSubtract, hole);
                hole.Dispose();
            }
            return outer;
        }

        private static Curve BuildCurve(ProfileLoop loop)
        {
            if (loop.IsCircle)
                return new Circle(loop.PlaneOrigin.ToAcad(), loop.PlaneNormal.Normalized().ToAcad(), loop.CircleRadius);

            var polyline = new Polyline();
            for (int index = 0; index < loop.Vertices.Count; index++)
                polyline.AddVertexAt(index, new Point2d(loop.Vertices[index].X, loop.Vertices[index].Y), loop.Vertices[index].Bulge, 0, 0);
            polyline.Closed = true;

            var zAxis = loop.PlaneNormal.Normalized();
            var xAxis = loop.PlaneXAxis.Normalized();
            var yAxis = zAxis.Cross(xAxis).Normalized();
            var toWorld = Matrix4.FromCoordinateSystem(loop.PlaneOrigin, xAxis, yAxis, zAxis);
            if (!toWorld.IsIdentity) polyline.TransformBy(toWorld.ToAcad());
            return polyline;
        }

        public ICadSolid CreateExtruded(IReadOnlyList<ProfileLoop> loops, double height, double taperAngle = 0)
        {
            using var region = BuildRegion(loops);
            var solid = new Solid3d();
            try { solid.Extrude(region, height, taperAngle); }
            catch (Autodesk.AutoCAD.Runtime.Exception exception)
            {
                solid.Dispose();
                throw new CadOperationException($"Đùn khối thất bại: {exception.ErrorStatus}", exception);
            }
            return new AutoCadSolid(solid);
        }

        public ICadSolid CreateRevolved(IReadOnlyList<ProfileLoop> loops, Point3 axisPoint, Vector3 axisDirection, double angle)
        {
            using var region = BuildRegion(loops);
            var solid = new Solid3d();
            try { solid.Revolve(region, axisPoint.ToAcad(), axisDirection.ToAcad(), angle); }
            catch (Autodesk.AutoCAD.Runtime.Exception exception)
            {
                solid.Dispose();
                throw new CadOperationException($"Xoay khối thất bại: {exception.ErrorStatus}", exception);
            }
            return new AutoCadSolid(solid);
        }

        public ICadSolid? CreateFromMesh(IReadOnlyList<Point3> vertices, IReadOnlyList<int[]> faces, bool smooth = false)
        {
            var points = new Point3dCollection(vertices.Select(vertex => vertex.ToAcad()).ToArray());
            var faceArray = new Int32Collection();
            foreach (var face in faces)
            {
                faceArray.Add(face.Length);
                foreach (int index in face) faceArray.Add(index);
            }
            using var mesh = new SubDMesh();
            mesh.SetSubDMesh(points, faceArray, 0);
            try
            {
                var solid = mesh.ConvertToSolid(smooth, true);
                return solid == null ? null : new AutoCadSolid(solid);
            }
            catch { return null; }
        }
    }
}
