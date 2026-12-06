using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace Cad.Host.MyCAD
{
    internal sealed class MyCadEntityWriter : IBlockBuilder
    {
        private readonly MyCadRpcClient _rpc;
        private readonly string? _blockBufferId;

        public MyCadEntityWriter(MyCadRpcClient rpc, string name = "", string? blockBufferId = null)
        {
            _rpc = rpc;
            Name = name;
            _blockBufferId = blockBufferId;
        }

        public string Name { get; }

        private CadEntityId MakeId(long oid)
        {
            long handle = _rpc.Call("tx.getHandle", new { id = oid }).GetInt64();
            return new CadEntityId(oid, handle);
        }

        public CadEntityId AddLine(Point3 start, Point3 end, EntityStyle? style = null) =>
            MakeId(_rpc.Call("tx.addLine", new
            {
                start = MyCadConvert.ToArr(start),
                end = MyCadConvert.ToArr(end),
                style = MyCadConvert.SerializeStyle(style),
                blockBufferId = _blockBufferId
            }).GetInt64());

        public CadEntityId AddCircle(Point3 center, double radius, Vector3? normal = null, EntityStyle? style = null) =>
            MakeId(_rpc.Call("tx.addCircle", new
            {
                center = MyCadConvert.ToArr(center),
                radius,
                normal = normal.HasValue ? MyCadConvert.ToArr(normal.Value) : null,
                style = MyCadConvert.SerializeStyle(style),
                blockBufferId = _blockBufferId
            }).GetInt64());

        public CadEntityId AddArc(Point3 center, double radius, double startAngle, double endAngle, Vector3? normal = null, EntityStyle? style = null) =>
            MakeId(_rpc.Call("tx.addArc", new
            {
                center = MyCadConvert.ToArr(center),
                radius,
                startAngle,
                endAngle,
                normal = normal.HasValue ? MyCadConvert.ToArr(normal.Value) : null,
                style = MyCadConvert.SerializeStyle(style),
                blockBufferId = _blockBufferId
            }).GetInt64());

        public CadEntityId AddPolyline(IReadOnlyList<PolylineVertex> vertices, bool closed, double elevation = 0, Vector3? normal = null, EntityStyle? style = null) =>
            MakeId(_rpc.Call("tx.addPolyline", new
            {
                vertices = vertices.Select(v => new { v.X, v.Y, v.Bulge }).ToArray(),
                closed,
                elevation,
                normal = normal.HasValue ? MyCadConvert.ToArr(normal.Value) : null,
                style = MyCadConvert.SerializeStyle(style),
                blockBufferId = _blockBufferId
            }).GetInt64());

        public CadEntityId AddPolyline3d(IReadOnlyList<Point3> points, bool closed, EntityStyle? style = null) =>
            MakeId(_rpc.Call("tx.addPolyline3d", new
            {
                points = points.Select(MyCadConvert.ToArr).ToArray(),
                closed,
                style = MyCadConvert.SerializeStyle(style),
                blockBufferId = _blockBufferId
            }).GetInt64());

        public CadEntityId AddText(Point3 position, string text, double height, double rotation = 0, TextJustify justify = TextJustify.Left, EntityStyle? style = null) =>
            MakeId(_rpc.Call("tx.addText", new
            {
                position = MyCadConvert.ToArr(position),
                text,
                height,
                rotation,
                justify = justify.ToString(),
                style = MyCadConvert.SerializeStyle(style),
                blockBufferId = _blockBufferId
            }).GetInt64());

        public CadEntityId AddMText(Point3 location, string contents, double height, double width = 0, Vector3? normal = null, EntityStyle? style = null) =>
            MakeId(_rpc.Call("tx.addMText", new
            {
                location = MyCadConvert.ToArr(location),
                contents,
                height,
                width,
                normal = normal.HasValue ? MyCadConvert.ToArr(normal.Value) : null,
                style = MyCadConvert.SerializeStyle(style),
                blockBufferId = _blockBufferId
            }).GetInt64());

        public CadEntityId AddSolid(ICadSolid solid, EntityStyle? style = null)
        {
            if (solid is not MyCadSolid ms) throw new ArgumentException("Solid must be MyCadSolid.", nameof(solid));
            return MakeId(_rpc.Call("tx.addSolid", new
            {
                solidId = ms.SolidId,
                style = MyCadConvert.SerializeStyle(style),
                blockBufferId = _blockBufferId
            }).GetInt64());
        }

        public CadEntityId AddBlockReference(string blockName, Matrix4 transform, EntityStyle? style = null) =>
            MakeId(_rpc.Call("tx.addBlockReference", new
            {
                blockName,
                transform = transform.ToArray(),
                style = MyCadConvert.SerializeStyle(style),
                blockBufferId = _blockBufferId
            }).GetInt64());

        public CadEntityId AddRotatedDimension(double angle, Point3 firstPoint, Point3 secondPoint, Point3 dimensionLinePoint, string text = "", DimensionAppearance? appearance = null, EntityStyle? style = null) =>
            MakeId(_rpc.Call("tx.addDimension", new
            {
                dimKind = "Rotated",
                @params = new { angle, p1 = MyCadConvert.ToArr(firstPoint), p2 = MyCadConvert.ToArr(secondPoint), dimPt = MyCadConvert.ToArr(dimensionLinePoint), text },
                style = MyCadConvert.SerializeStyle(style),
                blockBufferId = _blockBufferId
            }).GetInt64());

        public CadEntityId AddAlignedDimension(Point3 firstPoint, Point3 secondPoint, Point3 dimensionLinePoint, string text = "", DimensionAppearance? appearance = null, EntityStyle? style = null) =>
            MakeId(_rpc.Call("tx.addDimension", new
            {
                dimKind = "Aligned",
                @params = new { p1 = MyCadConvert.ToArr(firstPoint), p2 = MyCadConvert.ToArr(secondPoint), dimPt = MyCadConvert.ToArr(dimensionLinePoint), text },
                style = MyCadConvert.SerializeStyle(style),
                blockBufferId = _blockBufferId
            }).GetInt64());

        public CadEntityId AddOrdinateDimension(bool alongX, Point3 origin, Point3 featurePoint, Point3 leaderEndPoint, string text = "", DimensionAppearance? appearance = null, EntityStyle? style = null) =>
            MakeId(_rpc.Call("tx.addDimension", new
            {
                dimKind = "Ordinate",
                @params = new { alongX, origin = MyCadConvert.ToArr(origin), p1 = MyCadConvert.ToArr(featurePoint), p2 = MyCadConvert.ToArr(leaderEndPoint), text },
                style = MyCadConvert.SerializeStyle(style),
                blockBufferId = _blockBufferId
            }).GetInt64());

        public CadEntityId AddDiametricDimension(Point3 chordPoint, Point3 farChordPoint, double leaderLength, string text = "", DimensionAppearance? appearance = null, EntityStyle? style = null) =>
            MakeId(_rpc.Call("tx.addDimension", new
            {
                dimKind = "Diametric",
                @params = new { p1 = MyCadConvert.ToArr(chordPoint), p2 = MyCadConvert.ToArr(farChordPoint), leaderLength, text },
                style = MyCadConvert.SerializeStyle(style),
                blockBufferId = _blockBufferId
            }).GetInt64());

        public CadEntityId AddTable(TableDefinition table, EntityStyle? style = null) =>
            MakeId(_rpc.Call("tx.addTable", new
            {
                table = new
                {
                    Position = MyCadConvert.ToArr(table.Position),
                    table.Title,
                    table.Headers,
                    table.Rows,
                    table.TextHeight,
                    table.RowHeight,
                    table.ColumnWidth
                },
                style = MyCadConvert.SerializeStyle(style),
                blockBufferId = _blockBufferId
            }).GetInt64());
    }

    internal sealed class MyCadTransaction : ICadTransaction
    {
        private readonly MyCadRpcClient _rpc;
        private readonly string _txId;
        private readonly MyCadEntityWriter _writer;
        private bool _disposed;

        public MyCadTransaction(MyCadRpcClient rpc, bool readOnly = false)
        {
            _rpc = rpc;
            _txId = _rpc.Call("tx.begin", new { readOnly }).GetString()!;
            _writer = new MyCadEntityWriter(_rpc);
        }

        private static long NativeId(CadEntityId id) =>
            id.Native is long l ? l : id.Native is int i ? i : 0;

        private CadEntityId WrapId(long oid)
        {
            if (oid <= 0) return CadEntityId.Null;
            long handle = _rpc.Call("tx.getHandle", new { id = oid }).GetInt64();
            return new CadEntityId(oid, handle);
        }

        public void Commit() => _rpc.Call("tx.commit", new { txId = _txId });

        public IEntityWriter CurrentSpace => _writer;
        public bool IsModelSpaceCurrent => true;

        // ---- IEntityWriter ----
        public CadEntityId AddLine(Point3 start, Point3 end, EntityStyle? style = null) => _writer.AddLine(start, end, style);
        public CadEntityId AddCircle(Point3 center, double radius, Vector3? normal = null, EntityStyle? style = null) => _writer.AddCircle(center, radius, normal, style);
        public CadEntityId AddArc(Point3 center, double radius, double startAngle, double endAngle, Vector3? normal = null, EntityStyle? style = null) => _writer.AddArc(center, radius, startAngle, endAngle, normal, style);
        public CadEntityId AddPolyline(IReadOnlyList<PolylineVertex> vertices, bool closed, double elevation = 0, Vector3? normal = null, EntityStyle? style = null) => _writer.AddPolyline(vertices, closed, elevation, normal, style);
        public CadEntityId AddPolyline3d(IReadOnlyList<Point3> points, bool closed, EntityStyle? style = null) => _writer.AddPolyline3d(points, closed, style);
        public CadEntityId AddText(Point3 position, string text, double height, double rotation = 0, TextJustify justify = TextJustify.Left, EntityStyle? style = null) => _writer.AddText(position, text, height, rotation, justify, style);
        public CadEntityId AddMText(Point3 location, string contents, double height, double width = 0, Vector3? normal = null, EntityStyle? style = null) => _writer.AddMText(location, contents, height, width, normal, style);
        public CadEntityId AddSolid(ICadSolid solid, EntityStyle? style = null) => _writer.AddSolid(solid, style);
        public CadEntityId AddBlockReference(string blockName, Matrix4 transform, EntityStyle? style = null) => _writer.AddBlockReference(blockName, transform, style);
        public CadEntityId AddRotatedDimension(double angle, Point3 firstPoint, Point3 secondPoint, Point3 dimensionLinePoint, string text = "", DimensionAppearance? appearance = null, EntityStyle? style = null) => _writer.AddRotatedDimension(angle, firstPoint, secondPoint, dimensionLinePoint, text, appearance, style);
        public CadEntityId AddAlignedDimension(Point3 firstPoint, Point3 secondPoint, Point3 dimensionLinePoint, string text = "", DimensionAppearance? appearance = null, EntityStyle? style = null) => _writer.AddAlignedDimension(firstPoint, secondPoint, dimensionLinePoint, text, appearance, style);
        public CadEntityId AddOrdinateDimension(bool alongX, Point3 origin, Point3 featurePoint, Point3 leaderEndPoint, string text = "", DimensionAppearance? appearance = null, EntityStyle? style = null) => _writer.AddOrdinateDimension(alongX, origin, featurePoint, leaderEndPoint, text, appearance, style);
        public CadEntityId AddDiametricDimension(Point3 chordPoint, Point3 farChordPoint, double leaderLength, string text = "", DimensionAppearance? appearance = null, EntityStyle? style = null) => _writer.AddDiametricDimension(chordPoint, farChordPoint, leaderLength, text, appearance, style);
        public CadEntityId AddTable(TableDefinition table, EntityStyle? style = null) => _writer.AddTable(table, style);

        // ---- Read ----
        public IEnumerable<CadEntityId> ModelSpaceEntities()
        {
            var arr = _rpc.Call("tx.modelSpaceEntities");
            var list = new List<CadEntityId>();
            foreach (var item in arr.EnumerateArray())
                list.Add(WrapId(item.GetInt64()));
            return list;
        }

        public IEnumerable<CadEntityId> CurrentSpaceEntities() => ModelSpaceEntities();

        public EntityInfo GetInfo(CadEntityId id) =>
            MyCadConvert.ToEntityInfo(_rpc.Call("tx.getInfo", new { id = NativeId(id) }));

        public bool Exists(CadEntityId id) =>
            !id.IsNull && _rpc.Call("tx.exists", new { id = NativeId(id) }).GetBoolean();

        public Extents3? GetBounds(CadEntityId id)
        {
            var res = _rpc.Call("tx.getBounds", new { id = NativeId(id) });
            return res.ValueKind == JsonValueKind.Object ? MyCadConvert.ToExtents3(res) : null;
        }

        public CadEntityId FindByHandle(long handle) =>
            WrapId(_rpc.Call("tx.findByHandle", new { handle }).GetInt64());

        public IReadOnlyList<EntityInfo> Explode(CadEntityId id)
        {
            var arr = _rpc.Call("tx.explode", new { id = NativeId(id) });
            var list = new List<EntityInfo>();
            foreach (var item in arr.EnumerateArray())
                list.Add(MyCadConvert.ToEntityInfo(item));
            return list;
        }

        // ---- Modify ----
        public void Transform(CadEntityId id, Matrix4 transform) =>
            _rpc.Call("tx.transform", new { id = NativeId(id), transform = transform.ToArray() });

        public void Erase(CadEntityId id) =>
            _rpc.Call("tx.erase", new { id = NativeId(id) });

        public void SetStyle(CadEntityId id, EntityStyle style) =>
            _rpc.Call("tx.setStyle", new { id = NativeId(id), style = MyCadConvert.SerializeStyle(style) });

        public IReadOnlyDictionary<CadEntityId, CadEntityId> DeepClone(IReadOnlyList<CadEntityId> ids)
        {
            var res = _rpc.Call("tx.deepClone", new { ids = ids.Select(NativeId).ToArray() });
            var dict = new Dictionary<CadEntityId, CadEntityId>();
            foreach (var prop in res.EnumerateObject())
            {
                long src = long.Parse(prop.Name);
                long dst = prop.Value.GetInt64();
                dict[WrapId(src)] = WrapId(dst);
            }
            return dict;
        }

        public CadEntityId GroupIntoBlock(IReadOnlyList<CadEntityId> ids, string blockName, Point3 basePoint) =>
            WrapId(_rpc.Call("tx.groupIntoBlock", new
            {
                ids = ids.Select(NativeId).ToArray(),
                blockName,
                basePoint = MyCadConvert.ToArr(basePoint)
            }).GetInt64());

        // ---- Blocks & Layers ----
        public bool HasBlock(string name) =>
            _rpc.Call("tx.hasBlock", new { name }).GetBoolean();

        public void DefineBlock(string name, Action<IBlockBuilder> build, string description = "")
        {
            string bufferId = _rpc.Call("tx.defineBlockBegin", new { name }).GetString()!;
            var builder = new MyCadEntityWriter(_rpc, name, bufferId);
            build(builder);
            _rpc.Call("tx.defineBlockCommit", new { blockBufferId = bufferId, name, description });
        }

        public IEnumerable<CadEntityId> BlockContents(string name)
        {
            var arr = _rpc.Call("tx.blockContents", new { name });
            var list = new List<CadEntityId>();
            foreach (var item in arr.EnumerateArray())
                list.Add(new CadEntityId(item.GetInt64(), 0));
            return list;
        }

        public void EnsureLayer(LayerDefinition layer) =>
            _rpc.Call("tx.ensureLayer", new
            {
                name = layer.Name,
                colorIndex = layer.ColorIndex,
                linetype = layer.Linetype,
                lineweight = layer.LineWeight,
                plottable = layer.Plottable,
                description = layer.Description
            });

        public void EnsureLayer(string name, int colorIndex) =>
            _rpc.Call("tx.ensureLayer", new { name, colorIndex });

        public string LoadLinetype(string name) => name;

        public IReadOnlyList<LayerDefinition> GetLayers()
        {
            var arr = _rpc.Call("tx.getLayers");
            var list = new List<LayerDefinition>();
            foreach (var l in arr.EnumerateArray())
            {
                list.Add(new LayerDefinition
                {
                    Name = l.GetProperty("Name").GetString() ?? "0",
                    ColorIndex = l.GetProperty("ColorIndex").GetInt32(),
                    Linetype = l.GetProperty("Linetype").GetString(),
                    LineWeight = l.TryGetProperty("LineWeight", out var lw) && lw.ValueKind == JsonValueKind.Number ? lw.GetInt32() : null,
                    Plottable = !l.TryGetProperty("Plottable", out var pl) || pl.GetBoolean(),
                    Description = l.TryGetProperty("Description", out var ds) ? ds.GetString() ?? "" : ""
                });
            }
            return list;
        }

        // ---- Metadata ----
        public string? ReadEntityData(CadEntityId id, string key)
        {
            var res = _rpc.Call("tx.readEntityData", new { id = NativeId(id), key });
            return res.ValueKind == JsonValueKind.String ? res.GetString() : null;
        }

        public void WriteEntityData(CadEntityId id, string key, string value) =>
            _rpc.Call("tx.writeEntityData", new { id = NativeId(id), key, value });

        public void RemoveEntityData(CadEntityId id, string key) =>
            _rpc.Call("tx.removeEntityData", new { id = NativeId(id), key });

        public IReadOnlyList<string> GetEntityDataKeys(CadEntityId id)
        {
            var arr = _rpc.Call("tx.getEntityDataKeys", new { id = NativeId(id) });
            var list = new List<string>();
            foreach (var item in arr.EnumerateArray()) list.Add(item.GetString()!);
            return list;
        }

        public string? ReadEntityTag(CadEntityId id, string applicationName)
        {
            var res = _rpc.Call("tx.readEntityTag", new { id = NativeId(id), appName = applicationName });
            return res.ValueKind == JsonValueKind.String ? res.GetString() : null;
        }

        public void WriteEntityTag(CadEntityId id, string applicationName, string value) =>
            _rpc.Call("tx.writeEntityTag", new { id = NativeId(id), appName = applicationName, value });

        public string? ReadDocumentData(string key)
        {
            var res = _rpc.Call("tx.readDocumentData", new { key });
            return res.ValueKind == JsonValueKind.String ? res.GetString() : null;
        }

        public void WriteDocumentData(string key, string value) =>
            _rpc.Call("tx.writeDocumentData", new { key, value });

        // ---- Solids ----
        public ICadSolid OpenSolid(CadEntityId id)
        {
            var sid = _rpc.Call("tx.openSolid", new { id = NativeId(id) }).GetString()!;
            return new MyCadSolid(_rpc, sid, isInDrawing: true, id: id);
        }

        public IReadOnlyList<ICadSolid> CollectSolidCopies(CadEntityId id)
        {
            var arr = _rpc.Call("tx.collectSolidCopies", new { id = NativeId(id) });
            var list = new List<ICadSolid>();
            foreach (var item in arr.EnumerateArray())
                list.Add(new MyCadSolid(_rpc, item.GetString()!));
            return list;
        }

        // ---- DXF Export ----
        public void ExportDxf(DxfExportRequest request)
        {
            var layerMap = new Dictionary<string, string>();
            foreach (var kv in request.LayerOfEntity)
                layerMap[NativeId(kv.Key).ToString()] = kv.Value;

            _rpc.Call("tx.exportDxf", new
            {
                request.FilePath,
                LayerOfEntity = layerMap,
                request.TargetLayers,
                request.NonPlottableLayers,
                Transform = request.Transform.ToArray(),
                request.Version,
                request.StripEntityData
            });
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            try { _rpc.Call("tx.dispose", new { txId = _txId }); } catch { }
        }
    }
}
