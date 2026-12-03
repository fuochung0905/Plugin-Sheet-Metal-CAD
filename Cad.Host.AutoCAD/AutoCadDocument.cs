using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.GraphicsInterface;
using Autodesk.AutoCAD.PlottingServices;
using AcadApplication = Autodesk.AutoCAD.ApplicationServices.Core.Application;
using AcadDocument = Autodesk.AutoCAD.ApplicationServices.Document;

namespace Cad.Host.AutoCAD
{
    /// <summary>Bản vẽ phụ mở để đọc (không hiển thị) — ví dụ đọc BOM từ file DWG khác.</summary>
    internal sealed class SideDatabase : ICadDatabase
    {
        private readonly Database _database;

        public SideDatabase(string filePath)
        {
            FilePath = filePath;
            _database = new Database(false, true);
            _database.ReadDwgFile(filePath, FileOpenMode.OpenForReadAndAllShare, true, string.Empty);
            _database.CloseInput(true);
        }

        public string FilePath { get; }
        public ICadTransaction StartTransaction() => new AutoCadTransaction(_database);
        public ICadTransaction StartReadTransaction() => new AutoCadTransaction(_database, readOnly: true);
        public void Dispose() => _database.Dispose();
    }

    internal sealed class AutoCadDocument : ICadDocument
    {
        private readonly DocumentEvents _events;

        public AutoCadDocument(AcadDocument native)
        {
            Native = native;
            Editor = new AutoCadEditor(native);
            Transients = new TransientGraphics();
            Plot = new PlotService(native);
            _events = new DocumentEvents(native);
        }

        public AcadDocument Native { get; }
        public Database Database => Native.Database;

        public string Name => Native.Name;
        public string FilePath => Database.Filename ?? string.Empty;
        public ICadEditor Editor { get; }
        public ITransientGraphics Transients { get; }
        public IPlotService Plot { get; }
        public ICadDocumentEvents Events => _events;

        /// <summary>Từ palette/cửa sổ không modal (application context) tự khoá tài liệu cho đến khi transaction kết thúc.</summary>
        private IDisposable? AutoLock() =>
            AcadApplication.DocumentManager.IsApplicationContext ? Native.LockDocument() : null;

        public ICadTransaction StartTransaction() => new AutoCadTransaction(Database, readOnly: false, ownedLock: AutoLock());
        public ICadTransaction StartReadTransaction() => new AutoCadTransaction(Database, readOnly: true);

        public IDisposable Lock() => Native.LockDocument();

        public object? GetVariable(string name)
        {
            try { return AcadApplication.GetSystemVariable(name); }
            catch { return null; }
        }

        public void SetVariable(string name, object value) => AcadApplication.SetSystemVariable(name, value);

        public int InsertionUnits => (int)Database.Insunits;

        public string CommandInProgress => Native.CommandInProgress ?? string.Empty;

        public void RunCommand(params object[] arguments) => Native.Editor.Command(arguments);

        public void SendCommand(string commandText) => Native.SendStringToExecute(commandText, true, false, false);

        public IReadOnlyList<string> LayoutNames
        {
            get
            {
                var names = new List<(string Name, int TabOrder)>();
                using var transaction = Database.TransactionManager.StartOpenCloseTransaction();
                var layoutDictionary = (DBDictionary)transaction.GetObject(Database.LayoutDictionaryId, OpenMode.ForRead);
                foreach (DBDictionaryEntry entry in layoutDictionary)
                {
                    var layout = (Layout)transaction.GetObject(entry.Value, OpenMode.ForRead);
                    if (!layout.ModelType) names.Add((layout.LayoutName, layout.TabOrder));
                }
                transaction.Commit();
                return names.OrderBy(item => item.TabOrder).Select(item => item.Name).ToList();
            }
        }

        public string CurrentLayout
        {
            get => LayoutManager.Current.CurrentLayout;
            set
            {
                using (AutoLock()) LayoutManager.Current.CurrentLayout = value;
            }
        }

        public void Dispose()
        {
            _events.Detach();
            Transients.Clear();
        }

        // ================= Sự kiện tài liệu =================

        private sealed class DocumentEvents : ICadDocumentEvents
        {
            private readonly AcadDocument _document;
            private readonly Database _database;
            private bool _attached;

            public DocumentEvents(AcadDocument document)
            {
                _document = document;
                _database = document.Database;
                _document.CommandWillStart += OnCommandWillStart;
                _document.CommandEnded += OnCommandEnded;
                _document.CommandCancelled += OnCommandCancelled;
                _document.CommandFailed += OnCommandCancelled;
                _document.ImpliedSelectionChanged += OnSelectionChanged;
                _database.ObjectAppended += OnObjectAppended;
                _database.ObjectModified += OnObjectModified;
                _database.ObjectErased += OnObjectErased;
                _attached = true;
            }

            public event EventHandler<CadCommandEventArgs>? CommandWillStart;
            public event EventHandler<CadCommandEventArgs>? CommandEnded;
            public event EventHandler<CadObjectEventArgs>? ObjectAppended;
            public event EventHandler<CadObjectEventArgs>? ObjectModified;
            public event EventHandler<CadObjectEventArgs>? ObjectErased;
            public event EventHandler? SelectionChanged;

            private void OnCommandWillStart(object sender, CommandEventArgs arguments) =>
                CommandWillStart?.Invoke(this, new CadCommandEventArgs { CommandName = arguments.GlobalCommandName });

            private void OnCommandEnded(object sender, CommandEventArgs arguments) =>
                CommandEnded?.Invoke(this, new CadCommandEventArgs { CommandName = arguments.GlobalCommandName });

            private void OnCommandCancelled(object sender, CommandEventArgs arguments) =>
                CommandEnded?.Invoke(this, new CadCommandEventArgs { CommandName = arguments.GlobalCommandName, Cancelled = true });

            private void OnSelectionChanged(object sender, EventArgs arguments) => SelectionChanged?.Invoke(this, EventArgs.Empty);

            private void OnObjectAppended(object sender, ObjectEventArgs arguments)
            {
                if (ObjectAppended != null && arguments.DBObject is Entity)
                    ObjectAppended(this, new CadObjectEventArgs { Id = arguments.DBObject.ObjectId.ToHost() });
            }

            private void OnObjectModified(object sender, ObjectEventArgs arguments)
            {
                if (ObjectModified != null && arguments.DBObject is Entity)
                    ObjectModified(this, new CadObjectEventArgs { Id = arguments.DBObject.ObjectId.ToHost() });
            }

            private void OnObjectErased(object sender, ObjectErasedEventArgs arguments)
            {
                if (ObjectErased != null && arguments.Erased && arguments.DBObject is Entity)
                    ObjectErased(this, new CadObjectEventArgs { Id = arguments.DBObject.ObjectId.ToHost() });
            }

            public void Detach()
            {
                if (!_attached) return;
                _attached = false;
                try
                {
                    _document.CommandWillStart -= OnCommandWillStart;
                    _document.CommandEnded -= OnCommandEnded;
                    _document.CommandCancelled -= OnCommandCancelled;
                    _document.CommandFailed -= OnCommandCancelled;
                    _document.ImpliedSelectionChanged -= OnSelectionChanged;
                    _database.ObjectAppended -= OnObjectAppended;
                    _database.ObjectModified -= OnObjectModified;
                    _database.ObjectErased -= OnObjectErased;
                }
                catch { /* tài liệu đã đóng */ }
            }
        }

        // ================= Đồ hoạ tạm =================

        private sealed class TransientGraphics : ITransientGraphics
        {
            private readonly List<Entity> _drawables = new();

            public bool HasGraphics => _drawables.Count > 0;

            private void Add(Entity drawable, int colorIndex)
            {
                drawable.ColorIndex = colorIndex;
                TransientManager.CurrentTransientManager.AddTransient(drawable, TransientDrawingMode.DirectTopmost, 128, new IntegerCollection());
                _drawables.Add(drawable);
            }

            public void ShowBoxes(IEnumerable<Extents3> boxes, int colorIndex)
            {
                foreach (var box in boxes)
                {
                    var min = box.Min; var max = box.Max;
                    var corners = new[]
                    {
                        new Point3d(min.X, min.Y, min.Z), new Point3d(max.X, min.Y, min.Z), new Point3d(max.X, max.Y, min.Z), new Point3d(min.X, max.Y, min.Z),
                        new Point3d(min.X, min.Y, max.Z), new Point3d(max.X, min.Y, max.Z), new Point3d(max.X, max.Y, max.Z), new Point3d(min.X, max.Y, max.Z)
                    };
                    int[,] edges = { { 0, 1 }, { 1, 2 }, { 2, 3 }, { 3, 0 }, { 4, 5 }, { 5, 6 }, { 6, 7 }, { 7, 4 }, { 0, 4 }, { 1, 5 }, { 2, 6 }, { 3, 7 } };
                    for (int edge = 0; edge < edges.GetLength(0); edge++)
                        Add(new Line(corners[edges[edge, 0]], corners[edges[edge, 1]]), colorIndex);
                }
            }

            public void ShowPolylines(IEnumerable<IReadOnlyList<Point3>> polylines, int colorIndex)
            {
                foreach (var points in polylines)
                    for (int index = 0; index + 1 < points.Count; index++)
                        Add(new Line(points[index].ToAcad(), points[index + 1].ToAcad()), colorIndex);
            }

            public void Clear()
            {
                if (_drawables.Count == 0) return;
                var manager = TransientManager.CurrentTransientManager;
                foreach (var drawable in _drawables)
                {
                    try { manager.EraseTransient(drawable, new IntegerCollection()); } catch { }
                    drawable.Dispose();
                }
                _drawables.Clear();
            }
        }

        // ================= In PDF =================

        private sealed class PlotService : IPlotService
        {
            private const string PdfDevice = "DWG To PDF.pc3";
            private readonly AcadDocument _document;

            public PlotService(AcadDocument document) => _document = document;

            public int PlotLayoutsToPdf(IReadOnlyList<string> layoutNames, string outputPath, Action<string>? reportWarning = null)
            {
                if (PlotFactory.ProcessPlotState != ProcessPlotState.NotPlotting)
                    throw new CadOperationException("AutoCAD đang in một lệnh khác — thử lại sau.");
                if (layoutNames.Count == 0) return 0;

                var database = _document.Database;
                var layoutIds = new List<ObjectId>();
                using (var readTransaction = database.TransactionManager.StartOpenCloseTransaction())
                {
                    var layoutDictionary = (DBDictionary)readTransaction.GetObject(database.LayoutDictionaryId, OpenMode.ForRead);
                    foreach (var name in layoutNames)
                        if (layoutDictionary.Contains(name)) layoutIds.Add(layoutDictionary.GetAt(name));
                        else reportWarning?.Invoke($"Không có layout '{name}' — bỏ qua.");
                    readTransaction.Commit();
                }
                if (layoutIds.Count == 0) return 0;

                object previousBackgroundPlot = AcadApplication.GetSystemVariable("BACKGROUNDPLOT");
                string previousLayout = LayoutManager.Current.CurrentLayout;
                int plottedCount = 0;
                try
                {
                    AcadApplication.SetSystemVariable("BACKGROUNDPLOT", 0);
                    using (_document.LockDocument())
                    using (var transaction = database.TransactionManager.StartTransaction())
                    using (var plotEngine = PlotFactory.CreatePublishEngine())
                    using (var progressDialog = new PlotProgressDialog(false, layoutIds.Count, true))
                    {
                        progressDialog.set_PlotMsgString(PlotMessageIndex.DialogTitle, "MasterCAD — In bộ bản vẽ");
                        progressDialog.set_PlotMsgString(PlotMessageIndex.CancelJobButtonMessage, "Huỷ");
                        progressDialog.set_PlotMsgString(PlotMessageIndex.CancelSheetButtonMessage, "Huỷ trang");
                        progressDialog.set_PlotMsgString(PlotMessageIndex.SheetSetProgressCaption, "Bộ bản vẽ");
                        progressDialog.set_PlotMsgString(PlotMessageIndex.SheetProgressCaption, "Trang");
                        progressDialog.LowerPlotProgressRange = 0;
                        progressDialog.UpperPlotProgressRange = 100;
                        progressDialog.PlotProgressPos = 0;
                        progressDialog.OnBeginPlot();
                        progressDialog.IsVisible = true;
                        plotEngine.BeginPlot(progressDialog, null);

                        for (int sheetIndex = 0; sheetIndex < layoutIds.Count; sheetIndex++)
                        {
                            var layout = (Layout)transaction.GetObject(layoutIds[sheetIndex], OpenMode.ForRead);
                            LayoutManager.Current.CurrentLayout = layout.LayoutName;
                            var plotSettings = new PlotSettings(layout.ModelType);
                            plotSettings.CopyFrom(layout);
                            ApplyPdfDevice(plotSettings, layout, reportWarning);

                            var plotInfo = new PlotInfo { Layout = layout.ObjectId, OverrideSettings = plotSettings };
                            new PlotInfoValidator { MediaMatchingPolicy = MatchingPolicy.MatchEnabled }.Validate(plotInfo);

                            if (sheetIndex == 0)
                                plotEngine.BeginDocument(plotInfo, Path.GetFileNameWithoutExtension(_document.Name), null, 1, true, outputPath);

                            progressDialog.StatusMsgString = $"Đang in {layout.LayoutName} ({sheetIndex + 1}/{layoutIds.Count})";
                            progressDialog.OnBeginSheet();
                            progressDialog.LowerSheetProgressRange = 0;
                            progressDialog.UpperSheetProgressRange = 100;
                            progressDialog.SheetProgressPos = 0;

                            plotEngine.BeginPage(new PlotPageInfo(), plotInfo, sheetIndex == layoutIds.Count - 1, null);
                            plotEngine.BeginGenerateGraphics(null);
                            plotEngine.EndGenerateGraphics(null);
                            plotEngine.EndPage(null);
                            progressDialog.SheetProgressPos = 100;
                            progressDialog.OnEndSheet();
                            progressDialog.PlotProgressPos = (sheetIndex + 1) * 100 / layoutIds.Count;
                            plottedCount++;
                            if (progressDialog.IsPlotCancelled) break;
                        }

                        plotEngine.EndDocument(null);
                        progressDialog.PlotProgressPos = 100;
                        progressDialog.OnEndPlot();
                        plotEngine.EndPlot(null);
                        transaction.Commit();
                    }
                }
                finally
                {
                    AcadApplication.SetSystemVariable("BACKGROUNDPLOT", previousBackgroundPlot);
                    try { LayoutManager.Current.CurrentLayout = previousLayout; }
                    catch (Autodesk.AutoCAD.Runtime.Exception exception) { Diagnostics.ErrorLog.Write("PlotService", exception); }
                }
                return plottedCount;
            }

            /// <summary>Đặt "DWG To PDF.pc3", giữ khổ giấy của layout nếu có; không thì chọn khổ ISO gần nhất.</summary>
            private static void ApplyPdfDevice(PlotSettings plotSettings, Layout layout, Action<string>? reportWarning)
            {
                var validator = PlotSettingsValidator.Current;
                if (string.Equals(layout.PlotConfigurationName, PdfDevice, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(layout.CanonicalMediaName)) return;

                validator.SetPlotConfigurationName(plotSettings, PdfDevice, null);
                validator.RefreshLists(plotSettings);
                var mediaNames = validator.GetCanonicalMediaNameList(plotSettings).Cast<string>().ToList();
                string? media = mediaNames.FirstOrDefault(name => name.Equals(layout.CanonicalMediaName, StringComparison.OrdinalIgnoreCase));
                if (media == null)
                {
                    var paperSize = layout.PlotPaperSize;
                    double longSide = Math.Max(paperSize.X, paperSize.Y);
                    string isoName = longSide > 1000 ? "A0" : longSide > 700 ? "A1" : longSide > 500 ? "A2" : longSide > 350 ? "A3" : "A4";
                    media = mediaNames.FirstOrDefault(name => name.StartsWith($"ISO_full_bleed_{isoName}_", StringComparison.OrdinalIgnoreCase))
                            ?? mediaNames.FirstOrDefault(name => name.Contains(isoName))
                            ?? mediaNames.FirstOrDefault();
                    reportWarning?.Invoke($"Layout {layout.LayoutName}: khổ giấy cũ không có trên máy in PDF → dùng {media}.");
                }
                if (media != null) validator.SetCanonicalMediaName(plotSettings, media);
            }
        }
    }
}
