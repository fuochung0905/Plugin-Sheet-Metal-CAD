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
using MechanicalToolkit.UI;
using ParamFieldSpec = MechanicalToolkit.UI.ParamFieldSpec;

namespace MechanicalToolkit
{
    /// <summary>PIPE_ROUTE — dựng tuyến ống hàn 3D: ống thẳng cắt đúng chiều dài + co LR tự động tại các góc.</summary>
    public class PipeRouteCommands
    {
        private static readonly string[] PipeSizes = MechanicalStandardsCatalog.Pipes.Select(pipe => $"DN{pipe.Dn}").ToArray();

        [CommandMethod("PIPE_ROUTE")]
        public void PipeRoute()
        {
            var document = Application.DocumentManager.MdiActiveDocument;
            if (document == null) return;
            var editor = document.Editor;
            if (!DrawingUnitsGuard.Confirm(document)) return;

            var dialog = ComponentParamsDialog.Prompt(
                "PIPE_ROUTE",
                "Tuyến Ống Hàn 3D (PIPE_ROUTE)",
                "Pick các điểm góc tuyến (hoặc chọn polyline/3D polyline). Co bán kính lớn LR theo ASME B16.9; ống thẳng trừ khoảng tâm-đầu co và khe hàn.",
                ParamFieldSpec.Combo("dn", "Cỡ ống SCH40", PipeSizes, "DN50"),
                ParamFieldSpec.Str("material", "Vật liệu ống", "Thép A106B"),
                ParamFieldSpec.Str("fittingMaterial", "Vật liệu co", "Thép A234 WPB"),
                ParamFieldSpec.Num("weldGap", "Khe hàn chân mỗi mối", 2.0),
                ParamFieldSpec.Check("solid", "Dựng khối 3D", true));
            if (dialog == null) return;

            var pipe = MechanicalStandardsCatalog.ParsePipe(dialog.GetString("dn", "DN50")) ?? MechanicalStandardsCatalog.FindPipe(50)!;
            string pipeMaterial = dialog.GetString("material", "Thép A106B");
            string fittingMaterial = dialog.GetString("fittingMaterial", "Thép A234 WPB");
            double weldGap = Math.Max(0, dialog.GetDouble("weldGap", 2.0));
            bool buildSolids = dialog.GetBool("solid", true);

            var routePointsWcs = AskRoutePoints(document);
            if (routePointsWcs == null || routePointsWcs.Count < 2) return;

            var plan = PipeRoutePlanner.Plan(routePointsWcs.Select(point => new RoutePoint(point.X, point.Y, point.Z)).ToList(), pipe, weldGap);
            foreach (var warning in plan.Warnings)
            {
                editor.WriteMessage($"\n  ! {warning}");
                WarningCenter.Add("PIPE_ROUTE", warning);
            }
            if (plan.Segments.Count == 0 && plan.Elbows.Count == 0) return;

            double outerRadius = pipe.OuterD / 2.0, innerRadius = pipe.InnerD / 2.0;
            using (document.LockDocument())
            using (var transaction = document.Database.TransactionManager.StartTransaction())
            {
                var database = document.Database;
                LayerHelper.EnsureLayer(database, transaction, "PIPING_PIPE", 4);
                LayerHelper.EnsureLayer(database, transaction, "PIPING_FITTINGS", 3);
                LayerHelper.EnsureLayer(database, transaction, "PIPING_CENTERLINE", 1);

                // Đường tâm tuyến (cụm cha của cả tuyến)
                var centerline = new Polyline3d(Poly3dType.SimplePoly, new Point3dCollection(routePointsWcs.ToArray()), false) { Layer = "PIPING_CENTERLINE" };
                var centerlineId = database.AppendToModelSpace(transaction, centerline);
                var routeMeta = MechanicalMetadataService.CreateMeta("PipeRoute", $"Tuyến ống DN{pipe.Dn} SCH40", pipeMaterial,
                    ownAssemblyId: PartHierarchy.NewAssemblyId("PIPE"), module: MechModule.Piping, role: PartRole.Assembly);
                routeMeta.DiameterMm = pipe.OuterD;
                routeMeta.LengthMm = Math.Round(plan.TotalPipeLengthMillimeters, 1);
                routeMeta.AxisOriginX = routePointsWcs[0].X; routeMeta.AxisOriginY = routePointsWcs[0].Y; routeMeta.AxisOriginZ = routePointsWcs[0].Z;
                MechanicalMetadataService.WritePartMeta(database, transaction, centerlineId, routeMeta);

                foreach (var segment in plan.Segments)
                {
                    var start = new Point3d(segment.Start.X, segment.Start.Y, segment.Start.Z);
                    var end = new Point3d(segment.End.X, segment.End.Y, segment.End.Z);
                    var direction = (end - start).GetNormal();
                    Entity segmentEntity;
                    if (buildSolids)
                    {
                        double segmentLength = start.DistanceTo(end);
                        var outerCylinder = new Solid3d();
                        outerCylinder.CreateFrustum(segmentLength, outerRadius, outerRadius, outerRadius);
                        using (var innerCylinder = new Solid3d())
                        {
                            innerCylinder.CreateFrustum(segmentLength + 2.0, innerRadius, innerRadius, innerRadius);
                            outerCylinder.BooleanOperation(BooleanOperationType.BoolSubtract, innerCylinder);
                        }
                        var midpoint = start + (end - start) * 0.5;
                        outerCylinder.TransformBy(Matrix3d.PlaneToWorld(new Plane(midpoint, direction)));
                        segmentEntity = outerCylinder;
                    }
                    else
                    {
                        segmentEntity = new Line(start, end);
                    }
                    segmentEntity.Layer = "PIPING_PIPE";
                    var segmentId = database.AppendToModelSpace(transaction, segmentEntity);

                    var segmentMeta = MechanicalMetadataService.CreateMeta("Pipe", $"DN{pipe.Dn} SCH40", pipeMaterial,
                        parent: routeMeta, module: MechModule.Piping, role: PartRole.Member, standard: "ASME B36.10M");
                    segmentMeta.DiameterMm = pipe.OuterD;
                    segmentMeta.SectionSizeMm = pipe.OuterD;
                    segmentMeta.LengthMm = segment.CutLengthMillimeters;
                    segmentMeta.CutLengthMm = segment.CutLengthMillimeters;
                    segmentMeta.UnitMassKg = Math.Round(segment.CutLengthMillimeters / 1000.0 * pipe.MassKgPerM(), 3);
                    segmentMeta.RebuildIndex = segment.Index;
                    segmentMeta.AxisOriginX = start.X; segmentMeta.AxisOriginY = start.Y; segmentMeta.AxisOriginZ = start.Z;
                    segmentMeta.AxisDirX = direction.X; segmentMeta.AxisDirY = direction.Y; segmentMeta.AxisDirZ = direction.Z;
                    MechanicalMetadataService.WritePartMeta(database, transaction, segmentId, segmentMeta);
                }

                foreach (var elbow in plan.Elbows)
                {
                    var startTangent = new Point3d(elbow.StartTangentPoint.X, elbow.StartTangentPoint.Y, elbow.StartTangentPoint.Z);
                    var bendCenter = new Point3d(elbow.BendCenter.X, elbow.BendCenter.Y, elbow.BendCenter.Z);
                    var incomingDirection = new Vector3d(elbow.IncomingDirection.X, elbow.IncomingDirection.Y, elbow.IncomingDirection.Z);
                    var bendAxis = new Vector3d(elbow.BendAxis.X, elbow.BendAxis.Y, elbow.BendAxis.Z);
                    double angleRadians = elbow.AngleDegrees * Math.PI / 180.0;

                    Entity elbowEntity;
                    if (buildSolids)
                    {
                        elbowEntity = BuildElbowSolid(startTangent, incomingDirection, bendCenter, bendAxis, angleRadians, outerRadius, innerRadius);
                    }
                    else
                    {
                        // 2D/đường tâm: cung tròn trong mặt uốn
                        var arc = new Arc(bendCenter, bendAxis, elbow.BendRadiusMillimeters, 0, angleRadians);
                        var referenceVector = (startTangent - bendCenter).GetNormal();
                        double startAngle = arc.Ecs.CoordinateSystem3d.Xaxis.GetAngleTo(referenceVector, bendAxis);
                        arc.StartAngle = startAngle;
                        arc.EndAngle = startAngle + angleRadians;
                        elbowEntity = arc;
                    }
                    elbowEntity.Layer = "PIPING_FITTINGS";
                    var elbowId = database.AppendToModelSpace(transaction, elbowEntity);

                    string elbowSpecification = elbow.IsStandardAngle
                        ? $"Co {elbow.AngleDegrees:0}° LR DN{pipe.Dn} SCH40"
                        : $"Co {elbow.AngleDegrees:0.#}° (cắt từ co 90°) LR DN{pipe.Dn} SCH40";
                    var elbowMeta = MechanicalMetadataService.CreateMeta("PipeFitting", elbowSpecification, fittingMaterial,
                        parent: routeMeta, module: MechModule.Piping, role: PartRole.Purchased, standard: "ASME B16.9");
                    elbowMeta.DiameterMm = pipe.OuterD;
                    double arcLength = elbow.BendRadiusMillimeters * angleRadians;
                    elbowMeta.UnitMassKg = Math.Round(arcLength / 1000.0 * pipe.MassKgPerM(), 3);
                    elbowMeta.RebuildIndex = 1000 + elbow.Index;
                    elbowMeta.AxisOriginX = elbow.Corner.X; elbowMeta.AxisOriginY = elbow.Corner.Y; elbowMeta.AxisOriginZ = elbow.Corner.Z;
                    MechanicalMetadataService.WritePartMeta(database, transaction, elbowId, elbowMeta);
                }
                transaction.Commit();
            }

            editor.WriteMessage($"\n[PIPE_ROUTE] DN{pipe.Dn} SCH40: {plan.Segments.Count} đoạn ống, tổng cắt {plan.TotalPipeLengthMillimeters:0} mm (≈ {plan.TotalPipeMassKg:0.#} kg), {plan.Elbows.Count} co.");
            foreach (var segment in plan.Segments)
                editor.WriteMessage($"\n   Ống #{segment.Index}: cắt {segment.CutLengthMillimeters:0.#} mm");
            foreach (var group in plan.Elbows.GroupBy(elbow => elbow.AngleDegrees))
                editor.WriteMessage($"\n   Co {group.Key:0.#}° LR (R={group.First().BendRadiusMillimeters:0.#}, tâm-đầu {group.First().CenterToEndMillimeters:0.#} mm): {group.Count()} cái");
            DrawingEventHub.NotifyManualChange("PIPE_ROUTE");
        }

        /// <summary>Lấy các điểm góc tuyến (WCS): pick liên tiếp, hoặc từ khóa ChonDuong để lấy đỉnh polyline/3D polyline/line.</summary>
        private static List<Point3d>? AskRoutePoints(Document document)
        {
            var editor = document.Editor;
            var firstOptions = new PromptPointOptions("\nĐiểm đầu tuyến ống hoặc [ChonDuong]: ");
            firstOptions.Keywords.Add("ChonDuong");
            var firstPoint = editor.GetPointWcs(firstOptions);
            if (firstPoint.Status == PromptStatus.Keyword) return ReadPathEntity(document);
            if (firstPoint.Status != PromptStatus.OK) return null;

            var points = new List<Point3d> { firstPoint.Value };
            var lastUcsPoint = firstPoint.UcsValue;
            while (true)
            {
                var nextOptions = new PromptPointOptions(points.Count < 2 ? "\nĐiểm tiếp theo: " : "\nĐiểm tiếp theo hoặc [Undo] <Enter = kết thúc>: ")
                {
                    UseBasePoint = true,
                    BasePoint = lastUcsPoint,
                    AllowNone = points.Count >= 2
                };
                if (points.Count >= 2) nextOptions.Keywords.Add("Undo");
                var nextPoint = editor.GetPointWcs(nextOptions);
                if (nextPoint.Status == PromptStatus.None) break;
                if (nextPoint.Status == PromptStatus.Keyword)
                {
                    points.RemoveAt(points.Count - 1);
                    lastUcsPoint = points[points.Count - 1].TransformBy(editor.CurrentUserCoordinateSystem.Inverse());
                    continue;
                }
                if (nextPoint.Status != PromptStatus.OK) return null;
                points.Add(nextPoint.Value);
                lastUcsPoint = nextPoint.UcsValue;
            }
            return points;
        }

        private static List<Point3d>? ReadPathEntity(Document document)
        {
            var options = new PromptEntityOptions("\nChọn polyline / 3D polyline / line làm tuyến ống: ");
            options.SetRejectMessage("\nChỉ nhận Polyline, Polyline3d hoặc Line.");
            options.AddAllowedClass(typeof(Polyline), true);
            options.AddAllowedClass(typeof(Polyline3d), true);
            options.AddAllowedClass(typeof(Line), true);
            var selection = document.Editor.GetEntity(options);
            if (selection.Status != PromptStatus.OK) return null;

            var points = new List<Point3d>();
            using var transaction = document.Database.TransactionManager.StartOpenCloseTransaction();
            switch (transaction.GetObject(selection.ObjectId, OpenMode.ForRead))
            {
                case Polyline polyline:
                    for (int vertexIndex = 0; vertexIndex < polyline.NumberOfVertices; vertexIndex++)
                    {
                        if (Math.Abs(polyline.GetBulgeAt(vertexIndex)) > 1e-9)
                            document.Editor.WriteMessage("\n  ! Polyline có đoạn cung — chỉ lấy đỉnh, co sẽ dựng theo bán kính LR.");
                        points.Add(polyline.GetPoint3dAt(vertexIndex));
                    }
                    if (polyline.Closed && polyline.NumberOfVertices > 0) points.Add(polyline.GetPoint3dAt(0));
                    break;
                case Polyline3d polyline3d:
                    foreach (ObjectId vertexId in polyline3d)
                        if (transaction.GetObject(vertexId, OpenMode.ForRead) is PolylineVertex3d vertex) points.Add(vertex.Position);
                    break;
                case Line line:
                    points.Add(line.StartPoint);
                    points.Add(line.EndPoint);
                    break;
            }
            transaction.Commit();
            return points;
        }

        /// <summary>Co ống: quay mặt cắt vành khuyên (tại điểm tiếp đầu, vuông góc hướng vào) quanh trục uốn qua tâm uốn.</summary>
        private static Solid3d BuildElbowSolid(Point3d startTangent, Vector3d incomingDirection, Point3d bendCenter, Vector3d bendAxis,
            double angleRadians, double outerRadius, double innerRadius)
        {
            using var outerCircle = new Circle(startTangent, incomingDirection, outerRadius);
            using var innerCircle = new Circle(startTangent, incomingDirection, innerRadius);
            var outerRegions = Region.CreateFromCurves(new DBObjectCollection { outerCircle });
            var innerRegions = Region.CreateFromCurves(new DBObjectCollection { innerCircle });
            var annulus = (Region)outerRegions[0];
            var innerRegion = (Region)innerRegions[0];
            annulus.BooleanOperation(BooleanOperationType.BoolSubtract, innerRegion);
            innerRegion.Dispose();

            var elbowSolid = new Solid3d();
            elbowSolid.Revolve(annulus, bendCenter, bendAxis, angleRadians);
            annulus.Dispose();
            return elbowSolid;
        }
    }
}
