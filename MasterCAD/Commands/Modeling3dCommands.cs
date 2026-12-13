#if MYCAD
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.Runtime;

namespace MasterCAD.Commands;

public sealed class Modeling3dCommands
{
    private static void Send(string name) =>
        Application.DocumentManager.MdiActiveDocument?.SendStringToExecute($"M3D_NATIVE_{name}\n", true, false, false);

    [CommandMethod("M3D_BOX")]
    public void Box() => Send("BOX");

    [CommandMethod("M3D_WEDGE")]
    public void Wedge() => Send("WEDGE");

    [CommandMethod("M3D_CYLINDER")]
    public void Cylinder() => Send("CYLINDER");

    [CommandMethod("M3D_CONE")]
    public void Cone() => Send("CONE");

    [CommandMethod("M3D_SPHERE")]
    public void Sphere() => Send("SPHERE");

    [CommandMethod("M3D_TORUS")]
    public void Torus() => Send("TORUS");

    [CommandMethod("M3D_PYRAMID")]
    public void Pyramid() => Send("PYRAMID");

    [CommandMethod("M3D_REGION")]
    public void MakeRegions() => Send("REGION");

    [CommandMethod("M3D_REGIONCUT")]
    public void CutRegion() => Send("REGIONCUT");

    [CommandMethod("M3D_EXTRUDE")]
    public void Extrude() => Send("EXTRUDE");

    [CommandMethod("M3D_EXTRUDEDIR")]
    public void ExtrudeDirection() => Send("EXTRUDEDIR");

    [CommandMethod("M3D_REVOLVE")]
    public void Revolve() => Send("REVOLVE");

    [CommandMethod("M3D_SWEEP")]
    public void Sweep() => Send("SWEEP");

    [CommandMethod("M3D_LOFT")]
    public void Loft() => Send("LOFT");

    [CommandMethod("M3D_UNION")]
    public void Union() => Send("UNION");

    [CommandMethod("M3D_SUBTRACT")]
    public void Subtract() => Send("SUBTRACT");

    [CommandMethod("M3D_INTERSECT")]
    public void Intersect() => Send("INTERSECT");

    [CommandMethod("M3D_SLICE")]
    public void Slice() => Send("SLICE");

    [CommandMethod("M3D_SECTION")]
    public void Section() => Send("SECTION");

    [CommandMethod("M3D_FILLET")]
    public void Fillet() => Send("FILLET");

    [CommandMethod("M3D_CHAMFER")]
    public void Chamfer() => Send("CHAMFER");

    [CommandMethod("M3D_SHELL")]
    public void Shell() => Send("SHELL");

    [CommandMethod("M3D_PRESSPULL")]
    public void PressPull() => Send("PRESSPULL");

    [CommandMethod("M3D_MOVE")]
    public void Move() => Send("MOVE");

    [CommandMethod("M3D_ROTATE")]
    public void Rotate() => Send("ROTATE");

    [CommandMethod("M3D_SCALE")]
    public void Scale() => Send("SCALE");

    [CommandMethod("M3D_MIRROR")]
    public void Mirror() => Send("MIRROR");

    [CommandMethod("M3D_INTERFERENCE")]
    public void Interference() => Send("INTERFERENCE");

    [CommandMethod("M3D_MASSPROP")]
    public void MassProperties() => Send("MASSPROP");
}
#endif
