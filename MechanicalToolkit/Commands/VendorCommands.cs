using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using AutoCAD.Shared.Events;
using AutoCAD.Shared.Extensions;
using AutoCAD.Shared.Persistence;
using Cad.Contracts.Common;
using Cad.Geometry.Mechanical;
using MechanicalToolkit.UI;
using ParamFieldSpec = MechanicalToolkit.UI.ParamFieldSpec;

namespace MechanicalToolkit
{
    /// <summary>Hàng mua ngoài (động cơ, xi lanh, ray dẫn hướng… tải STEP từ nhà cung cấp): nhập STEP và gắn thông tin mua hàng.</summary>
    public class VendorCommands
    {
        // ============================================================
        // PART_IMPORT_STEP — nhập file STEP rồi gắn thông tin hàng mua
        // ============================================================
        [CommandMethod("PART_IMPORT_STEP")]
        public void PartImportStep()
        {
            var document = Application.DocumentManager.MdiActiveDocument;
            if (document == null) return;
            var editor = document.Editor;
            var database = document.Database;

            var openDialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Chọn file STEP của nhà cung cấp",
                Filter = "STEP (*.stp;*.step)|*.stp;*.step|Tất cả (*.*)|*.*"
            };
            if (openDialog.ShowDialog() != true) return;
            string stepPath = openDialog.FileName;

            long handleSeedBefore = database.Handseed.Value;
            object previousFileDialog = Application.GetSystemVariable("FILEDIA");
            try
            {
                Application.SetSystemVariable("FILEDIA", 0);
                editor.Command("_.IMPORT", stepPath);
            }
            catch (System.Exception exception)
            {
                editor.WriteMessage($"\n[PART_IMPORT_STEP] Lệnh IMPORT lỗi: {exception.Message}");
                return;
            }
            finally
            {
                Application.SetSystemVariable("FILEDIA", previousFileDialog);
            }

            var importedIds = new List<ObjectId>();
            using (var readTransaction = database.TransactionManager.StartOpenCloseTransaction())
            {
                var modelSpace = (BlockTableRecord)readTransaction.GetObject(SymbolUtilityServices.GetBlockModelSpaceId(database), OpenMode.ForRead);
                foreach (ObjectId entityId in modelSpace)
                    if (entityId.Handle.Value >= handleSeedBefore) importedIds.Add(entityId);
                readTransaction.Commit();
            }

            if (importedIds.Count == 0)
            {
                editor.WriteMessage("\n[PART_IMPORT_STEP] AutoCAD đang dịch file STEP ở chế độ nền. Khi mô hình hiện ra, chạy PART_TAG_VENDOR và chọn khối vừa nhập.");
                return;
            }
            editor.WriteMessage($"\n[PART_IMPORT_STEP] Đã nhập {importedIds.Count} đối tượng từ {Path.GetFileName(stepPath)}.");
            TagVendor(document, importedIds.ToArray(), Path.GetFileNameWithoutExtension(stepPath));
        }

        // ============================================================
        // PART_TAG_VENDOR — gắn nhà cung cấp, mã hàng, khối lượng, đơn giá
        // ============================================================
        [CommandMethod("PART_TAG_VENDOR", CommandFlags.UsePickSet)]
        public void PartTagVendor()
        {
            var document = Application.DocumentManager.MdiActiveDocument;
            if (document == null) return;
            var editor = document.Editor;

            ObjectId[]? selectedIds = null;
            var implied = editor.SelectImplied();
            if (implied.Status == PromptStatus.OK && implied.Value != null && implied.Value.Count > 0) selectedIds = implied.Value.GetObjectIds();
            if (selectedIds == null)
            {
                var selection = editor.GetSelection(new PromptSelectionOptions { MessageForAdding = "\nChọn linh kiện mua ngoài (khối 3D / block): " });
                if (selection.Status != PromptStatus.OK) return;
                selectedIds = selection.Value.GetObjectIds();
            }
            TagVendor(document, selectedIds, string.Empty);
        }

        private static void TagVendor(Document document, ObjectId[] entityIds, string suggestedName)
        {
            var editor = document.Editor;
            var database = document.Database;

            // Gợi ý từ metadata sẵn có (gắn lại để sửa thông tin)
            MechanicalPartMeta? existingMeta = null;
            double solidVolumeMm3 = 0;
            using (var readTransaction = database.TransactionManager.StartOpenCloseTransaction())
            {
                foreach (var entityId in entityIds)
                {
                    if (existingMeta == null && MechanicalMetadataService.TryReadPartMeta(readTransaction, entityId, out var meta)) existingMeta = meta;
                    solidVolumeMm3 += MeasureSolidVolume(readTransaction, entityId, Matrix3d.Identity, 0);
                }
                readTransaction.Commit();
            }
            foreach (var fieldKey in new[] { "spec", "vendor", "code", "mass", "price", "material" })
                ComponentParamsDialog.ForgetCachedField("PART_TAG_VENDOR", fieldKey);

            var dialog = ComponentParamsDialog.Prompt(
                "PART_TAG_VENDOR",
                "Gắn Thông Tin Hàng Mua Ngoài (PART_TAG_VENDOR)",
                solidVolumeMm3 > 0
                    ? $"Thể tích khối đo được: {solidVolumeMm3 / 1000.0:0.#} cm³. Khối lượng 0 = tính theo vật liệu (mô hình STEP thường rỗng/đơn giản hóa — nên nhập theo catalog)."
                    : "Không có khối 3D — hãy nhập khối lượng theo catalog.",
                ParamFieldSpec.Str("spec", "Tên / quy cách", existingMeta?.Spec ?? suggestedName),
                ParamFieldSpec.Str("vendor", "Nhà cung cấp", existingMeta?.Vendor ?? string.Empty),
                ParamFieldSpec.Str("code", "Mã hàng NCC", existingMeta?.VendorPartNumber ?? string.Empty),
                ParamFieldSpec.Str("material", "Vật liệu (để tính KL nếu trống)", existingMeta?.Material ?? "Thép SS400"),
                ParamFieldSpec.Num("mass", "Khối lượng 1 chiếc (0 = tính)", existingMeta?.UnitMassKg ?? 0.0, "kg"),
                ParamFieldSpec.Num("price", "Đơn giá", existingMeta?.UnitPrice ?? 0.0, "VNĐ"),
                ParamFieldSpec.Check("group", "Gộp các đối tượng chọn thành 1 block (1 dòng BOM)", entityIds.Length > 1));
            if (dialog == null) return;

            string specification = dialog.GetString("spec", suggestedName).Trim();
            if (string.IsNullOrEmpty(specification)) specification = "Linh kiện mua ngoài";
            string material = dialog.GetString("material", "Thép SS400").Trim();
            double unitMass = Math.Max(0, dialog.GetDouble("mass", 0));
            bool massComputed = false;
            if (unitMass <= 0 && solidVolumeMm3 > 0)
            {
                double density = MechanicalStandardsCatalog.ResolveDensity(material);
                unitMass = Math.Round(solidVolumeMm3 * 1e-9 * density / (dialog.GetBool("group", true) || entityIds.Length == 1 ? 1 : entityIds.Length), 3);
                massComputed = true;
            }

            using (document.LockDocument())
            using (var transaction = database.TransactionManager.StartTransaction())
            {
                var targetIds = entityIds;
                if (dialog.GetBool("group", entityIds.Length > 1) && entityIds.Length > 1)
                    targetIds = new[] { GroupIntoBlock(database, transaction, entityIds, specification) };

                foreach (var targetId in targetIds)
                {
                    var meta = existingMeta != null && targetIds.Length == 1 && MechanicalMetadataService.TryReadPartMeta(transaction, targetId, out var current) && current != null
                        ? current
                        : MechanicalMetadataService.CreateMeta("PurchasedPart", specification, material, module: MechModule.MechPart, role: PartRole.Purchased);
                    meta.Spec = specification;
                    meta.Material = material;
                    meta.Role = PartRole.Purchased;
                    meta.Vendor = dialog.GetString("vendor", string.Empty).Trim();
                    meta.VendorPartNumber = dialog.GetString("code", string.Empty).Trim();
                    meta.UnitMassKg = unitMass;
                    meta.UnitPrice = Math.Max(0, dialog.GetDouble("price", 0));
                    if (transaction.GetObject(targetId, OpenMode.ForRead) is Entity entity)
                    {
                        try
                        {
                            var bounds = entity.GeometricExtents;
                            meta.AxisOriginX = bounds.MinPoint.X; meta.AxisOriginY = bounds.MinPoint.Y; meta.AxisOriginZ = bounds.MinPoint.Z;
                        }
                        catch (Autodesk.AutoCAD.Runtime.Exception) { }
                    }
                    MechanicalMetadataService.WritePartMeta(database, transaction, targetId, meta);
                }
                transaction.Commit();
                editor.WriteMessage($"\n[PART_TAG_VENDOR] {specification}: {targetIds.Length} cấu kiện mua ngoài, {unitMass:0.###} kg/chiếc{(massComputed ? " (tính từ thể tích)" : "")}.");
            }
            DrawingEventHub.NotifyManualChange("PART_TAG_VENDOR");
        }

        private static double MeasureSolidVolume(Transaction transaction, ObjectId entityId, Matrix3d transform, int depth)
        {
            if (depth > 4) return 0;
            var entity = transaction.GetObject(entityId, OpenMode.ForRead);
            if (entity is Solid3d solid)
            {
                try
                {
                    double scale = transform.GetScale();
                    return solid.MassProperties.Volume * scale * scale * scale;
                }
                catch (Autodesk.AutoCAD.Runtime.Exception) { return 0; }
            }
            if (entity is BlockReference blockReference)
            {
                double total = 0;
                var definition = (BlockTableRecord)transaction.GetObject(blockReference.BlockTableRecord, OpenMode.ForRead);
                foreach (ObjectId childId in definition) total += MeasureSolidVolume(transaction, childId, transform * blockReference.BlockTransform, depth + 1);
                return total;
            }
            return 0;
        }

        /// <summary>Gom các đối tượng thành một block (gốc = góc dưới-trái hộp bao) để linh kiện là một dòng BOM, chọn/di chuyển một lần.</summary>
        private static ObjectId GroupIntoBlock(Database database, Transaction transaction, ObjectId[] entityIds, string name)
        {
            var bounds = new Extents3d();
            bool hasBounds = false;
            var entities = new List<Entity>();
            foreach (var entityId in entityIds)
            {
                if (transaction.GetObject(entityId, OpenMode.ForWrite) is not Entity entity) continue;
                entities.Add(entity);
                try { var entityBounds = entity.GeometricExtents; if (hasBounds) bounds.AddExtents(entityBounds); else { bounds = entityBounds; hasBounds = true; } }
                catch (Autodesk.AutoCAD.Runtime.Exception) { }
            }
            var basePoint = hasBounds ? bounds.MinPoint : Point3d.Origin;

            var blockTable = (BlockTable)transaction.GetObject(database.BlockTableId, OpenMode.ForWrite);
            string baseName = "MC_VENDOR_" + new string(name.Select(character => char.IsLetterOrDigit(character) || character == '-' || character == '_' ? character : '_').ToArray());
            string blockName = baseName;
            for (int suffix = 2; blockTable.Has(blockName); suffix++) blockName = $"{baseName}_{suffix}";

            var definition = new BlockTableRecord { Name = blockName, Origin = Point3d.Origin };
            var definitionId = blockTable.Add(definition);
            transaction.AddNewlyCreatedDBObject(definition, true);
            var toLocal = Matrix3d.Displacement(Point3d.Origin - basePoint);
            var mapping = new IdMapping();
            database.DeepCloneObjects(new ObjectIdCollection(entities.Select(entity => entity.ObjectId).ToArray()), definitionId, mapping, false);
            foreach (IdPair idPair in mapping)
            {
                if (!idPair.IsCloned || !idPair.IsPrimary) continue;
                if (transaction.GetObject(idPair.Value, OpenMode.ForWrite) is Entity clone) clone.TransformBy(toLocal);
            }
            foreach (var entity in entities) entity.Erase();

            var reference = new BlockReference(basePoint, definitionId);
            return database.AppendToModelSpace(transaction, reference);
        }
    }
}
