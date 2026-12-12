using System;
using System.Diagnostics;
using System.IO;
using Cad.Host;
using Cad.Host.MyCAD;
using Xunit;

namespace MasterCAD.Tests;

public sealed class MyCadHostIntegrationTests : IDisposable
{
    private readonly Process _bridgeProc;
    private readonly MyCadHost _host;

    public MyCadHostIntegrationTests()
    {
        var (pythonExe, myCadRoot) = MyCadRpcFactAttribute.GetEnvironment();

        var script =
            "import sys; " +
            "from core.infrastructure.cad_host_bridge import CadHostBridgeServer; " +
            "srv = CadHostBridgeServer(port=0); " +
            "p = srv.start(); " +
            "print(p, flush=True); " +
            "sys.stdin.read()";

        var psi = new ProcessStartInfo
        {
            FileName = pythonExe,
            WorkingDirectory = myCadRoot,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardInput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        psi.ArgumentList.Add("-B");
        psi.ArgumentList.Add("-c");
        psi.ArgumentList.Add(script);
        _bridgeProc = Process.Start(psi) ?? throw new InvalidOperationException("Could not start MyCAD RPC Python.");

        try
        {
            string? portLine = _bridgeProc.StandardOutput.ReadLineAsync()
                .WaitAsync(TimeSpan.FromSeconds(30)).GetAwaiter().GetResult();
            if (!int.TryParse(portLine?.Trim(), out int port))
                throw new InvalidOperationException($"Failed to start MyCAD bridge. stdout: {portLine}; stderr: {(_bridgeProc.HasExited ? _bridgeProc.StandardError.ReadToEnd() : "")}");
            _host = (MyCadHost)MyCadHost.Initialize("127.0.0.1", port);
        }
        catch
        {
            StopBridge();
            throw;
        }
    }

    public void Dispose()
    {
        MyCadHost.Terminate();
        StopBridge();
    }

    private void StopBridge()
    {
        using (_bridgeProc)
        {
            if (_bridgeProc.HasExited) return;
            _bridgeProc.StandardInput.Close();
            if (!_bridgeProc.WaitForExit(2000))
                _bridgeProc.Kill(entireProcessTree: true);
        }
    }

    [MyCadRpcFact]
    public void HostInfo_And_Solids_Boolean_Section_Slice_Work()
    {
        Assert.Equal("MyCAD Studio", _host.ProductName);
        Assert.NotNull(_host.ActiveDocument);
        Assert.Equal(4, _host.ActiveDocument!.InsertionUnits);

        // Box 100 x 50 x 10
        using var box = _host.Solids.CreateBox(100, 50, 10);
        Assert.False(box.IsEmpty);
        Assert.InRange(box.Volume, 49999.0, 50001.0);

        // Subtract cylinder r=10, h=20
        using var hole = _host.Solids.CreateCylinder(10, 20);
        box.Subtract(hole);
        Assert.True(hole.IsEmpty);
        double expectedVol = 50000.0 - Math.PI * 100.0 * 10.0;
        Assert.InRange(box.Volume, expectedVol - 10.0, expectedVol + 10.0);

        // Section at Z = 0
        var sec = box.Section(new Plane3(Point3.Origin, Vector3.ZAxis));
        Assert.InRange(sec.Area, (5000.0 - Math.PI * 100.0) - 5.0, (5000.0 - Math.PI * 100.0) + 5.0);
        Assert.NotEmpty(sec.Edges);

        // Slice box2 in half
        using var b2 = _host.Solids.CreateBox(20, 10, 10);
        using var otherHalf = b2.Slice(new Plane3(Point3.Origin, Vector3.XAxis), returnOtherHalf: true);
        Assert.NotNull(otherHalf);
        Assert.InRange(b2.Volume, 999.0, 1001.0);
        Assert.InRange(otherHalf!.Volume, 999.0, 1001.0);

        // Interference check
        using var c1 = _host.Solids.CreateBox(20, 10, 10);
        using var c2 = _host.Solids.CreateBox(20, 10, 10);
        c2.Transform(Matrix4.Displacement(new Vector3(10, 0, 0)));
        var interference = c1.CheckInterference(c2, createCommonSolid: true);
        Assert.True(interference.Interferes);
        Assert.NotNull(interference.CommonSolid);
        Assert.InRange(interference.CommonSolid!.Volume, 999.0, 1001.0);
        interference.CommonSolid.Dispose();
    }

    [MyCadRpcFact]
    public void Transaction_Commit_Rollback_Entities_Metadata_Blocks_And_DxfExport_Work()
    {
        var doc = _host.ActiveDocument!;

        CadEntityId lineId;
        long lineHandle;
        using (var tx = doc.StartTransaction())
        {
            tx.EnsureLayer("CUT_OUTER", 1);
            lineId = tx.AddLine(new Point3(0, 0, 0), new Point3(100, 0, 0), EntityStyle.OnLayer("CUT_OUTER", 1));
            tx.WriteEntityData(lineId, "PART_CODE", "SM-001");
            tx.WriteEntityTag(lineId, "MASTERCAD", "LASER");
            tx.WriteDocumentData("PROJ", "MyCadTest");
            lineHandle = lineId.Handle;
            tx.Commit();
        }

        CadEntityId rolledBackId;
        using (var txRollback = doc.StartTransaction())
        {
            rolledBackId = txRollback.AddCircle(new Point3(10, 10, 0), 5.0);
            txRollback.WriteEntityData(lineId, "PART_CODE", "REVERT_ME");
            // Not committed!
        }

        using (var txRead = doc.StartReadTransaction())
        {
            Assert.True(txRead.Exists(lineId));
            Assert.False(txRead.Exists(rolledBackId));
            Assert.Equal(lineId, txRead.FindByHandle(lineHandle));
            Assert.Equal("SM-001", txRead.ReadEntityData(lineId, "PART_CODE"));
            Assert.Equal("LASER", txRead.ReadEntityTag(lineId, "MASTERCAD"));
            Assert.Equal("MyCadTest", txRead.ReadDocumentData("PROJ"));

            var info = txRead.GetInfo(lineId);
            Assert.Equal(CadEntityKind.Line, info.Kind);
            Assert.InRange(info.Length, 99.99, 100.01);
        }

        // Define block & export DXF
        string dxfPath = Path.Combine(Path.GetTempPath(), $"mycad_test_{Guid.NewGuid():N}.dxf");
        try
        {
            using (var tx = doc.StartTransaction())
            {
                tx.DefineBlock("BRACKET_BLK", b =>
                {
                    b.AddLine(new Point3(0, 0, 0), new Point3(50, 0, 0));
                    b.AddCircle(new Point3(25, 0, 0), 5);
                });
                Assert.True(tx.HasBlock("BRACKET_BLK"));

                tx.ExportDxf(new DxfExportRequest
                {
                    FilePath = dxfPath,
                    LayerOfEntity = new System.Collections.Generic.Dictionary<CadEntityId, string> { { lineId, "CUT_OUTER" } },
                    TargetLayers = new System.Collections.Generic.Dictionary<string, int> { { "CUT_OUTER", 1 } },
                });
                tx.Commit();
            }

            Assert.True(File.Exists(dxfPath));
            string dxfText = File.ReadAllText(dxfPath);
            Assert.Contains("CUT_OUTER", dxfText);
            Assert.Contains("LINE", dxfText);
        }
        finally
        {
            if (File.Exists(dxfPath)) File.Delete(dxfPath);
        }
    }
}

internal sealed class MyCadRpcFactAttribute : FactAttribute
{
    public MyCadRpcFactAttribute()
    {
        var (python, root) = GetEnvironment();
        if (!File.Exists(python) || !File.Exists(Path.Combine(root, "core", "infrastructure", "cad_host_bridge.py")))
            Skip = "Set MYCAD_RPC_PYTHON and MYCAD_ROOT to run the MyCAD Python bridge integration tests.";
    }

    internal static (string Python, string Root) GetEnvironment()
    {
        string python = Environment.GetEnvironmentVariable("MYCAD_RPC_PYTHON")
            ?? @"D:\packman-repo\python\3.12.14-nv3-windows-x86_64\python.exe";
        string? root = Environment.GetEnvironmentVariable("MYCAD_ROOT");
        if (root != null) return (python, root);
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory != null; directory = directory.Parent)
        {
            string sibling = Path.Combine(directory.FullName, "MasterCAD", "MyCAD");
            if (File.Exists(Path.Combine(sibling, "core", "infrastructure", "cad_host_bridge.py"))) return (python, sibling);
        }
        return (python, string.Empty);
    }
}
