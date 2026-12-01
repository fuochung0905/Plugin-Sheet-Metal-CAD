using Autodesk.AutoCAD.Runtime;
using AutoCAD.Shared.UI;

namespace MasterCAD.Commands
{
    public class MasterCadCmd
    {
        /// <summary>Mở bảng điều khiển chung (PaletteSet) của suite.</summary>
        [CommandMethod("MASTERCAD")]
        public void ShowMasterPalette()
        {
            PaletteSetManager.ShowTab("ProjectBrowser");
        }
    }
}
