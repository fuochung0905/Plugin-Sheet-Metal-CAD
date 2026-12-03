using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.GraphicsInterface;
using AcadDocument = Autodesk.AutoCAD.ApplicationServices.Document;
using AcadPromptStatus = Autodesk.AutoCAD.EditorInput.PromptStatus;
using HostPromptStatus = Cad.Host.PromptStatus;

namespace Cad.Host.AutoCAD
{
    /// <summary>Hỏi/đáp dòng lệnh. Mọi điểm vào/ra đều ở WCS (AutoCAD trả UCS → đổi sang WCS tại đây).</summary>
    internal sealed class AutoCadEditor : ICadEditor
    {
        private readonly AcadDocument _document;

        public AutoCadEditor(AcadDocument document) => _document = document;

        private Editor Editor => _document.Editor;
        private Matrix3d Ucs => Editor.CurrentUserCoordinateSystem;

        private static HostPromptStatus Map(AcadPromptStatus status) => status switch
        {
            AcadPromptStatus.OK => HostPromptStatus.OK,
            AcadPromptStatus.Cancel => HostPromptStatus.Cancel,
            AcadPromptStatus.None => HostPromptStatus.None,
            AcadPromptStatus.Keyword => HostPromptStatus.Keyword,
            _ => HostPromptStatus.Error
        };

        public void WriteMessage(string message) => Editor.WriteMessage(message);

        // ---------- Điểm ----------

        public PointResult GetPoint(PointPrompt prompt)
        {
            var options = new PromptPointOptions(prompt.Message) { AllowNone = prompt.AllowNone };
            if (prompt.BasePoint.HasValue)
            {
                options.UseBasePoint = true;
                options.BasePoint = prompt.BasePoint.Value.ToAcad().TransformBy(Ucs.Inverse());
            }
            foreach (var keyword in prompt.Keywords) options.Keywords.Add(keyword);
            if (!string.IsNullOrEmpty(prompt.DefaultKeyword)) options.Keywords.Default = prompt.DefaultKeyword;
            if (prompt.Keywords.Count > 0) options.AppendKeywordsToMessage = !prompt.Message.Contains('[');

            var result = Editor.GetPoint(options);
            var status = Map(result.Status);
            if (status == HostPromptStatus.Keyword) return new PointResult(status, default, result.StringResult);
            if (status != HostPromptStatus.OK) return new PointResult(status, default);
            return new PointResult(status, result.Value.TransformBy(Ucs).ToHost());
        }

        public PointResult GetPoint(string message) => GetPoint(new PointPrompt { Message = message });

        // ---------- Chọn đối tượng ----------

        public EntityResult GetEntity(EntityPrompt prompt)
        {
            var options = new PromptEntityOptions(prompt.Message) { AllowNone = prompt.AllowNone };
            if (prompt.AllowedKinds.Count > 0)
            {
                options.SetRejectMessage(prompt.RejectMessage);
                foreach (var kind in prompt.AllowedKinds)
                {
                    var acadClass = Conversions.AcadClassOf(kind);
                    if (acadClass != null) options.AddAllowedClass(acadClass, false);
                }
            }
            foreach (var keyword in prompt.Keywords) options.Keywords.Add(keyword);

            var result = Editor.GetEntity(options);
            var status = Map(result.Status);
            if (status == HostPromptStatus.Keyword) return new EntityResult(status, CadEntityId.Null, default, result.StringResult);
            if (status != HostPromptStatus.OK) return new EntityResult(status, CadEntityId.Null, default);
            return new EntityResult(status, result.ObjectId.ToHost(), result.PickedPoint.TransformBy(Ucs).ToHost());
        }

        public EntityResult GetEntity(string message) => GetEntity(new EntityPrompt { Message = message });

        private static SelectionFilter? FilterOf(IReadOnlyList<CadEntityKind> kinds)
        {
            if (kinds.Count == 0) return null;
            string names = string.Join(",", kinds.Select(Conversions.DxfName).Where(name => !string.IsNullOrEmpty(name)).Distinct());
            return names.Length == 0 ? null : new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, names) });
        }

        public SelectionResult GetSelection(SelectionPrompt prompt)
        {
            var options = new PromptSelectionOptions();
            if (!string.IsNullOrEmpty(prompt.Message)) options.MessageForAdding = prompt.Message;
            string? pickedKeyword = null;
            if (prompt.Keywords.Count > 0)
            {
                foreach (var keyword in prompt.Keywords) options.Keywords.Add(keyword);
                options.MessageForAdding += " [" + string.Join("/", prompt.Keywords) + "]";
                options.KeywordInput += (sender, arguments) =>
                {
                    pickedKeyword = arguments.Input;
                    // Thoát khỏi vòng chọn ngay khi người dùng gõ từ khoá.
                    throw new Autodesk.AutoCAD.Runtime.Exception(Autodesk.AutoCAD.Runtime.ErrorStatus.OK, arguments.Input);
                };
            }

            PromptSelectionResult result;
            try
            {
                var filter = FilterOf(prompt.AllowedKinds);
                result = filter == null ? Editor.GetSelection(options) : Editor.GetSelection(options, filter);
            }
            catch (Autodesk.AutoCAD.Runtime.Exception) when (pickedKeyword != null)
            {
                return new SelectionResult(HostPromptStatus.Keyword, Array.Empty<CadEntityId>(), pickedKeyword);
            }

            var status = Map(result.Status);
            if (status != HostPromptStatus.OK || result.Value == null)
                return new SelectionResult(status, Array.Empty<CadEntityId>());
            return new SelectionResult(status, result.Value.GetObjectIds().Select(id => id.ToHost()).ToList());
        }

        public IReadOnlyList<CadEntityId> GetImpliedSelection()
        {
            var result = Editor.SelectImplied();
            if (result.Status != AcadPromptStatus.OK || result.Value == null) return Array.Empty<CadEntityId>();
            return result.Value.GetObjectIds().Select(id => id.ToHost()).ToList();
        }

        public void SetImpliedSelection(IReadOnlyList<CadEntityId> ids) =>
            Editor.SetImpliedSelection(ids.Select(id => id.ToAcad()).Where(id => !id.IsNull && !id.IsErased).ToArray());

        // ---------- Từ khoá, số, chuỗi ----------

        public KeywordResult GetKeyword(string message, IReadOnlyList<string> keywords, string? defaultKeyword = null, bool allowNone = true)
        {
            var options = new PromptKeywordOptions(message) { AllowNone = allowNone };
            foreach (var keyword in keywords) options.Keywords.Add(keyword);
            if (!string.IsNullOrEmpty(defaultKeyword)) options.Keywords.Default = defaultKeyword;
            options.AppendKeywordsToMessage = !message.Contains('[');
            var result = Editor.GetKeywords(options);
            var status = Map(result.Status);
            if (status == HostPromptStatus.None && !string.IsNullOrEmpty(defaultKeyword))
                return new KeywordResult(HostPromptStatus.OK, defaultKeyword!);
            return new KeywordResult(status, result.StringResult ?? string.Empty);
        }

        public NumberResult GetDouble(string message, double defaultValue, bool allowNone = true, bool allowZero = true, bool allowNegative = false)
        {
            var options = new PromptDoubleOptions(message)
            {
                DefaultValue = defaultValue,
                UseDefaultValue = true,
                AllowNone = allowNone,
                AllowZero = allowZero,
                AllowNegative = allowNegative
            };
            var result = Editor.GetDouble(options);
            var status = Map(result.Status);
            if (status == HostPromptStatus.None) return new NumberResult(HostPromptStatus.OK, defaultValue);
            return new NumberResult(status, status == HostPromptStatus.OK ? result.Value : defaultValue);
        }

        public NumberResult GetDistance(string message, double defaultValue, Point3? basePoint = null)
        {
            var options = new PromptDistanceOptions(message)
            {
                DefaultValue = defaultValue,
                UseDefaultValue = true,
                AllowNone = true,
                AllowNegative = false,
                AllowZero = false
            };
            if (basePoint.HasValue)
            {
                options.UseBasePoint = true;
                options.BasePoint = basePoint.Value.ToAcad().TransformBy(Ucs.Inverse());
            }
            var result = Editor.GetDistance(options);
            var status = Map(result.Status);
            if (status == HostPromptStatus.None) return new NumberResult(HostPromptStatus.OK, defaultValue);
            return new NumberResult(status, status == HostPromptStatus.OK ? result.Value : defaultValue);
        }

        public (HostPromptStatus Status, int Value) GetInteger(string message, int defaultValue, bool allowNone = true)
        {
            var options = new PromptIntegerOptions(message)
            {
                DefaultValue = defaultValue,
                UseDefaultValue = true,
                AllowNone = allowNone
            };
            var result = Editor.GetInteger(options);
            var status = Map(result.Status);
            if (status == HostPromptStatus.None) return (HostPromptStatus.OK, defaultValue);
            return (status, status == HostPromptStatus.OK ? result.Value : defaultValue);
        }

        public TextResult GetString(string message, string defaultValue = "", bool allowSpaces = true)
        {
            var options = new PromptStringOptions(message)
            {
                AllowSpaces = allowSpaces,
                DefaultValue = defaultValue,
                UseDefaultValue = !string.IsNullOrEmpty(defaultValue)
            };
            var result = Editor.GetString(options);
            var status = Map(result.Status);
            string value = result.StringResult ?? string.Empty;
            if (status == HostPromptStatus.OK && value.Length == 0) value = defaultValue;
            return new TextResult(status, value);
        }

        // ---------- Kéo đặt (jig) ----------

        public PlacementResult DragPlacement(IReadOnlyList<CadEntityId> builtAtOrigin, string message, bool allowRotate90 = true)
        {
            var database = _document.Database;
            var preview = new List<Entity>();
            using (var transaction = database.TransactionManager.StartTransaction())
            {
                foreach (var id in builtAtOrigin)
                {
                    var objectId = id.ToAcad();
                    if (objectId.IsNull || objectId.IsErased) continue;
                    try
                    {
                        if (transaction.GetObject(objectId, OpenMode.ForRead) is Entity entity && entity.Clone() is Entity clone)
                            preview.Add(clone);
                    }
                    catch (System.Exception exception) { Diagnostics.ErrorLog.Write("DragPlacement", exception); }
                }
                transaction.Abort();
            }
            if (preview.Count == 0) return new PlacementResult(HostPromptStatus.OK, Matrix4.Identity, Point3.Origin);

            var jig = new PlacementJig(preview, Ucs, message.TrimStart('\n').TrimEnd(':', ' '), allowRotate90);
            try
            {
                while (true)
                {
                    var result = Editor.Drag(jig);
                    if (result.Status == AcadPromptStatus.Keyword)
                    {
                        jig.Angle = (jig.Angle + Math.PI / 2) % (2 * Math.PI);
                        continue;
                    }
                    if (result.Status != AcadPromptStatus.OK) return new PlacementResult(Map(result.Status), Matrix4.Identity, default);
                    return new PlacementResult(HostPromptStatus.OK, jig.PlacementTransform().ToHost(), jig.Cursor.ToHost());
                }
            }
            catch (System.Exception exception)
            {
                Diagnostics.ErrorLog.Write("DragPlacement", exception);
                return new PlacementResult(HostPromptStatus.Error, Matrix4.Identity, default);
            }
            finally
            {
                foreach (var entity in preview) entity.Dispose();
            }
        }

        private sealed class PlacementJig : DrawJig
        {
            private readonly List<Entity> _preview;
            private readonly Matrix3d _ucs;
            private readonly string _message;
            private readonly bool _allowRotate90;
            private Point3d _cursor;

            public PlacementJig(List<Entity> preview, Matrix3d ucs, string message, bool allowRotate90)
            {
                _preview = preview;
                _ucs = ucs;
                _message = message;
                _allowRotate90 = allowRotate90;
                _cursor = Point3d.Origin.TransformBy(ucs);
            }

            public double Angle { get; set; }
            public Point3d Cursor => _cursor;

            public Matrix3d PlacementTransform()
            {
                var local = _cursor.TransformBy(_ucs.Inverse());
                return _ucs * Matrix3d.Displacement(local.GetAsVector()) * Matrix3d.Rotation(Angle, Vector3d.ZAxis, Point3d.Origin);
            }

            protected override SamplerStatus Sampler(JigPrompts prompts)
            {
                string text = _allowRotate90 ? $"{_message} [Xoay90] (góc hiện tại {Angle * 180 / Math.PI:0}°): " : $"{_message}: ";
                var options = new JigPromptPointOptions(text)
                {
                    UserInputControls = UserInputControls.Accept3dCoordinates | UserInputControls.NullResponseAccepted
                };
                if (_allowRotate90) options.Keywords.Add("Xoay90");
                var result = prompts.AcquirePoint(options);
                if (result.Status == AcadPromptStatus.Keyword) return SamplerStatus.OK;
                if (result.Status != AcadPromptStatus.OK) return SamplerStatus.Cancel;
                if (result.Value.DistanceTo(_cursor) < 1e-6) return SamplerStatus.NoChange;
                _cursor = result.Value;
                return SamplerStatus.OK;
            }

            protected override bool WorldDraw(WorldDraw draw)
            {
                var geometry = draw.Geometry;
                if (geometry == null) return true;
                geometry.PushModelTransform(PlacementTransform());
                foreach (var entity in _preview) geometry.Draw(entity);
                geometry.PopModelTransform();
                return true;
            }
        }

        // ---------- UCS & màn hình ----------

        public Matrix4 CurrentUcs => Ucs.ToHost();
        public Vector3 UcsZAxis => Ucs.CoordinateSystem3d.Zaxis.ToHost();

        public void Regen() => Editor.Regen();
        public void UpdateScreen() => Editor.UpdateScreen();

        public void ZoomTo(Extents3 extents)
        {
            using var view = Editor.GetCurrentView();
            var eyeToWorld = Matrix3d.Rotation(-view.ViewTwist, view.ViewDirection, view.Target) *
                             Matrix3d.Displacement(view.Target - Point3d.Origin) *
                             Matrix3d.PlaneToWorld(view.ViewDirection);
            var worldToEye = eyeToWorld.Inverse();
            var eyeExtents = new Extents3d(extents.Min.ToAcad(), extents.Min.ToAcad());
            eyeExtents.AddPoint(extents.Max.ToAcad());
            eyeExtents.TransformBy(worldToEye);
            double width = Math.Max(eyeExtents.MaxPoint.X - eyeExtents.MinPoint.X, 1e-3) * 1.1;
            double height = Math.Max(eyeExtents.MaxPoint.Y - eyeExtents.MinPoint.Y, 1e-3) * 1.1;
            double ratio = view.Width / view.Height;
            if (width / height < ratio) width = height * ratio; else height = width / ratio;
            view.Width = width;
            view.Height = height;
            view.CenterPoint = new Point2d((eyeExtents.MinPoint.X + eyeExtents.MaxPoint.X) / 2, (eyeExtents.MinPoint.Y + eyeExtents.MaxPoint.Y) / 2);
            Editor.SetCurrentView(view);
        }
    }
}
