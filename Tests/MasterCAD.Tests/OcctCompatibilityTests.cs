using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Xunit;

namespace MasterCAD.Tests;

public sealed class OcctCompatibilityTests
{
    [Fact]
    public void CutCylinderPreservesHoleInSolidAndSection()
    {
        using var box = new Solid3d();
        box.CreateBox(20, 10, 4);
        using var cylinder = new Solid3d();
        cylinder.CreateFrustum(6, 2, 2, 2);
        Assert.True(box.CheckInterference(cylinder));
        box.BooleanOperation(BooleanOperationType.BoolSubtract, cylinder);

        Assert.True(cylinder.IsNull);
        Near(800 - 16 * Math.PI, box.MassProperties.Volume);
        using var section = box.GetSection(new Plane(Point3d.Origin, Vector3d.ZAxis));
        Assert.NotNull(section);
        Near(200 - 4 * Math.PI, section.Area);
        using var edges = new DBObjectCollection();
        section.Explode(edges);
        Near(2, Assert.Single(edges.OfType<Circle>()).Radius);
        Assert.Equal(4, edges.OfType<Line>().Count());
        Assert.Null(box.GetSection(new Plane(new Point3d(0, 0, 10), Vector3d.ZAxis)));
    }

    [Fact]
    public void SliceAndTransformPreserveBothVolumesAndCentroids()
    {
        using var box = new Solid3d();
        box.CreateBox(10, 8, 6);
        using var original = (Solid3d)box.Clone();
        using var negative = box.Slice(new Plane(new Point3d(1, 0, 0), Vector3d.XAxis), true);
        Assert.NotNull(negative);
        Near(192, box.MassProperties.Volume);
        Near(288, negative.MassProperties.Volume);
        Near(3, box.MassProperties.Centroid.X);
        Near(-2, negative.MassProperties.Centroid.X);
        Near(480, original.MassProperties.Volume);
        Assert.False(box.CheckInterference(negative));

        box.TransformBy(Matrix3d.Displacement(new Vector3d(20, 5, 0))
                        * Matrix3d.Rotation(Math.PI / 2, Vector3d.ZAxis, Point3d.Origin));
        Near(16, box.GeometricExtents.MinPoint.X);
        Near(24, box.GeometricExtents.MaxPoint.X);
        Near(8, box.MassProperties.Centroid.Y);
    }

    [Fact]
    public void UnionAndIntersectionUseExactGeometry()
    {
        using var left = new Solid3d();
        using var right = new Solid3d();
        left.CreateBox(6, 6, 6);
        right.CreateBox(6, 6, 6);
        right.TransformBy(Matrix3d.Displacement(new Vector3d(2, 0, 0)));
        using var intersection = (Solid3d)left.Clone();
        using var toolCopy = (Solid3d)right.Clone();
        intersection.BooleanOperation(BooleanOperationType.BoolIntersect, toolCopy);
        Near(144, intersection.MassProperties.Volume);
        left.BooleanOperation(BooleanOperationType.BoolUnite, right);
        Near(288, left.MassProperties.Volume);
        Near(1, left.MassProperties.Centroid.X);
    }

    [Fact]
    public void BulgedPolylineKeepsAreaAndCurveLengthInAnArbitraryPlane()
    {
        using var polyline = new Polyline { Closed = true };
        polyline.AddVertexAt(0, new Point2d(-2, 0), 1, 0, 0);
        polyline.AddVertexAt(1, new Point2d(2, 0), 0, 0, 0);
        Near(4 + 2 * Math.PI, polyline.Length);
        Near(2 * Math.PI, polyline.Area);
        Near(-2, polyline.GetPointAtDist(Math.PI).Y);

        using var transformed = (Polyline)polyline.GetTransformedCopy(
            Matrix3d.Rotation(Math.PI / 2, Vector3d.XAxis, Point3d.Origin));
        Near(-2, transformed.GetPointAtDist(Math.PI).Z);
        Near(-2, polyline.GetPointAtDist(Math.PI).Y);
        using var region = MakeRegion(transformed);
        Near(2 * Math.PI, region.Area);
        using var solid = new Solid3d();
        solid.Extrude(region, -3, 0);
        Near(6 * Math.PI, solid.MassProperties.Volume);
        Near(3, solid.GeometricExtents.MaxPoint.Y);
    }

    [Fact]
    public void ConcaveProfileAndSeparateLineLoopsProduceRegions()
    {
        using var profile = Polygon((0, 0), (4, 0), (4, 1), (1, 1), (1, 4), (0, 4));
        using var region = MakeRegion(profile);
        Near(7, region.Area);
        using var solid = new Solid3d();
        solid.Extrude(region, 3, 0);
        Near(21, solid.MassProperties.Volume);

        using var lines = new DBObjectCollection();
        var a = Point3d.Origin;
        var b = new Point3d(4, 0, 0);
        var c = new Point3d(0, 3, 0);
        lines.Add(new Line(a, b));
        lines.Add(new Line(a, c));
        lines.Add(new Line(c, b));
        using var regions = Region.CreateFromCurves(lines);
        using var triangle = Assert.IsType<Region>(Assert.Single(regions));
        Near(6, triangle.Area);
    }

    [Fact]
    public void RevolvingAnAnnulusProducesHollowPipeElbow()
    {
        var center = new Point3d(10, 0, 0);
        using var outer = MakeRegion(new Circle(center, Vector3d.YAxis, 2));
        using var inner = MakeRegion(new Circle(center, Vector3d.YAxis, 1));
        outer.BooleanOperation(BooleanOperationType.BoolSubtract, inner);
        Near(3 * Math.PI, outer.Area);

        using var elbow = new Solid3d();
        elbow.Revolve(outer, Point3d.Origin, Vector3d.ZAxis, Math.PI / 2);
        Near(15 * Math.PI * Math.PI, elbow.MassProperties.Volume);
        Near(12, elbow.GeometricExtents.MaxPoint.X);
        Near(12, elbow.GeometricExtents.MaxPoint.Y);
    }

    [Fact]
    public void SphereConeWedgeAndDraftUseAnalyticDimensions()
    {
        using var solid = new Solid3d();
        solid.CreateSphere(2);
        Near(32 * Math.PI / 3, solid.MassProperties.Volume);
        solid.CreateFrustum(6, 2, 2, 0);
        Near(8 * Math.PI, solid.MassProperties.Volume);
        solid.CreateWedge(2, 4, 6);
        Near(24, solid.MassProperties.Volume);

        using var circle = new Circle(Point3d.Origin, Vector3d.ZAxis, 4);
        using var face = MakeRegion(circle);
        solid.Extrude(face, 2, Math.Atan(0.5));
        using var top = solid.GetSection(new Plane(new Point3d(0, 0, 1), Vector3d.ZAxis));
        Assert.NotNull(top);
        Near(3.5 * 3.5 * Math.PI, top.Area);
    }

    [Fact]
    public void ClosedMeshConvertsToSolidAndOpenMeshIsRejected()
    {
        using var mesh = new SubDMesh();
        var vertices = new Point3dCollection
        {
            new(0, 0, 0), new(1, 0, 0), new(1, 1, 0), new(0, 1, 0),
            new(0, 0, 1), new(1, 0, 1), new(1, 1, 1), new(0, 1, 1)
        };
        var faces = new Int32Collection
        {
            4, 0, 3, 2, 1, 4, 4, 5, 6, 7, 4, 0, 1, 5, 4,
            4, 1, 2, 6, 5, 4, 2, 3, 7, 6, 4, 3, 0, 4, 7
        };
        mesh.SetSubDMesh(vertices, faces, 0);
        using var solid = mesh.ConvertToSolid(false, true);
        Near(1, solid.MassProperties.Volume);
        Near(0.5, solid.MassProperties.Centroid.Z);
        faces.RemoveRange(25, 5);
        mesh.SetSubDMesh(vertices, faces, 0);
        Assert.Throws<Autodesk.AutoCAD.Runtime.Exception>(() => mesh.ConvertToSolid(false, true));
    }

    [Fact]
    public void WblockAndDxfOutRoundTripLaserProfileWithBulge()
    {
        using var source = new Database();
        using var transaction = source.TransactionManager.StartTransaction();
        var model = (BlockTableRecord)transaction.GetObject(source.CurrentSpaceId, OpenMode.ForWrite);
        using var profile = Polygon((11, 21), (15, 21), (15, 25), (11, 25));
        profile.SetBulgeAt(0, 0.5);
        profile.Layer = "LASER_OUTER";
        ObjectId id = model.AppendEntity(profile);
        transaction.AddNewlyCreatedDBObject(profile, true);
        transaction.Commit();
        using var target = source.Wblock(new ObjectIdCollection { id }, new Point3d(11, 21, 0));

        string file = Path.Combine(Path.GetTempPath(), $"mycad-{Guid.NewGuid():N}.dxf");
        try
        {
            target.DxfOut(file, 16, DwgVersion.AC1015);
            Assert.Contains("AC1015", File.ReadAllText(file));
            using var reopened = new Database();
            reopened.ReadDwgFile(file, FileOpenMode.OpenForReadAndAllShare, true, null);
            using var read = reopened.TransactionManager.StartTransaction();
            var drawing = (BlockTableRecord)read.GetObject(reopened.CurrentSpaceId, OpenMode.ForRead);
            var copy = Assert.IsType<Polyline>(read.GetObject(Assert.Single(drawing), OpenMode.ForRead));
            Assert.Equal("LASER_OUTER", copy.Layer);
            Assert.Equal(Point3d.Origin, copy.StartPoint);
            Near(0.5, copy.GetBulgeAt(0));
            Near(profile.Area, copy.Area);
            Assert.Equal(new Point3d(11, 21, 0), profile.StartPoint);
        }
        finally
        {
            if (File.Exists(file)) File.Delete(file);
        }
    }

#if MYCAD
    [Fact]
    public void MechanicalToolkitCreatesAnElbowInModelSpace()
    {
        using var drawing = new Database();
        using var transaction = drawing.TransactionManager.StartTransaction();
        var origin = new Point3d(20, 30, 40);
        var id = MechanicalToolkit.Core.PipingEngine.GenerateElbow90(drawing, transaction, "DN25", origin);
        var elbow = Assert.IsType<Solid3d>(transaction.GetObject(id, OpenMode.ForRead));
        var spec = MechanicalToolkit.Core.PipingEngine.StandardPipes["DN25"];
        double outer = spec.OD / 2;
        double inner = outer - spec.WallThickness;
        double pathLength = spec.OD * 1.5 * Math.PI / 2;
        Near(Math.PI * (outer * outer - inner * inner) * pathLength, elbow.MassProperties.Volume);
        Assert.Equal(drawing.CurrentSpaceId, elbow.OwnerId);
        Near(origin.Z - outer, elbow.GeometricExtents.MinPoint.Z);
        Near(origin.Z + outer, elbow.GeometricExtents.MaxPoint.Z);
        transaction.Commit();
    }
#endif

    private static Region MakeRegion(Curve curve)
    {
        using var curves = new DBObjectCollection { curve };
        using var regions = Region.CreateFromCurves(curves);
        return Assert.IsType<Region>(Assert.Single(regions));
    }

    private static Polyline Polygon(params (double X, double Y)[] points)
    {
        var polyline = new Polyline { Closed = true };
        for (int i = 0; i < points.Length; i++)
            polyline.AddVertexAt(i, new Point2d(points[i].X, points[i].Y), 0, 0, 0);
        return polyline;
    }

    private static void Near(double expected, double actual) => Assert.Equal(expected, actual, 5);
}
