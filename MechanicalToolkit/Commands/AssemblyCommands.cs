using System;
using System.Collections.Generic;
using System.Linq;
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

namespace MechanicalToolkit
{
    /// <summary>Lắp ráp: áp mặt / đồng trục (MATE), đối xứng cả cụm (MIRROR_ASSY), mảng tròn/chữ nhật (PART_ARRAY).</summary>
    public class AssemblyCommands
    {
        // ============================================================
        // MATE — đặt chi tiết (kèm chi tiết con) theo quan hệ lắp với chi tiết đích
        // ============================================================
        [CommandMethod("MATE")]
        public void Mate()
        {
            var document = Application.DocumentManager.MdiActiveDocument;
            if (document == null) return;
            var editor = document.Editor;
            var database = document.Database;

            var modeOptions = new PromptKeywordOptions("\nKiểu lắp [MatPhang/DongTruc] <MatPhang>: ") { AllowNone = true };
            modeOptions.Keywords.Add("MatPhang");
            modeOptions.Keywords.Add("DongTruc");
            modeOptions.Keywords.Default = "MatPhang";
            var mode = editor.GetKeywords(modeOptions);
            if (mode.Status == PromptStatus.Cancel) return;
            bool coaxial = mode.Status == PromptStatus.OK && mode.StringResult == "DongTruc";

            var moving = editor.GetEntity("\nChọn chi tiết DI CHUYỂN (các chi tiết con đi theo): ");
            if (moving.Status != PromptStatus.OK) return;
            using (var lockTransaction = database.TransactionManager.StartOpenCloseTransaction())
            {
                bool locked = MechanicalMetadataService.TryReadPartMeta(lockTransaction, moving.ObjectId, out var movingMeta) && movingMeta?.Released == true;
                lockTransaction.Commit();
                if (locked)
                {
                    editor.WriteMessage("\n[MATE] Chi tiết thuộc cụm đã phát hành — mở khoá bằng PART_RELEASE trước.");
                    return;
                }
            }
            var targetPick = editor.GetEntity(new PromptEntityOptions("\nChọn chi tiết ĐÍCH <Enter = không chọn>: ") { AllowNone = true });
            if (targetPick.Status == PromptStatus.Cancel) return;
            var targetId = targetPick.Status == PromptStatus.OK && targetPick.ObjectId != moving.ObjectId ? targetPick.ObjectId : ObjectId.Null;

            double[] transform;
            if (coaxial)
            {
                editor.WriteMessage("\n  Bắt điểm CENter của hai mép tròn để xác định trục.");
                var movingFirst = editor.GetPointWcs("\nTâm thứ nhất trên trục chi tiết di chuyển: ");
                if (movingFirst.Status != PromptStatus.OK) return;
                var movingSecond = editor.GetPointWcs(new PromptPointOptions("\nTâm thứ hai (hướng trục): ") { UseBasePoint = true, BasePoint = movingFirst.UcsValue });
                if (movingSecond.Status != PromptStatus.OK) return;
                var targetFirst = editor.GetPointWcs("\nTâm thứ nhất trên trục đích (lỗ/trục): ");
                if (targetFirst.Status != PromptStatus.OK) return;
                var targetSecond = editor.GetPointWcs(new PromptPointOptions("\nTâm thứ hai trên trục đích: ") { UseBasePoint = true, BasePoint = targetFirst.UcsValue });
                if (targetSecond.Status != PromptStatus.OK) return;
                double axialOffset = AskDistance(editor, "\nDời dọc trục", 0);
                bool reverse = AskYesNo(editor, "\nĐảo chiều trục?", false);
                try { transform = AssemblyTransforms.Coaxial(ToRoute(movingFirst.Value), ToRoute(movingSecond.Value), ToRoute(targetFirst.Value), ToRoute(targetSecond.Value), axialOffset, reverse); }
                catch (ArgumentException exception) { editor.WriteMessage($"\n[MATE] {exception.Message}"); return; }
            }
            else
            {
                editor.WriteMessage("\n  Chọn 3 điểm trên mặt lắp của chi tiết di chuyển (điểm 1→2 là cạnh định hướng), rồi 3 điểm trên mặt đích.");
                var movingPoints = AskThreePoints(editor, "chi tiết di chuyển");
                if (movingPoints == null) return;
                var targetPoints = AskThreePoints(editor, "mặt đích");
                if (targetPoints == null) return;
                double offset = AskDistance(editor, "\nKhe hở giữa hai mặt", 0) * GapDirection(database, targetId, targetPoints);
                try
                {
                    transform = AssemblyTransforms.FaceToFace(movingPoints[0], movingPoints[1], movingPoints[2], targetPoints[0], targetPoints[1], targetPoints[2], offset);
                    // Kiểm tra phía: tâm chi tiết sau khi đặt phải nằm phía bên kia mặt đích so với vật đích
                    if (!PlacedOnOppositeSide(database, moving.ObjectId, targetId, transform, targetPoints))
                        transform = AssemblyTransforms.FaceToFace(movingPoints[0], movingPoints[1], movingPoints[2], targetPoints[0], targetPoints[1], targetPoints[2], offset, flipMovingNormal: true);
                }
                catch (ArgumentException exception) { editor.WriteMessage($"\n[MATE] {exception.Message}"); return; }
            }

            bool attachToTarget = !targetId.IsNull && AskYesNo(editor, "\nGắn chi tiết di chuyển làm con của chi tiết đích (đi theo khi đích dời)?", true);
            int movedCount;
            using (document.LockDocument())
            using (var transaction = database.TransactionManager.StartTransaction())
            {
                PartDirtyTracker.Suspended = true;
                try
                {
                    var tree = PartTreeService.ScanDrawing(database, transaction);
                    var cluster = CollectCluster(tree, new[] { moving.ObjectId });
                    var entityIds = cluster.Count > 0 ? cluster.Select(node => node.Ref).ToList() : new List<ObjectId> { moving.ObjectId };
                    var matrix = new Matrix3d(transform);
                    foreach (var entityId in entityIds) TransformInPlace(database, transaction, entityId, matrix);
                    movedCount = entityIds.Count;
                    if (attachToTarget)
                    {
                        if (PartTreeService.AssignParent(database, transaction, moving.ObjectId, targetId, out string message))
                            editor.WriteMessage($"\n   {message}");
                        else
                            editor.WriteMessage($"\n   ! Không gắn cha: {message}");
                    }
                    transaction.Commit();
                }
                finally
                {
                    PartDirtyTracker.Suspended = false;
                }
            }
            editor.WriteMessage($"\n[MATE] Đã đặt {movedCount} cấu kiện theo quan hệ {(coaxial ? "đồng trục" : "áp mặt")}.");
            DrawingEventHub.NotifyManualChange("MATE");
        }

        // ============================================================
        // MIRROR_ASSY — đối xứng cả cụm, giữ metadata, bu lông vẫn ren phải
        // ============================================================
        [CommandMethod("MIRROR_ASSY", CommandFlags.UsePickSet)]
        public void MirrorAssembly()
        {
            var document = Application.DocumentManager.MdiActiveDocument;
            if (document == null) return;
            var editor = document.Editor;
            var picked = SelectParts(editor, "\nChọn cụm cần đối xứng (chi tiết con tự đi kèm): ");
            if (picked == null) return;

            var first = editor.GetPointWcs("\nĐiểm thứ nhất của đường đối xứng (mặt phẳng vuông góc mặt UCS hiện hành): ");
            if (first.Status != PromptStatus.OK) return;
            var second = editor.GetPointWcs(new PromptPointOptions("\nĐiểm thứ hai: ") { UseBasePoint = true, BasePoint = first.UcsValue });
            if (second.Status != PromptStatus.OK) return;
            var ucsZ = UcsHelper.UcsZ(editor);
            var lineDirection = second.Value - first.Value;
            var planeNormal = lineDirection.CrossProduct(ucsZ);
            if (planeNormal.Length < 1e-9)
            {
                editor.WriteMessage("\n[MIRROR_ASSY] Hai điểm trùng nhau.");
                return;
            }
            var reflection = AssemblyTransforms.Reflection(ToRoute(first.Value), ToRoute(planeNormal.GetNormal()));
            bool markHanded = AskYesNo(editor, "\nĐánh dấu chi tiết gia công là bản đối xứng (ĐX) trong BOM?", true);

            int created = CopyClusters(document, picked, new List<double[]> { reflection }, detachFromOutside: true, mirror: true, markHanded, out var warnings);
            foreach (var warning in warnings) editor.WriteMessage($"\n   ! {warning}");
            editor.WriteMessage($"\n[MIRROR_ASSY] Đã tạo bản đối xứng {created} cấu kiện (cụm mới, mã mới). Bu lông/linh kiện block giữ ren phải.");
        }

        // ============================================================
        // PART_ARRAY — mảng tròn (bu lông trên bích) hoặc chữ nhật (lưới lỗ trên tấm)
        // ============================================================
        [CommandMethod("PART_ARRAY", CommandFlags.UsePickSet)]
        public void PartArray()
        {
            var document = Application.DocumentManager.MdiActiveDocument;
            if (document == null) return;
            var editor = document.Editor;
            var picked = SelectParts(editor, "\nChọn chi tiết mẫu (vd đường tròn lỗ từ HOLE_GEN — bu lông con đi kèm): ");
            if (picked == null) return;

            var dlg = MechanicalToolkit.UI.ComponentParamsDialog.Prompt("PART_ARRAY",
                "Nhân bản cụm chi tiết (PART_ARRAY)",
                "Chọn kiểu mảng tròn hoặc chữ nhật và nhập thông số trên một hộp thoại",
                MechanicalToolkit.UI.ParamFieldSpec.Combo("arrayMode", "Kiểu mảng", new[] { "Mảng tròn (Polar)", "Mảng chữ nhật (Rectangular)" }, "Mảng tròn (Polar)"),
                MechanicalToolkit.UI.ParamFieldSpec.Num("count", "Tổng số vị trí (kể cả mẫu)", 4, "cái"),
                MechanicalToolkit.UI.ParamFieldSpec.Num("totalAngle", "Góc rải (360 = đều kín vòng)", 360, "°"),
                MechanicalToolkit.UI.ParamFieldSpec.Num("cols", "Số cột (theo trục X UCS)", 2, "cột"),
                MechanicalToolkit.UI.ParamFieldSpec.Num("rows", "Số hàng (theo trục Y UCS)", 1, "hàng"),
                MechanicalToolkit.UI.ParamFieldSpec.Num("colSpacing", "Khoảng cách cột", 100),
                MechanicalToolkit.UI.ParamFieldSpec.Num("rowSpacing", "Khoảng cách hàng", 100));
            if (dlg == null) return;

            var ucs = editor.CurrentUserCoordinateSystem;
            List<double[]> transforms;
            if (dlg.GetString("arrayMode").Contains("chữ nhật"))
            {
                int columns = Math.Max(1, dlg.GetInt("cols", 2));
                int rows = Math.Max(1, dlg.GetInt("rows", 1));
                double columnSpacing = dlg.GetDouble("colSpacing", 100);
                double rowSpacing = dlg.GetDouble("rowSpacing", 100);
                transforms = AssemblyTransforms.RectangularArray(ToRoute(Vector3d.XAxis.TransformBy(ucs)), columns, columnSpacing,
                    ToRoute(Vector3d.YAxis.TransformBy(ucs)), rows, rowSpacing);
            }
            else
            {
                var center = editor.GetPointWcs("\nChọn tâm mảng (tâm bích): ");
                if (center.Status != PromptStatus.OK) return;
                int count = Math.Max(2, dlg.GetInt("count", 4));
                double totalAngle = dlg.GetDouble("totalAngle", 360);
                transforms = AssemblyTransforms.PolarArray(ToRoute(center.Value), ToRoute(UcsHelper.UcsZ(editor)), count, totalAngle);
            }
            if (transforms.Count == 0) return;

            int created = CopyClusters(document, picked, transforms, detachFromOutside: false, mirror: false, markHanded: false, out var warnings);
            foreach (var warning in warnings.Distinct().Take(20)) editor.WriteMessage($"\n   ! {warning}");
            editor.WriteMessage($"\n[PART_ARRAY] Đã tạo {transforms.Count} bản × cụm mẫu = {created} cấu kiện. Lỗ được khoan thật vào tấm tại vị trí mới.");
        }

        // ------------------------------------------------------------ dùng chung
        private static ObjectId[]? SelectParts(Editor editor, string message)
        {
            var implied = editor.SelectImplied();
            if (implied.Status == PromptStatus.OK && implied.Value != null && implied.Value.Count > 0) return implied.Value.GetObjectIds();
            var selection = editor.GetSelection(new PromptSelectionOptions { MessageForAdding = message });
            return selection.Status == PromptStatus.OK ? selection.Value.GetObjectIds() : null;
        }

        private static List<PartTree<ObjectId>.Node> CollectCluster(PartTree<ObjectId> tree, IEnumerable<ObjectId> pickedIds)
        {
            var picked = new HashSet<ObjectId>(pickedIds);
            var result = new List<PartTree<ObjectId>.Node>();
            var seen = new HashSet<ObjectId>();
            foreach (var node in tree.All.Where(node => picked.Contains(node.Ref)))
            {
                foreach (var member in new[] { node }.Concat(tree.GetDescendants(node.Meta.PartId)))
                    if (!member.Ref.IsErased && seen.Add(member.Ref)) result.Add(member);
            }
            return result;
        }

        /// <summary>
        /// Sao chép các cụm đã chọn theo từng phép biến đổi. Lỗ (Hole) có tấm cha nằm ngoài cụm được KHOAN LẠI vào tấm tại vị trí mới;
        /// block (bu lông, linh kiện) khi đối xứng được đặt lại để không thành ren trái.
        /// </summary>
        private static int CopyClusters(Document document, ObjectId[] pickedIds, List<double[]> transforms, bool detachFromOutside, bool mirror, bool markHanded, out List<string> warnings)
        {
            warnings = new List<string>();
            var database = document.Database;
            int createdCount = 0;
            using (document.LockDocument())
            using (var transaction = database.TransactionManager.StartTransaction())
            {
                PartDirtyTracker.Suspended = true;
                try
                {
                    var tree = PartTreeService.ScanDrawing(database, transaction);
                    var cluster = CollectCluster(tree, pickedIds);
                    if (cluster.Count == 0)
                    {
                        warnings.Add("Không có cấu kiện mang metadata trong vùng chọn.");
                        return 0;
                    }
                    var clusterPartIds = new HashSet<string>(cluster.Select(node => node.Meta.PartId));
                    var modelSpaceId = SymbolUtilityServices.GetBlockModelSpaceId(database);

                    foreach (var transform in transforms)
                    {
                        var matrix = new Matrix3d(transform);
                        var copies = PartHierarchy.RemapForCopy(cluster.Select(node => node.Meta).ToList(), cluster[0].Meta.PartId, detachFromOutside);
                        bool IsRecutHole(int index) => !mirror && cluster[index].Meta.Category == "Hole" && !clusterPartIds.Contains(cluster[index].Meta.ParentId);

                        var cloneIndexes = Enumerable.Range(0, cluster.Count).Where(index => !IsRecutHole(index)).ToList();
                        var mapping = new IdMapping();
                        if (cloneIndexes.Count > 0)
                            database.DeepCloneObjects(new ObjectIdCollection(cloneIndexes.Select(index => cluster[index].Ref).ToArray()), modelSpaceId, mapping, false);

                        for (int index = 0; index < cluster.Count; index++)
                        {
                            var source = cluster[index];
                            var copyMeta = copies[index];
                            ObjectId newId;
                            if (IsRecutHole(index))
                            {
                                newId = RecutHole(database, transaction, tree, source, transform, warnings);
                                if (newId.IsNull) continue;
                                MechanicalMetadataService.TryReadPartMeta(transaction, newId, out var cutMeta);
                                if (cutMeta != null)
                                {
                                    cutMeta.PartId = copyMeta.PartId;
                                    cutMeta.ParentId = copyMeta.ParentId;
                                    cutMeta.AssemblyId = copyMeta.AssemblyId;
                                    cutMeta.RootAssemblyId = copyMeta.RootAssemblyId;
                                    MechanicalMetadataService.WritePartMeta(database, transaction, newId, cutMeta, resyncParent: true);
                                }
                                createdCount++;
                                continue;
                            }

                            if (!mapping.Contains(source.Ref) || !mapping[source.Ref].IsCloned) continue;
                            newId = mapping[source.Ref].Value;
                            var entity = (Entity)transaction.GetObject(newId, OpenMode.ForWrite);
                            var appliedMatrix = matrix;
                            if (mirror && entity is BlockReference blockReference)
                            {
                                var original = blockReference.BlockTransform;
                                var proper = new Matrix3d(AssemblyTransforms.MirrorKeepingHandedness(transform, original.ToArray()));
                                appliedMatrix = proper * original.Inverse();
                            }
                            entity.TransformBy(appliedMatrix);

                            var origin = new Point3d(copyMeta.AxisOriginX, copyMeta.AxisOriginY, copyMeta.AxisOriginZ).TransformBy(appliedMatrix);
                            var direction = new Vector3d(copyMeta.AxisDirX, copyMeta.AxisDirY, copyMeta.AxisDirZ).TransformBy(appliedMatrix);
                            copyMeta.AxisOriginX = origin.X; copyMeta.AxisOriginY = origin.Y; copyMeta.AxisOriginZ = origin.Z;
                            if (direction.Length > 1e-9)
                            {
                                direction = direction.GetNormal();
                                copyMeta.AxisDirX = direction.X; copyMeta.AxisDirY = direction.Y; copyMeta.AxisDirZ = direction.Z;
                            }
                            if (copyMeta.PlacementMatrix.Length == 16)
                                copyMeta.PlacementMatrix = (appliedMatrix * new Matrix3d(copyMeta.PlacementMatrix)).ToArray();
                            if (mirror && markHanded && copyMeta.Role == PartRole.Fabricated && copyMeta.Category != "FrameMember" && !copyMeta.Spec.EndsWith("(ĐX)"))
                            {
                                copyMeta.Spec += " (ĐX)";
                                copyMeta.PartNumber = string.IsNullOrEmpty(copyMeta.PartNumber) ? string.Empty : copyMeta.PartNumber + "-ĐX";
                            }
                            MechanicalMetadataService.WritePartMeta(database, transaction, newId, copyMeta, resyncParent: true);
                            createdCount++;
                        }
                    }
                    transaction.Commit();
                }
                finally
                {
                    PartDirtyTracker.Suspended = false;
                }
            }
            DrawingEventHub.NotifyManualChange(mirror ? "MIRROR_ASSY" : "PART_ARRAY");
            return createdCount;
        }

        /// <summary>Khoan lại lỗ mẫu tại vị trí mới vào các khối đặc nằm trên trục lỗ (tấm cha + các tấm xếp chồng).</summary>
        private static ObjectId RecutHole(Database database, Transaction transaction, PartTree<ObjectId> tree, PartTree<ObjectId>.Node holeNode, double[] transform, List<string> warnings)
        {
            var meta = holeNode.Meta;
            var thread = MechanicalStandardsCatalog.FindThread((int)Math.Round(meta.SectionSizeMm));
            if (thread == null)
            {
                warnings.Add($"Lỗ {meta.Spec}: thiếu cỡ ren trong metadata — không khoan lại được.");
                return ObjectId.Null;
            }
            var kind = meta.Standard.Contains("261") ? HoleKind.Tapped : meta.Standard.Contains("974") ? HoleKind.Counterbore : HoleKind.Clearance;
            var planned = FastenerStackPlanner.PlanHole(thread, kind);
            var spec = new HoleSpec
            {
                Thread = thread, Kind = kind, DrillDiameter = meta.DiameterMm > 0 ? meta.DiameterMm : planned.DrillDiameter,
                CounterboreDiameter = planned.CounterboreDiameter, CounterboreDepth = planned.CounterboreDepth, Label = meta.Spec
            };
            var matrix = new Matrix3d(transform);
            var entry = new Point3d(meta.AxisOriginX, meta.AxisOriginY, meta.AxisOriginZ).TransformBy(matrix);
            var axis = new Vector3d(meta.AxisDirX, meta.AxisDirY, meta.AxisDirZ).TransformBy(matrix);
            if (axis.Length < 1e-9) axis = Vector3d.ZAxis;
            axis = axis.GetNormal();

            // Khối nằm trên trục lỗ: lấy mẫu dọc trục trong phạm vi chiều dày kẹp (tối thiểu 1 mm)
            double depth = Math.Max(1, meta.LengthMm + meta.StationMm);
            var samples = Enumerable.Range(0, 6).Select(step => entry - axis * (depth * (step + 0.5) / 6)).ToList();
            var targets = new List<ObjectId>();
            var modelSpace = (BlockTableRecord)transaction.GetObject(SymbolUtilityServices.GetBlockModelSpaceId(database), OpenMode.ForRead);
            foreach (ObjectId entityId in modelSpace)
            {
                if (transaction.GetObject(entityId, OpenMode.ForRead) is not Solid3d solid) continue;
                try
                {
                    var bounds = solid.GeometricExtents;
                    if (samples.Any(point => point.X >= bounds.MinPoint.X - 0.01 && point.X <= bounds.MaxPoint.X + 0.01 &&
                                             point.Y >= bounds.MinPoint.Y - 0.01 && point.Y <= bounds.MaxPoint.Y + 0.01 &&
                                             point.Z >= bounds.MinPoint.Z - 0.01 && point.Z <= bounds.MaxPoint.Z + 0.01))
                        targets.Add(entityId);
                }
                catch (Autodesk.AutoCAD.Runtime.Exception) { }
            }
            if (targets.Count == 0)
            {
                warnings.Add($"Vị trí mới của lỗ {meta.Spec} không nằm trên tấm nào — bỏ qua.");
                return ObjectId.Null;
            }
            var result = HoleBoltEngine.CutHole(database, transaction, targets, entry, axis, spec, kind == HoleKind.Tapped ? meta.LengthMm : 0, spec.Label);
            warnings.AddRange(result.Warnings);
            return result.MarkerId;
        }

        private static void TransformInPlace(Database database, Transaction transaction, ObjectId entityId, Matrix3d matrix)
        {
            if (entityId.IsErased || transaction.GetObject(entityId, OpenMode.ForWrite) is not Entity entity) return;
            entity.TransformBy(matrix);
            MechanicalMetadataService.UpdatePartMeta(database, transaction, entityId, meta =>
            {
                var origin = new Point3d(meta.AxisOriginX, meta.AxisOriginY, meta.AxisOriginZ).TransformBy(matrix);
                var direction = new Vector3d(meta.AxisDirX, meta.AxisDirY, meta.AxisDirZ).TransformBy(matrix);
                meta.AxisOriginX = origin.X; meta.AxisOriginY = origin.Y; meta.AxisOriginZ = origin.Z;
                if (direction.Length > 1e-9)
                {
                    direction = direction.GetNormal();
                    meta.AxisDirX = direction.X; meta.AxisDirY = direction.Y; meta.AxisDirZ = direction.Z;
                }
                if (meta.PlacementMatrix.Length == 16) meta.PlacementMatrix = (matrix * new Matrix3d(meta.PlacementMatrix)).ToArray();
            }, resyncParent: true);
        }

        /// <summary>+1 nếu thân chi tiết đích nằm phía âm của pháp tuyến 3 điểm (khe hở dời theo +pháp tuyến), −1 nếu ngược lại.</summary>
        private static double GapDirection(Database database, ObjectId targetId, RoutePoint[] targetPoints)
        {
            if (targetId.IsNull) return 1;
            using var readTransaction = database.TransactionManager.StartOpenCloseTransaction();
            if (readTransaction.GetObject(targetId, OpenMode.ForRead) is not Entity targetEntity) return 1;
            try
            {
                var bounds = targetEntity.GeometricExtents;
                var center = new RoutePoint((bounds.MinPoint.X + bounds.MaxPoint.X) / 2, (bounds.MinPoint.Y + bounds.MaxPoint.Y) / 2, (bounds.MinPoint.Z + bounds.MaxPoint.Z) / 2);
                var normal = (targetPoints[1] - targetPoints[0]).Cross(targetPoints[2] - targetPoints[0]).Normalized();
                return (center - targetPoints[0]).Dot(normal) > 0 ? -1 : 1;
            }
            catch (Autodesk.AutoCAD.Runtime.Exception) { return 1; }
        }

        /// <summary>Chi tiết sau khi đặt phải nằm phía bên kia mặt lắp so với thân chi tiết đích (không xuyên vào nhau).</summary>
        private static bool PlacedOnOppositeSide(Database database, ObjectId movingId, ObjectId targetId, double[] transform, RoutePoint[] targetPoints)
        {
            if (targetId.IsNull) return true;
            using var readTransaction = database.TransactionManager.StartOpenCloseTransaction();
            if (readTransaction.GetObject(movingId, OpenMode.ForRead) is not Entity movingEntity ||
                readTransaction.GetObject(targetId, OpenMode.ForRead) is not Entity targetEntity) return true;
            RoutePoint CenterOf(Entity entity)
            {
                var bounds = entity.GeometricExtents;
                return new RoutePoint((bounds.MinPoint.X + bounds.MaxPoint.X) / 2, (bounds.MinPoint.Y + bounds.MaxPoint.Y) / 2, (bounds.MinPoint.Z + bounds.MaxPoint.Z) / 2);
            }
            try
            {
                var placedCenter = AssemblyTransforms.Apply(transform, CenterOf(movingEntity));
                var targetCenter = CenterOf(targetEntity);
                var targetNormal = (targetPoints[1] - targetPoints[0]).Cross(targetPoints[2] - targetPoints[0]).Normalized();
                double placedSide = (placedCenter - targetPoints[0]).Dot(targetNormal);
                double targetSide = (targetCenter - targetPoints[0]).Dot(targetNormal);
                return Math.Abs(targetSide) < 1e-6 || placedSide * targetSide <= 0;
            }
            catch (Autodesk.AutoCAD.Runtime.Exception) { return true; }
        }

        private static RoutePoint[]? AskThreePoints(Editor editor, string label)
        {
            var points = new RoutePoint[3];
            Point3d? previous = null;
            for (int index = 0; index < 3; index++)
            {
                var options = new PromptPointOptions($"\nĐiểm {index + 1} trên mặt {label}: ");
                if (previous.HasValue) { options.UseBasePoint = true; options.BasePoint = previous.Value; }
                var answer = editor.GetPointWcs(options);
                if (answer.Status != PromptStatus.OK) return null;
                points[index] = ToRoute(answer.Value);
                previous = answer.UcsValue;
            }
            return points;
        }

        private static double AskDistance(Editor editor, string message, double defaultValue)
        {
            var answer = editor.GetDouble(new PromptDoubleOptions($"{message} <{defaultValue:0.###}>: ") { AllowNone = true, DefaultValue = defaultValue, UseDefaultValue = true });
            return answer.Status == PromptStatus.OK ? answer.Value : defaultValue;
        }

        private static int AskCount(Editor editor, string message, int defaultValue)
        {
            var answer = editor.GetInteger(new PromptIntegerOptions($"{message} <{defaultValue}>: ") { AllowNone = true, AllowZero = false, AllowNegative = false, DefaultValue = defaultValue, UseDefaultValue = true });
            return answer.Status == PromptStatus.OK ? answer.Value : defaultValue;
        }

        private static bool AskYesNo(Editor editor, string message, bool defaultValue)
        {
            var options = new PromptKeywordOptions($"{message} [Co/Khong] <{(defaultValue ? "Co" : "Khong")}>: ") { AllowNone = true };
            options.Keywords.Add("Co");
            options.Keywords.Add("Khong");
            options.Keywords.Default = defaultValue ? "Co" : "Khong";
            var answer = editor.GetKeywords(options);
            return answer.Status == PromptStatus.OK ? answer.StringResult == "Co" : defaultValue;
        }

        private static RoutePoint ToRoute(Point3d point) => new(point.X, point.Y, point.Z);
        private static RoutePoint ToRoute(Vector3d vector) => new(vector.X, vector.Y, vector.Z);
    }
}
