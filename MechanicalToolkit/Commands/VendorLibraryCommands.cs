using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using AutoCAD.Shared.Events;
using AutoCAD.Shared.Extensions;
using AutoCAD.Shared.Persistence;
using AutoCAD.Shared.UI;
using AutoCAD.Shared.Utils;
using Cad.Contracts.Common;
using Cad.Geometry.Mechanical;
using MechanicalToolkit.Core;
using MechanicalToolkit.UI;
using ParamFieldSpec = MechanicalToolkit.UI.ParamFieldSpec;

namespace MechanicalToolkit
{
    /// <summary>PART_LIBRARY — chèn linh kiện mua ngoài theo mã hàng thật (khối bao + đủ thông tin NCC cho BOM/báo giá).</summary>
    public class VendorLibraryCommands
    {
        private const string LibraryLayer = "MECH_PURCHASED";
        private const string OpenFileChoice = "‹ Mở file thư viện công ty ›";

        public static string CompanyCatalogPath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MasterCAD", "vendor-catalog.json");

        [CommandMethod("PART_LIBRARY")]
        public void PartLibrary()
        {
            var document = Application.DocumentManager.MdiActiveDocument;
            if (document == null) return;
            var editor = document.Editor;
            if (!DrawingUnitsGuard.Confirm(document)) return;

            var catalog = LoadCatalog(editor);
            if (catalog.Count == 0) return;

            var categories = catalog.Select(item => item.Category).Distinct().OrderBy(name => name).ToList();
            var categoryDialog = ComponentParamsDialog.Prompt("PART_LIBRARY", "Thư Viện Linh Kiện Mua Ngoài (PART_LIBRARY)",
                $"{catalog.Count} mã hàng. Mã của công ty khai báo trong {CompanyCatalogPath} (ưu tiên khi trùng mã).",
                ParamFieldSpec.Combo("category", "Nhóm linh kiện", categories.Concat(new[] { OpenFileChoice }).ToArray(), categories[0]),
                ParamFieldSpec.Str("search", "Tìm theo mã hàng (bỏ trống = chọn trong danh sách)", string.Empty));
            if (categoryDialog == null) return;
            string category = categoryDialog.GetString("category", categories[0]);
            if (category == OpenFileChoice)
            {
                ProductionReportService.TryOpenFile(CompanyCatalogPath);
                return;
            }

            VendorItem? chosen;
            string searchText = categoryDialog.GetString("search", string.Empty).Trim();
            if (searchText.Length > 0)
            {
                var matches = catalog.Where(item => item.PartNumber.IndexOf(searchText, StringComparison.OrdinalIgnoreCase) >= 0
                                                    || item.Name.IndexOf(searchText, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
                if (matches.Count == 0)
                {
                    editor.WriteMessage($"\n[PART_LIBRARY] Không có mã nào chứa '{searchText}'.");
                    return;
                }
                chosen = matches.Count == 1 ? matches[0] : ChooseItem(matches, $"Kết quả tìm '{searchText}'");
            }
            else
            {
                chosen = ChooseItem(catalog.Where(item => item.Category == category).ToList(), category);
            }
            if (chosen == null) return;

            editor.WriteMessage($"\n[PART_LIBRARY] {chosen.DisplayName} — {chosen.MassKg:0.##} kg{(chosen.UnitPrice > 0 ? $", {chosen.UnitPrice:#,##0} đ" : "")}");
            if (!string.IsNullOrEmpty(chosen.Note)) editor.WriteMessage($"\n   · {chosen.Note}");

            int placedCount = 0;
            while (true)
            {
                using (document.LockDocument())
                using (var transaction = document.Database.TransactionManager.StartTransaction())
                {
                    bool placed = PreviewPlacement.BuildAndPlace(document, transaction,
                        placedCount == 0 ? "\nĐiểm đặt linh kiện [Xoay90]: " : "\nĐiểm đặt tiếp theo [Xoay90] <Esc = xong>: ",
                        () => InsertItem(document.Database, transaction, chosen), out _);
                    if (!placed) break;
                    transaction.Commit();
                    placedCount++;
                }
            }
            if (placedCount > 0)
            {
                editor.WriteMessage($"\n[PART_LIBRARY] Đã đặt {placedCount} × {chosen.PartNumber}.");
                DrawingEventHub.NotifyManualChange("PART_LIBRARY");
            }
        }

        private static VendorItem? ChooseItem(List<VendorItem> items, string title)
        {
            if (items.Count == 0) return null;
            var names = items.Select(item => item.DisplayName).ToArray();
            ComponentParamsDialog.ForgetCachedField("PART_LIBRARY_ITEM", "item");
            var dialog = ComponentParamsDialog.Prompt("PART_LIBRARY_ITEM", $"Chọn mã hàng — {title}", $"{items.Count} mã.",
                ParamFieldSpec.Combo("item", "Mã hàng", names, names[0]));
            if (dialog == null) return null;
            string chosenName = dialog.GetString("item", names[0]);
            return items.FirstOrDefault(item => item.DisplayName == chosenName);
        }

        private static List<VendorItem> LoadCatalog(Editor editor)
        {
            var companyItems = new List<VendorItem>();
            try
            {
                if (!File.Exists(CompanyCatalogPath))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(CompanyCatalogPath)!);
                    File.WriteAllText(CompanyCatalogPath, VendorCatalog.SampleFileJson(), new UTF8Encoding(false));
                    editor.WriteMessage($"\n[PART_LIBRARY] Đã tạo file thư viện mẫu của công ty: {CompanyCatalogPath}");
                }
                companyItems = VendorCatalog.ParseFile(File.ReadAllText(CompanyCatalogPath)).Items;
            }
            catch (System.Exception exception) when (exception is IOException || exception is System.Text.Json.JsonException || exception is UnauthorizedAccessException)
            {
                ErrorLog.Write("PART_LIBRARY", exception);
                editor.WriteMessage($"\n[PART_LIBRARY] Lỗi đọc {CompanyCatalogPath}: {exception.Message} — chỉ dùng thư viện có sẵn.");
            }
            return VendorCatalog.Merge(VendorCatalog.BuiltInItems(), companyItems);
        }

        /// <summary>Chèn block của mã hàng tại gốc (định nghĩa block dùng chung cho mọi lần chèn cùng mã) kèm metadata hàng mua.</summary>
        private static void InsertItem(Database database, Transaction transaction, VendorItem item)
        {
            LayerHelper.EnsureLayer(database, transaction, LibraryLayer, 5);
            var definitionId = EnsureBlockDefinition(database, transaction, item);
            var reference = new BlockReference(Point3d.Origin, definitionId) { Layer = LibraryLayer };
            var referenceId = database.AppendToModelSpace(transaction, reference);

            var meta = MechanicalMetadataService.CreateMeta("PurchasedPart", item.Name, "Theo NCC", module: MechModule.MechPart, role: PartRole.Purchased,
                standard: item.Generated ? "Mã sinh theo quy tắc NCC" : "Thư viện công ty");
            meta.Vendor = item.Vendor;
            meta.VendorPartNumber = item.PartNumber;
            meta.UnitMassKg = item.MassKg;
            meta.UnitPrice = item.UnitPrice;
            if (item.Geometry == VendorGeometryKind.Rail) meta.LengthMm = item.Dimension("L");
            if (item.Geometry == VendorGeometryKind.PneumaticCylinder) meta.DiameterMm = item.Dimension("Bore");
            MechanicalMetadataService.WritePartMeta(database, transaction, referenceId, meta);
        }

        private static ObjectId EnsureBlockDefinition(Database database, Transaction transaction, VendorItem item)
        {
            string blockName = "MC_LIB_" + new string($"{item.Vendor}_{item.PartNumber}".Select(character => char.IsLetterOrDigit(character) || character == '-' ? character : '_').ToArray());
            var blockTable = (BlockTable)transaction.GetObject(database.BlockTableId, OpenMode.ForRead);
            if (blockTable.Has(blockName)) return blockTable[blockName];

            blockTable.UpgradeOpen();
            var definition = new BlockTableRecord { Name = blockName, Origin = Point3d.Origin, Comments = item.DisplayName };
            var definitionId = blockTable.Add(definition);
            transaction.AddNewlyCreatedDBObject(definition, true);
            foreach (var solid in BuildSolids(item))
            {
                solid.Layer = "0";   // theo layer của block reference
                definition.AppendEntity(solid);
                transaction.AddNewlyCreatedDBObject(solid, true);
            }
            return definitionId;
        }

        /// <summary>Khối bao của linh kiện, đặt tại gốc: đáy tại Z = 0, trục dài theo X.</summary>
        private static IEnumerable<Solid3d> BuildSolids(VendorItem item)
        {
            switch (item.Geometry)
            {
                case VendorGeometryKind.PneumaticCylinder:
                {
                    double square = item.Dimension("Square", 45), body = item.Dimension("Body", 94) + item.Dimension("Stroke", 100), rod = item.Dimension("Rod", 12);
                    yield return Box(body, square, square, new Point3d(body / 2, 0, square / 2));
                    yield return CylinderAlongX(rod / 2, rod * 2.5, new Point3d(body, 0, square / 2));   // đầu cần thò ra khi thu
                    break;
                }
                case VendorGeometryKind.LinearBlock:
                {
                    double width = item.Dimension("W", 34), height = item.Dimension("H", 28), length = item.Dimension("L", 60);
                    double gap = Math.Max(3, height * 0.15);
                    yield return Box(length, width, height - gap, new Point3d(0, 0, gap + (height - gap) / 2));
                    break;
                }
                case VendorGeometryKind.Rail:
                {
                    double width = item.Dimension("W", 15), height = item.Dimension("H", 15), length = item.Dimension("L", 500);
                    yield return Box(length, width, height, new Point3d(length / 2, 0, height / 2));
                    break;
                }
                case VendorGeometryKind.LevelingFoot:
                {
                    double baseDiameter = item.Dimension("BaseD", 80), baseHeight = item.Dimension("BaseH", 18), height = item.Dimension("H", 100), thread = item.Dimension("Thread", 12);
                    yield return CylinderAlongZ(baseDiameter / 2, baseHeight, Point3d.Origin);
                    yield return CylinderAlongZ(thread / 2, height - baseHeight, new Point3d(0, 0, baseHeight));
                    break;
                }
                case VendorGeometryKind.Caster:
                {
                    double wheelDiameter = item.Dimension("WheelD", 75), wheelWidth = item.Dimension("WheelW", 24), height = item.Dimension("H", 96), plate = item.Dimension("Plate", 68);
                    yield return Box(plate, plate, 5, new Point3d(0, 0, height - 2.5));
                    yield return Box(wheelDiameter * 0.6, wheelWidth + 8, height - wheelDiameter / 2 - 5, new Point3d(0, 0, wheelDiameter / 2 + (height - wheelDiameter / 2 - 5) / 2));
                    var wheel = CylinderAlongZ(wheelDiameter / 2, wheelWidth, new Point3d(0, 0, 0));
                    wheel.TransformBy(Matrix3d.Rotation(Math.PI / 2, Vector3d.XAxis, Point3d.Origin));
                    wheel.TransformBy(Matrix3d.Displacement(new Vector3d(0, wheelWidth / 2, wheelDiameter / 2)));
                    yield return wheel;
                    break;
                }
                case VendorGeometryKind.Cylinder:
                    yield return CylinderAlongZ(item.Dimension("D", 50) / 2, item.Dimension("L", 100), Point3d.Origin);
                    break;
                default:
                {
                    double length = item.Dimension("L", 100), width = item.Dimension("W", 100), height = item.Dimension("H", 100);
                    yield return Box(length, width, height, new Point3d(length / 2, 0, height / 2));
                    break;
                }
            }
        }

        private static Solid3d Box(double lengthX, double widthY, double heightZ, Point3d center)
        {
            var solid = new Solid3d();
            solid.CreateBox(Math.Max(0.1, lengthX), Math.Max(0.1, widthY), Math.Max(0.1, heightZ));
            solid.TransformBy(Matrix3d.Displacement(center.GetAsVector()));
            return solid;
        }

        private static Solid3d CylinderAlongZ(double radius, double height, Point3d baseCenter)
        {
            var solid = new Solid3d();
            solid.CreateFrustum(Math.Max(0.1, height), radius, radius, radius);
            solid.TransformBy(Matrix3d.Displacement(baseCenter.GetAsVector() + new Vector3d(0, 0, height / 2)));
            return solid;
        }

        private static Solid3d CylinderAlongX(double radius, double length, Point3d startCenter)
        {
            var solid = new Solid3d();
            solid.CreateFrustum(Math.Max(0.1, length), radius, radius, radius);
            solid.TransformBy(Matrix3d.Rotation(Math.PI / 2, Vector3d.YAxis, Point3d.Origin));
            solid.TransformBy(Matrix3d.Displacement(startCenter.GetAsVector() + new Vector3d(length / 2, 0, 0)));
            return solid;
        }
    }
}
