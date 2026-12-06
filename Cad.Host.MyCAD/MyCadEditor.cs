using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace Cad.Host.MyCAD
{
    internal sealed class MyCadEditor : ICadEditor
    {
        private readonly MyCadRpcClient _rpc;
        public MyCadEditor(MyCadRpcClient rpc) => _rpc = rpc;

        private static PromptStatus ParseStatus(string? s) =>
            Enum.TryParse<PromptStatus>(s, out var st) ? st : PromptStatus.Cancel;

        public void WriteMessage(string message) =>
            _rpc.Call("editor.writeMessage", new { message });

        public PointResult GetPoint(PointPrompt prompt)
        {
            var res = _rpc.Call("editor.getPoint", new
            {
                message = prompt.Message,
                basePoint = prompt.BasePoint.HasValue ? MyCadConvert.ToArr(prompt.BasePoint.Value) : null,
                allowNone = prompt.AllowNone,
                keywords = prompt.Keywords
            });
            return new PointResult(
                ParseStatus(res.GetProperty("Status").GetString()),
                MyCadConvert.ToPoint3(res.GetProperty("Point")),
                res.TryGetProperty("Keyword", out var kw) ? kw.GetString() ?? "" : "");
        }

        public PointResult GetPoint(string message) =>
            GetPoint(new PointPrompt { Message = message });

        public EntityResult GetEntity(EntityPrompt prompt)
        {
            var res = _rpc.Call("editor.getEntity", new
            {
                message = prompt.Message,
                allowedKinds = prompt.AllowedKinds.Select(k => k.ToString()).ToArray(),
                allowNone = prompt.AllowNone
            });
            long oid = res.GetProperty("Id").GetInt64();
            var id = oid > 0 ? new CadEntityId(oid, _rpc.Call("tx.getHandle", new { id = oid }).GetInt64()) : CadEntityId.Null;
            return new EntityResult(
                ParseStatus(res.GetProperty("Status").GetString()),
                id,
                MyCadConvert.ToPoint3(res.GetProperty("PickedPoint")),
                res.TryGetProperty("Keyword", out var kw) ? kw.GetString() ?? "" : "");
        }

        public EntityResult GetEntity(string message) =>
            GetEntity(new EntityPrompt { Message = message });

        public SelectionResult GetSelection(SelectionPrompt prompt)
        {
            var res = _rpc.Call("editor.getSelection", new
            {
                message = prompt.Message,
                allowedKinds = prompt.AllowedKinds.Select(k => k.ToString()).ToArray()
            });
            var ids = new List<CadEntityId>();
            foreach (var item in res.GetProperty("Ids").EnumerateArray())
            {
                long oid = item.GetInt64();
                long h = _rpc.Call("tx.getHandle", new { id = oid }).GetInt64();
                ids.Add(new CadEntityId(oid, h));
            }
            return new SelectionResult(
                ParseStatus(res.GetProperty("Status").GetString()),
                ids,
                res.TryGetProperty("Keyword", out var kw) ? kw.GetString() ?? "" : "");
        }

        public IReadOnlyList<CadEntityId> GetImpliedSelection()
        {
            var arr = _rpc.Call("editor.getImpliedSelection");
            var ids = new List<CadEntityId>();
            foreach (var item in arr.EnumerateArray())
            {
                long oid = item.GetInt64();
                long h = _rpc.Call("tx.getHandle", new { id = oid }).GetInt64();
                ids.Add(new CadEntityId(oid, h));
            }
            return ids;
        }

        public void SetImpliedSelection(IReadOnlyList<CadEntityId> ids) =>
            _rpc.Call("editor.setImpliedSelection", new
            {
                ids = ids.Select(id => id.Native is long l ? l : id.Native is int i ? i : 0).ToArray()
            });

        public KeywordResult GetKeyword(string message, IReadOnlyList<string> keywords, string? defaultKeyword = null, bool allowNone = true)
        {
            var res = _rpc.Call("editor.getKeyword", new { message, keywords, defaultKeyword, allowNone });
            return new KeywordResult(ParseStatus(res.GetProperty("Status").GetString()), res.GetProperty("Keyword").GetString() ?? "");
        }

        public NumberResult GetDouble(string message, double defaultValue, bool allowNone = true, bool allowZero = true, bool allowNegative = false)
        {
            var res = _rpc.Call("editor.getDouble", new { message, defaultValue, allowNone });
            return new NumberResult(ParseStatus(res.GetProperty("Status").GetString()), res.GetProperty("Value").GetDouble());
        }

        public NumberResult GetDistance(string message, double defaultValue, Point3? basePoint = null) =>
            GetDouble(message, defaultValue);

        public (PromptStatus Status, int Value) GetInteger(string message, int defaultValue, bool allowNone = true)
        {
            var res = _rpc.Call("editor.getInteger", new { message, defaultValue, allowNone });
            return (ParseStatus(res.GetProperty("Status").GetString()), res.GetProperty("Value").GetInt32());
        }

        public TextResult GetString(string message, string defaultValue = "", bool allowSpaces = true)
        {
            var res = _rpc.Call("editor.getString", new { message, defaultValue });
            return new TextResult(ParseStatus(res.GetProperty("Status").GetString()), res.GetProperty("Value").GetString() ?? "");
        }

        public PlacementResult DragPlacement(IReadOnlyList<CadEntityId> builtAtOrigin, string message, bool allowRotate90 = true)
        {
            var ptRes = GetPoint(message);
            if (!ptRes.IsOk) return new PlacementResult(ptRes.Status, Matrix4.Identity, Point3.Origin);
            var mat = Matrix4.Displacement(ptRes.Point - Point3.Origin);
            return new PlacementResult(PromptStatus.OK, mat, ptRes.Point);
        }

        public Matrix4 CurrentUcs => MyCadConvert.ToMatrix4(_rpc.Call("editor.getUcs"));

        public Vector3 UcsZAxis => CurrentUcs.ZAxis;

        public void Regen() { }

        public void UpdateScreen() { }

        public void ZoomTo(Extents3 extents) { }
    }
}
