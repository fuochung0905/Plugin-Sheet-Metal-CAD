#if MYCAD
using Autodesk.Windows;

namespace AutoCAD.Shared.Utils;

public static partial class RibbonBuilder
{
    private static void AddModeling3dTab(RibbonControl ribbon)
    {
        const string tabId = "TAB_MASTERCAD_MODELING_3D";
        RemoveExistingTab(ribbon, tabId);
        var tab = new RibbonTab { Title = "3D Modeling", Id = tabId };
        ribbon.Tabs.Add(tab);

        tab.Panels.Add(BuildPanel("PANEL_M3D_PRIMITIVES", "Solids", null,
            new[]
            {
                SmallBtn("Box", "M3D_BOX", RibbonIconHelper.IcoBoxSteel16(), "Create a box by center, length, width and height."),
                SmallBtn("Cylinder", "M3D_CYLINDER", RibbonIconHelper.IcoShaft16(), "Create a cylinder by center, radius and height."),
                SmallBtn("Cone", "M3D_CONE", RibbonIconHelper.IcoFlange16(), "Create a cone or truncated cone.")
            },
            new[]
            {
                SmallBtn("Sphere", "M3D_SPHERE", RibbonIconHelper.IcoCenter16(), "Create a sphere from its center and radius."),
                SmallBtn("Wedge", "M3D_WEDGE", RibbonIconHelper.IcoSteel16(), "Create a wedge by center and three dimensions."),
                SmallBtn("Torus", "M3D_TORUS", RibbonIconHelper.IcoPipe16(), "Create a torus by major radius and tube radius.")
            },
            new[]
            {
                SmallBtn("Pyramid", "M3D_PYRAMID", RibbonIconHelper.IcoSteel16(), "Create a regular polygonal pyramid or frustum.")
            }));

        tab.Panels.Add(BuildPanel("PANEL_M3D_PROFILES", "Profiles & Forms", null,
            new[]
            {
                SmallBtn("Region", "M3D_REGION", RibbonIconHelper.IcoPlate16(), "Build regions from closed planar loops."),
                SmallBtn("Cut Region", "M3D_REGIONCUT", RibbonIconHelper.IcoHole16(), "Cut openings in a planar region."),
                SmallBtn("Extrude", "M3D_EXTRUDE", RibbonIconHelper.IcoBoxSteel16(), "Extrude a profile along its normal, with optional taper.")
            },
            new[]
            {
                SmallBtn("Extrude Direction", "M3D_EXTRUDEDIR", RibbonIconHelper.IcoShaft16(), "Extrude a profile along a two-point direction."),
                SmallBtn("Revolve", "M3D_REVOLVE", RibbonIconHelper.IcoGear16(), "Revolve a closed profile around a two-point axis."),
                SmallBtn("Sweep", "M3D_SWEEP", RibbonIconHelper.IcoElbow16(), "Sweep a closed profile along a connected curve.")
            },
            new[]
            {
                SmallBtn("Loft", "M3D_LOFT", RibbonIconHelper.IcoSteel16(), "Create a solid through ordered closed sections.")
            }));

        tab.Panels.Add(BuildPanel("PANEL_M3D_BOOLEAN", "Boolean & Section", null,
            new[]
            {
                SmallBtn("Union", "M3D_UNION", RibbonIconHelper.IcoFrame16(), "Join selected solids."),
                SmallBtn("Subtract", "M3D_SUBTRACT", RibbonIconHelper.IcoHole16(), "Cut selected tool solids from one target solid."),
                SmallBtn("Intersect", "M3D_INTERSECT", RibbonIconHelper.IcoCheck16(), "Keep the common volume of the selected solids.")
            },
            new[]
            {
                SmallBtn("Slice", "M3D_SLICE", RibbonIconHelper.IcoUnfold16(), "Split a solid with a plane through three points."),
                SmallBtn("Section", "M3D_SECTION", RibbonIconHelper.IcoPlate16(), "Create a planar section region from a solid."),
                SmallBtn("Interference", "M3D_INTERFERENCE", RibbonIconHelper.IcoCheck16(), "Check whether two solids overlap by volume.")
            }));

        tab.Panels.Add(BuildPanel("PANEL_M3D_FINISH", "Edit & Inspect", null,
            new[]
            {
                SmallBtn("Fillet Edge", "M3D_FILLET", RibbonIconHelper.IcoElbow16(), "Round the edge nearest to a picked point."),
                SmallBtn("Chamfer Edge", "M3D_CHAMFER", RibbonIconHelper.IcoSteel16(), "Bevel the edge nearest to a picked point."),
                SmallBtn("Shell", "M3D_SHELL", RibbonIconHelper.IcoBoxSteel16(), "Hollow a solid and remove the picked face.")
            },
            new[]
            {
                SmallBtn("Move", "M3D_MOVE", RibbonIconHelper.IcoRail16(), "Move solids between two points."),
                SmallBtn("Rotate 3D", "M3D_ROTATE", RibbonIconHelper.IcoGear16(), "Rotate solids around a two-point axis."),
                SmallBtn("Scale", "M3D_SCALE", RibbonIconHelper.IcoDim16(), "Scale solids uniformly about a picked point.")
            },
            new[]
            {
                SmallBtn("Mirror Copy", "M3D_MIRROR", RibbonIconHelper.IcoCenter16(), "Copy solids across a plane through three points."),
                SmallBtn("Press Pull", "M3D_PRESSPULL", RibbonIconHelper.IcoShaft16(), "Extend or cut material along a planar face normal."),
                SmallBtn("Mass Properties", "M3D_MASSPROP", RibbonIconHelper.IcoChart16(), "Read solid volume, centroid and bounding size.")
            }));
    }
}
#endif
