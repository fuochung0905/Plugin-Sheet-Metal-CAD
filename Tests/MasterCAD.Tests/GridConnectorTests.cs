#if MYCAD
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using MechanicalToolkit.Core;
using Xunit;

namespace MasterCAD.Tests;

public sealed class GridConnectorTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void GeneratedThreeByThreeFeetProduceAllTwelveMembers(bool is3D)
    {
        using var database = new Database();
        using var transaction = database.TransactionManager.StartTransaction();
        var feet = GridConnectorEngine.GenerateGridFootBolts(database, transaction,
            new GridFootBoltParams { Rows = 3, Cols = 3, Is3D = is3D }, new Point3d(100, 200, 30));
        var nodes = GridConnectorEngine.ExtractNodesFromSelection(transaction, feet);
        Assert.Equal(9, nodes.Count);
        var selectedBolts = feet.Where(id => transaction.GetObject(id, OpenMode.ForRead) is Entity { Layer: "MECH_FASTENER" });
        var boltNodes = GridConnectorEngine.ExtractNodesFromSelection(transaction, selectedBolts);
        Assert.Equal(9, boltNodes.Count);
        Assert.Contains(boltNodes, IsCenter);

        var settings = new MemberConnectParams { Is3D = is3D };
        var spans = GridConnectorEngine.BuildSegments(nodes, settings.ConnectMode);
        Assert.Equal(12, spans.Count);
        Assert.Equal(4, spans.Count(span => IsCenter(span.Start) || IsCenter(span.End)));
        Assert.Equal(4, GridConnectorEngine.BuildSegments(nodes, "Bao lồi (Convex Hull)").Count);
        Assert.Equal(8, GridConnectorEngine.BuildSegments(nodes, "Chu vi ngoài").Count);

        var members = GridConnectorEngine.ConnectSegments(database, transaction, spans, settings);
        Assert.Equal(12, members.Count);
        Assert.All(members, id =>
        {
            var entity = transaction.GetObject(id, OpenMode.ForRead);
            if (is3D)
                Assert.False(Assert.IsType<Solid3d>(entity).IsNull);
            else
                Assert.IsType<Line>(entity);
        });

        static bool IsCenter(Point3d point) => Math.Abs(point.X - 700) < 2 && Math.Abs(point.Y - 600) < 2;
    }

    [Fact]
    public void FullGridOrdersNearAlignedNodesAlongEachRow()
    {
        var nodes = new List<Point3d> { new(100, 0, 0), new(200, 1, 0), new(0, 2, 0) };
        var spans = GridConnectorEngine.BuildSegments(nodes, new MemberConnectParams().ConnectMode);
        Assert.Equal(new[] { (0d, 100d), (100d, 200d) }, spans.Select(span => (span.Start.X, span.End.X)));
    }
}
#endif
