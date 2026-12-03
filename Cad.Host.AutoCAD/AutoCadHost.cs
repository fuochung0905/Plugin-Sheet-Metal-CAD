using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using AcadApplication = Autodesk.AutoCAD.ApplicationServices.Application;
using AcadDocument = Autodesk.AutoCAD.ApplicationServices.Document;

namespace Cad.Host.AutoCAD
{
    /// <summary>Database AutoCAD đang mở sẵn (không sở hữu, Dispose không làm gì).</summary>
    internal sealed class BorrowedDatabase : ICadDatabase
    {
        private readonly Database _database;
        public BorrowedDatabase(Database database) => _database = database;
        public string FilePath => _database.Filename ?? string.Empty;
        public ICadTransaction StartTransaction() => new AutoCadTransaction(_database);
        public ICadTransaction StartReadTransaction() => new AutoCadTransaction(_database, readOnly: true);
        public void Dispose() { }
    }

    /// <summary>
    /// Điểm vào duy nhất của nền AutoCAD. Gọi <see cref="Initialize"/> một lần trong IExtensionApplication.Initialize,
    /// sau đó <see cref="LoadModule"/> cho từng assembly module (đã viết bằng Cad.Host, không tham chiếu Autodesk).
    /// </summary>
    public sealed class AutoCadHost : ICadHost
    {
        private static AutoCadHost? _instance;
        private readonly Dictionary<AcadDocument, AutoCadDocument> _documents = new();
        private readonly List<ICadModule> _modules = new();
        private readonly Dictionary<Type, object> _commandInstances = new();
        private readonly HashSet<string> _registeredCommands = new(StringComparer.OrdinalIgnoreCase);
        private readonly List<Func<ICadDatabase, CadEntityId, string?>> _transformGuards = new();
        private GuardOverrule? _guardOverrule;
        private int _guardSuspendCount;

        private AutoCadHost() { }

        /// <summary>Khởi tạo nền AutoCAD và gán CadHost.Current. Gọi nhiều lần vẫn an toàn.</summary>
        public static ICadHost Initialize()
        {
            if (_instance != null) return _instance;
            _instance = new AutoCadHost();
            CadHost.Initialize(_instance);
            var documentManager = AcadApplication.DocumentManager;
            documentManager.DocumentActivated += _instance.OnDocumentActivated;
            documentManager.DocumentToBeDestroyed += _instance.OnDocumentToBeDestroyed;
            return _instance;
        }

        public string ProductName => $"AutoCAD {AcadApplication.Version}";
        public ISolidFactory Solids { get; } = new SolidFactory();
        public IUiService Ui { get; } = new UiService();

        // ================= Tài liệu =================

        internal AutoCadDocument Wrap(AcadDocument document)
        {
            if (!_documents.TryGetValue(document, out var wrapper))
            {
                wrapper = new AutoCadDocument(document);
                _documents[document] = wrapper;
            }
            return wrapper;
        }

        public ICadDocument? ActiveDocument
        {
            get
            {
                var document = AcadApplication.DocumentManager.MdiActiveDocument;
                return document == null ? null : Wrap(document);
            }
        }

        public IReadOnlyList<ICadDocument> Documents =>
            AcadApplication.DocumentManager.Cast<AcadDocument>().Select(Wrap).ToList<ICadDocument>();

        public ICadDatabase OpenDrawingForRead(string filePath)
        {
            foreach (AcadDocument document in AcadApplication.DocumentManager)
                if (string.Equals(document.Database.Filename, filePath, StringComparison.OrdinalIgnoreCase))
                    return new BorrowedDatabase(document.Database);
            return new SideDatabase(filePath);
        }

        private ICadDatabase DatabaseOf(Database database)
        {
            foreach (var pair in _documents)
                if (pair.Key.Database == database) return pair.Value;
            return new BorrowedDatabase(database);
        }

        public event EventHandler<CadDocumentEventArgs>? DocumentActivated;
        public event EventHandler<CadDocumentEventArgs>? DocumentClosing;
        public event EventHandler<string>? ModelChanged;

        public void NotifyModelChanged(string source) => ModelChanged?.Invoke(this, source);

        private void OnDocumentActivated(object sender, DocumentCollectionEventArgs arguments) =>
            DocumentActivated?.Invoke(this, new CadDocumentEventArgs(arguments.Document == null ? null : Wrap(arguments.Document)));

        private void OnDocumentToBeDestroyed(object sender, DocumentCollectionEventArgs arguments)
        {
            if (arguments.Document == null) return;
            if (_documents.TryGetValue(arguments.Document, out var wrapper))
            {
                DocumentClosing?.Invoke(this, new CadDocumentEventArgs(wrapper));
                wrapper.Dispose();
                _documents.Remove(arguments.Document);
            }
        }

        // ================= Chặn dời/xoay =================

        public IDisposable RegisterTransformGuard(Func<ICadDatabase, CadEntityId, string?> blockReason)
        {
            _transformGuards.Add(blockReason);
            if (_guardOverrule == null)
            {
                _guardOverrule = new GuardOverrule(this);
                Overrule.AddOverrule(RXObject.GetClass(typeof(Entity)), _guardOverrule, false);
                Overrule.Overruling = true;
            }
            return new Disposer(() =>
            {
                _transformGuards.Remove(blockReason);
                if (_transformGuards.Count == 0 && _guardOverrule != null)
                {
                    Overrule.RemoveOverrule(RXObject.GetClass(typeof(Entity)), _guardOverrule);
                    _guardOverrule = null;
                }
            });
        }

        public IDisposable SuspendTransformGuards()
        {
            _guardSuspendCount++;
            return new Disposer(() => _guardSuspendCount = Math.Max(0, _guardSuspendCount - 1));
        }

        private sealed class GuardOverrule : TransformOverrule
        {
            private readonly AutoCadHost _host;
            private DateTime _lastMessageUtc = DateTime.MinValue;

            public GuardOverrule(AutoCadHost host) => _host = host;

            public override void TransformBy(Entity entity, Matrix3d transform)
            {
                if (_host._guardSuspendCount == 0 && entity.Database != null && !entity.ObjectId.IsNull)
                {
                    string? reason = null;
                    try
                    {
                        var database = _host.DatabaseOf(entity.Database);
                        var id = entity.ObjectId.ToHost();
                        foreach (var guard in _host._transformGuards.ToList())
                        {
                            reason = guard(database, id);
                            if (reason != null) break;
                        }
                    }
                    catch (System.Exception exception) { Diagnostics.ErrorLog.Write("TransformGuard", exception); }

                    if (reason != null)
                    {
                        if ((DateTime.UtcNow - _lastMessageUtc).TotalSeconds > 2)
                        {
                            _lastMessageUtc = DateTime.UtcNow;
                            AcadApplication.DocumentManager.MdiActiveDocument?.Editor.WriteMessage("\n[MasterCAD] " + reason);
                        }
                        return;
                    }
                }
                base.TransformBy(entity, transform);
            }
        }

        private sealed class Disposer : IDisposable
        {
            private Action? _action;
            public Disposer(Action action) => _action = action;
            public void Dispose() { _action?.Invoke(); _action = null; }
        }

        // ================= Module & lệnh =================

        /// <summary>
        /// Nạp một assembly module: tạo các ICadModule khai báo bằng [assembly: CadModule(...)],
        /// gọi Initialize, dựng ribbon, rồi đăng ký mọi phương thức có [CadCommand].
        /// Phương thức lệnh có thể static hoặc instance (instance: một đối tượng dùng chung cho mỗi lớp).
        /// </summary>
        public void LoadModule(Assembly assembly)
        {
            foreach (var attribute in assembly.GetCustomAttributes<CadModuleAttribute>())
            {
                try
                {
                    if (Activator.CreateInstance(attribute.ModuleType) is not ICadModule module) continue;
                    module.Initialize(this);
                    _modules.Add(module);
                }
                catch (System.Exception exception)
                {
                    Diagnostics.ErrorLog.Write($"LoadModule {attribute.ModuleType.FullName}", exception);
                }
            }
            RegisterCommands(assembly);
        }

        /// <summary>Dựng ribbon của mọi module đã nạp (gọi sau khi nạp xong tất cả module).</summary>
        public void BuildModuleRibbons()
        {
            foreach (var module in _modules)
            {
                try
                {
                    foreach (var tab in module.GetRibbonTabs()) Ui.Ribbon.AddOrReplaceTab(tab);
                }
                catch (System.Exception exception) { Diagnostics.ErrorLog.Write($"Ribbon {module.Name}", exception); }
            }
        }

        public IReadOnlyList<ICadModule> Modules => _modules;

        public void RegisterCommands(Assembly assembly)
        {
            Type[] types;
            try { types = assembly.GetTypes(); }
            catch (ReflectionTypeLoadException exception) { types = exception.Types.Where(type => type != null).ToArray()!; }

            const BindingFlags Flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;
            foreach (var type in types)
            {
                foreach (var method in type.GetMethods(Flags))
                {
                    var attribute = method.GetCustomAttribute<CadCommandAttribute>();
                    if (attribute == null) continue;
                    if (method.GetParameters().Length != 0)
                    {
                        Diagnostics.ErrorLog.Write("RegisterCommands", new InvalidOperationException($"Lệnh {attribute.Name}: phương thức {type.Name}.{method.Name} không được có tham số."));
                        continue;
                    }
                    RegisterCommand(attribute, type, method);
                }
            }
        }

        private void RegisterCommand(CadCommandAttribute attribute, Type type, MethodInfo method)
        {
            if (!_registeredCommands.Add(attribute.Name))
            {
                Diagnostics.ErrorLog.Write("RegisterCommands", new InvalidOperationException($"Lệnh {attribute.Name} bị khai báo trùng ({type.FullName}.{method.Name}) — bỏ qua."));
                return;
            }

            var flags = CommandFlags.Modal;
            if (attribute.Options.HasFlag(CadCommandOptions.UsePickSet)) flags |= CommandFlags.UsePickSet | CommandFlags.Redraw;
            if (attribute.Options.HasFlag(CadCommandOptions.Session)) flags = (flags & ~CommandFlags.Modal) | CommandFlags.Session;
            if (attribute.Options.HasFlag(CadCommandOptions.Transparent)) flags = (flags & ~CommandFlags.Modal) | CommandFlags.Transparent;
            if (attribute.Options.HasFlag(CadCommandOptions.NoUndoMarker)) flags |= CommandFlags.NoUndoMarker;

            string commandName = attribute.Name;
            void Callback()
            {
                try
                {
                    object? target = null;
                    if (!method.IsStatic)
                    {
                        if (!_commandInstances.TryGetValue(type, out target))
                        {
                            target = Activator.CreateInstance(type, nonPublic: true)!;
                            _commandInstances[type] = target;
                        }
                    }
                    method.Invoke(target, null);
                }
                catch (TargetInvocationException exception) when (exception.InnerException != null)
                {
                    ReportCommandError(commandName, exception.InnerException);
                }
                catch (System.Exception exception)
                {
                    ReportCommandError(commandName, exception);
                }
            }

            try
            {
                Autodesk.AutoCAD.Internal.Utils.AddCommand(attribute.Group, commandName, commandName, flags, Callback);
            }
            catch (System.Exception exception)
            {
                Diagnostics.ErrorLog.Write($"AddCommand {commandName}", exception);
            }
        }

        private static void ReportCommandError(string commandName, System.Exception exception)
        {
            Diagnostics.ErrorLog.Write(commandName, exception);
            try
            {
                AcadApplication.DocumentManager.MdiActiveDocument?.Editor.WriteMessage(
                    $"\n[{commandName}] Lỗi: {exception.Message} (chi tiết trong {Diagnostics.ErrorLog.LogFolder})");
            }
            catch { }
        }

        /// <summary>Gọi khi AutoCAD tắt (IExtensionApplication.Terminate).</summary>
        public static void Terminate()
        {
            if (_instance == null) return;
            foreach (var module in _instance._modules)
            {
                try { module.Terminate(); }
                catch (System.Exception exception) { Diagnostics.ErrorLog.Write($"Terminate {module.Name}", exception); }
            }
        }

        public static AutoCadHost? Instance => _instance;
    }
}
