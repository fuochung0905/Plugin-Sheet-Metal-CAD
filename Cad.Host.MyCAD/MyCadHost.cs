using System;
using System.Collections.Generic;
using System.Reflection;

namespace Cad.Host.MyCAD
{
    internal sealed class MyCadTransientGraphics : ITransientGraphics
    {
        public bool HasGraphics { get; private set; }
        public void ShowBoxes(IEnumerable<Extents3> boxes, int colorIndex) => HasGraphics = true;
        public void ShowPolylines(IEnumerable<IReadOnlyList<Point3>> polylines, int colorIndex) => HasGraphics = true;
        public void Clear() => HasGraphics = false;
    }

    internal sealed class MyCadPlotService : IPlotService
    {
        public int PlotLayoutsToPdf(IReadOnlyList<string> layoutNames, string outputPath, Action<string>? reportWarning = null)
        {
            reportWarning?.Invoke("PlotLayoutsToPdf is not yet implemented on MyCAD.");
            return 0;
        }
    }

    internal sealed class MyCadDocumentEvents : ICadDocumentEvents
    {
        public event EventHandler<CadCommandEventArgs>? CommandWillStart;
        public event EventHandler<CadCommandEventArgs>? CommandEnded;
        public event EventHandler<CadObjectEventArgs>? ObjectAppended;
        public event EventHandler<CadObjectEventArgs>? ObjectModified;
        public event EventHandler<CadObjectEventArgs>? ObjectErased;
        public event EventHandler? SelectionChanged;
    }

    internal sealed class MyCadDocument : ICadDocument
    {
        private readonly MyCadRpcClient _rpc;
        private readonly string _name;
        private readonly string _filePath;

        public MyCadDocument(MyCadRpcClient rpc)
        {
            _rpc = rpc;
            var info = _rpc.Call("host.info");
            _name = info.GetProperty("DocumentName").GetString() ?? "Drawing1.dwg";
            _filePath = info.GetProperty("FilePath").GetString() ?? "";
            Editor = new MyCadEditor(_rpc);
        }

        public string Name => _name;
        public string FilePath => _filePath;
        public ICadEditor Editor { get; }
        public int InsertionUnits => 4;
        public string CommandInProgress => string.Empty;
        public IReadOnlyList<string> LayoutNames => new[] { "Model" };
        public string CurrentLayout { get => "Model"; set { } }
        public ITransientGraphics Transients { get; } = new MyCadTransientGraphics();
        public IPlotService Plot { get; } = new MyCadPlotService();
        public ICadDocumentEvents Events { get; } = new MyCadDocumentEvents();

        public ICadTransaction StartTransaction() => new MyCadTransaction(_rpc, readOnly: false);
        public ICadTransaction StartReadTransaction() => new MyCadTransaction(_rpc, readOnly: true);
        public IDisposable Lock() => NoopDisposable.Instance;
        public object? GetVariable(string name) => null;
        public void SetVariable(string name, object value) { }
        public void RunCommand(params object[] arguments) { }
        public void SendCommand(string commandText) { }
        public void Dispose() { }

        private sealed class NoopDisposable : IDisposable
        {
            public static readonly NoopDisposable Instance = new();
            public void Dispose() { }
        }
    }

    /// <summary>
    /// ICadHost implementation for MyCAD Studio, communicating over local TCP JSON-RPC.
    /// </summary>
    public sealed class MyCadHost : ICadHost, IDisposable
    {
        public const int DefaultPort = 18450;

        private static MyCadHost? _instance;
        private readonly MyCadRpcClient _rpc;
        private readonly MyCadDocument _activeDoc;
        private readonly List<ICadModule> _modules = new();
        private readonly Dictionary<string, Action> _commands = new(StringComparer.OrdinalIgnoreCase);

        private MyCadHost(string host, int port)
        {
            _rpc = new MyCadRpcClient(host, port);
            _activeDoc = new MyCadDocument(_rpc);
            Solids = new MyCadSolidFactory(_rpc);
            Ui = new MyCadUiService();
        }

        public static MyCadHost? Instance => _instance;

        public static ICadHost Initialize(string host = "127.0.0.1", int port = DefaultPort)
        {
            if (_instance != null) return _instance;
            _instance = new MyCadHost(host, port);
            CadHost.Initialize(_instance);
            return _instance;
        }

        public static void Terminate()
        {
            if (_instance == null) return;
            foreach (var mod in _instance._modules)
            {
                try { mod.Terminate(); } catch { }
            }
            _instance.Dispose();
            _instance = null;
        }

        public string ProductName => "MyCAD Studio";
        public ICadDocument? ActiveDocument => _activeDoc;
        public IReadOnlyList<ICadDocument> Documents => new ICadDocument[] { _activeDoc };
        public ISolidFactory Solids { get; }
        public IUiService Ui { get; }

        public ICadDatabase OpenDrawingForRead(string filePath) => _activeDoc;

        public IDisposable RegisterTransformGuard(Func<ICadDatabase, CadEntityId, string?> blockReason) =>
            new GuardHandle();

        public IDisposable SuspendTransformGuards() => new GuardHandle();

        public event EventHandler<CadDocumentEventArgs>? DocumentActivated;
        public event EventHandler<CadDocumentEventArgs>? DocumentClosing;
        public event EventHandler<string>? ModelChanged;

        public void NotifyModelChanged(string source)
        {
            _rpc.Call("host.notifyModelChanged", new { source });
            ModelChanged?.Invoke(this, source);
        }

        public void LoadModule(Assembly assembly)
        {
            foreach (var attr in assembly.GetCustomAttributes<CadModuleAttribute>())
            {
                if (Activator.CreateInstance(attr.ModuleType) is ICadModule module)
                {
                    module.Initialize(this);
                    _modules.Add(module);
                }
            }
            RegisterCommandsFromAssembly(assembly);
        }

        public void RegisterCommandsFromAssembly(Assembly assembly)
        {
            foreach (var type in assembly.GetTypes())
            {
                object? instance = null;
                foreach (var method in type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static))
                {
                    var cmdAttr = method.GetCustomAttribute<CadCommandAttribute>();
                    if (cmdAttr == null || method.GetParameters().Length != 0) continue;
                    if (!method.IsStatic && instance == null)
                        instance = Activator.CreateInstance(type);
                    var target = method.IsStatic ? null : instance;
                    _commands[cmdAttr.Name] = () => method.Invoke(target, null);
                }
            }
        }

        public bool ExecuteRegisteredCommand(string name)
        {
            if (_commands.TryGetValue(name, out var action))
            {
                action();
                return true;
            }
            return false;
        }

        public void Dispose()
        {
            _rpc.Dispose();
        }

        private sealed class GuardHandle : IDisposable
        {
            public void Dispose() { }
        }
    }
}
