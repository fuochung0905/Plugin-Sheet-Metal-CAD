using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Cad.Contracts.Common;
using Cad.Geometry.Mechanical;

namespace AutoCAD.Shared.Persistence
{
    public enum PartContextKind
    {
        None,
        FootGrid,     
        SteelTube,    
        AluProfile,    
        Shaft,       
        Flange,        
        Pipe,         
        Hole,          
        Plate,         
        Bearing,
        Fastener,
        Mesh,          
        Solid,         
        Curve,         
        OtherPart      
    }

    public sealed class PartContext
    {
        public PartContextKind Kind { get; init; }
        public ObjectId ObjectId { get; init; }
        public MechanicalPartMeta? Meta { get; init; }

        public Point3d Anchor { get; init; }
        public Vector3d AxisDir { get; init; } = Vector3d.XAxis;

        public double DiameterMm { get; init; }
        public double LengthMm { get; init; }
        public string Spec { get; init; } = string.Empty;
        public string Material { get; init; } = string.Empty;

        public MetricThreadSpec? Thread { get; init; }
        public bool HoleIsTapped { get; init; }
        public PipeSpec? Pipe { get; init; }
        public HollowSectionSpec? HollowSection { get; init; }
        public AluProfileSpec? AluProfile { get; init; }

        public bool HasMeta => Meta != null;
        public string ParentPartId => Meta?.PartId ?? string.Empty;

        public string Describe()
        {
            string s = Kind switch
            {
                PartContextKind.Hole => $"Lỗ Ø{DiameterMm:0.##}" + (Thread != null ? $" → {Thread.Code}{(HoleIsTapped ? " (taro)" : "")}" : ""),
                PartContextKind.Shaft => $"Trục Ø{DiameterMm:0.##} L{LengthMm:0}",
                PartContextKind.Pipe => Pipe != null ? $"Ống DN{Pipe.Dn} SCH40" : $"Ống Ø{DiameterMm:0.#}",
                PartContextKind.SteelTube => $"Thép hộp {HollowSection?.Code ?? Spec}",
                PartContextKind.AluProfile => $"Nhôm định hình {AluProfile?.Code ?? Spec}",
                PartContextKind.None => "Không nhận diện được",
                _ => $"{Kind} {Spec}".Trim()
            };
            return HasMeta ? s + " [có metadata]" : s;
        }
    }

    public static class PartContextResolver
    {
        public static PartContext Resolve(Transaction tr, ObjectId id)
        {
            if (id.IsNull || id.IsErased || tr.GetObject(id, OpenMode.ForRead) is not Entity ent)
                return new PartContext { Kind = PartContextKind.None, ObjectId = id };

            MechanicalMetadataService.TryReadPartMeta(tr, id, out var meta);
            return meta != null ? FromMeta(id, ent, meta) : FromGeometry(id, ent);
        }

        /// <summary>Lấy các đối tượng đã chọn sẵn (pickfirst) — trả về danh sách rỗng nếu không có.</summary>
        public static List<PartContext> FromImpliedSelection(Editor ed, Transaction tr)
        {
            var list = new List<PartContext>();
            try
            {
                var res = ed.SelectImplied();
                if (res.Status != PromptStatus.OK || res.Value == null) return list;
                foreach (SelectedObject so in res.Value)
                {
                    if (so == null) continue;
                    var ctx = Resolve(tr, so.ObjectId);
                    if (ctx.Kind != PartContextKind.None) list.Add(ctx);
                }
            }
            catch (System.Exception swallowedException)
            {
                AutoCAD.Shared.Utils.ErrorLog.Write("PartContextResolver", swallowedException);
                // Editor bận — coi như không có lựa chọn sẵn
            }
            return list;
        }

        /// <summary>
        /// Ưu tiên đối tượng chọn sẵn; nếu không có thì hỏi người dùng chọn một cấu kiện cha (Enter để bỏ qua).
        /// <paramref name="accept"/>: lọc loại ngữ cảnh lệnh chấp nhận (null = mọi loại).
        /// </summary>
        public static PartContext? PickContext(
            Editor ed,
            Transaction tr,
            string prompt,
            Func<PartContext, bool>? accept = null)
        {
            var implied = FromImpliedSelection(ed, tr).FirstOrDefault(c => accept == null || accept(c));
            if (implied != null)
            {
                ed.SetImpliedSelection(Array.Empty<ObjectId>());
                ed.WriteMessage($"\n[Ngữ cảnh] Dùng đối tượng đã chọn: {implied.Describe()}");
                return implied;
            }

            while (true)
            {
                var res = ed.GetEntity(new PromptEntityOptions(prompt) { AllowNone = true });
                if (res.Status != PromptStatus.OK) return null; // Enter/Esc = không chọn cha
                var ctx = Resolve(tr, res.ObjectId);
                if (accept == null || accept(ctx))
                {
                    ed.WriteMessage($"\n[Ngữ cảnh] {ctx.Describe()}");
                    return ctx;
                }
                ed.WriteMessage($"\n[Ngữ cảnh] {ctx.Describe()} — không phù hợp với lệnh này, chọn lại hoặc Enter để bỏ qua.");
            }
        }

        // ------------------------------------------------------------------
        private static PartContext FromMeta(ObjectId id, Entity ent, MechanicalPartMeta meta)
        {
            string cat = meta.Category ?? string.Empty;
            var hollow = MechanicalStandardsCatalog.ParseHollowSection(meta.Spec);
            var alu = MechanicalStandardsCatalog.FindAluProfile(meta.Spec);
            var pipe = MechanicalStandardsCatalog.ParsePipe(meta.Spec)
                       ?? (meta.DiameterMm > 0 ? MechanicalStandardsCatalog.MatchPipeFromOuterDiameter(meta.DiameterMm) : null);
            var thread = MechanicalStandardsCatalog.ParseThread(meta.Spec);
            bool tapped = false;
            if (thread == null && cat == "Hole" && meta.DiameterMm > 0)
                thread = MechanicalStandardsCatalog.MatchThreadFromHole(meta.DiameterMm, out tapped);

            PartContextKind kind = cat switch
            {
                "FrameMember" when alu != null || meta.Spec.Contains("Nhôm", StringComparison.OrdinalIgnoreCase) => PartContextKind.AluProfile,
                "FrameMember" => PartContextKind.SteelTube,
                "FrameFoot" or "Caster" => PartContextKind.FootGrid,
                "Shaft" => PartContextKind.Shaft,
                "Flange" => PartContextKind.Flange,
                "Pipe" or "PipeFitting" or "Elbow" => PartContextKind.Pipe,
                "Hole" => PartContextKind.Hole,
                "Plate" or "Bracket" or "Gusset" => PartContextKind.Plate,
                "Bearing" => PartContextKind.Bearing,
                "Fastener" => PartContextKind.Fastener,
                _ => PartContextKind.OtherPart
            };

            return new PartContext
            {
                Kind = kind,
                ObjectId = id,
                Meta = meta,
                Anchor = MechanicalMetadataService.GetAxisOrigin(meta),
                AxisDir = MechanicalMetadataService.GetAxisDir(meta),
                DiameterMm = meta.DiameterMm,
                LengthMm = meta.LengthMm,
                Spec = meta.Spec,
                Material = meta.Material,
                Thread = thread,
                HoleIsTapped = tapped,
                Pipe = kind is PartContextKind.Pipe or PartContextKind.Flange ? pipe : null,
                HollowSection = kind == PartContextKind.SteelTube ? hollow : null,
                AluProfile = kind == PartContextKind.AluProfile ? alu : null
            };
        }

        private static PartContext FromGeometry(ObjectId id, Entity ent)
        {
            switch (ent)
            {
                case Circle c:
                {
                    double d = c.Radius * 2.0;
                    var thread = MechanicalStandardsCatalog.MatchThreadFromHole(d, out bool tapped);
                    return new PartContext
                    {
                        Kind = PartContextKind.Hole, ObjectId = id, Anchor = c.Center, AxisDir = c.Normal,
                        DiameterMm = d, Thread = thread, HoleIsTapped = tapped,
                        Pipe = MechanicalStandardsCatalog.MatchPipeFromOuterDiameter(d)
                    };
                }
                case Arc a:
                {
                    double d = a.Radius * 2.0;
                    var thread = MechanicalStandardsCatalog.MatchThreadFromHole(d, out bool tapped);
                    return new PartContext
                    {
                        Kind = PartContextKind.Hole, ObjectId = id, Anchor = a.Center, AxisDir = a.Normal,
                        DiameterMm = d, Thread = thread, HoleIsTapped = tapped
                    };
                }
                case SubDMesh:
                case PolyFaceMesh:
                case PolygonMesh:
                    return new PartContext { Kind = PartContextKind.Mesh, ObjectId = id, Anchor = CenterOf(ent) };
                case Solid3d:
                    return new PartContext { Kind = PartContextKind.Solid, ObjectId = id, Anchor = CenterOf(ent) };
                case Line ln:
                    return new PartContext
                    {
                        Kind = PartContextKind.Curve, ObjectId = id, Anchor = ln.StartPoint,
                        AxisDir = ln.Length > 1e-9 ? (ln.EndPoint - ln.StartPoint).GetNormal() : Vector3d.XAxis,
                        LengthMm = ln.Length
                    };
                case Curve cv:
                {
                    double len = 0;
                    try { len = cv.GetDistanceAtParameter(cv.EndParam) - cv.GetDistanceAtParameter(cv.StartParam); } catch (System.Exception swallowedException) { AutoCAD.Shared.Utils.ErrorLog.Write("PartContextResolver", swallowedException); }
                    return new PartContext { Kind = PartContextKind.Curve, ObjectId = id, Anchor = cv.StartPoint, LengthMm = len };
                }
                default:
                    return new PartContext { Kind = PartContextKind.None, ObjectId = id };
            }
        }

        private static Point3d CenterOf(Entity ent)
        {
            try
            {
                var e = ent.GeometricExtents;
                return new Point3d((e.MinPoint.X + e.MaxPoint.X) / 2, (e.MinPoint.Y + e.MaxPoint.Y) / 2, (e.MinPoint.Z + e.MaxPoint.Z) / 2);
            }
            catch (System.Exception swallowedException)
            {
                AutoCAD.Shared.Utils.ErrorLog.Write("PartContextResolver", swallowedException);
                return Point3d.Origin;
            }
        }
    }
}
