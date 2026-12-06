using System;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading;

namespace Cad.Host.MyCAD
{
    /// <summary>
    /// Thread-safe TCP newline-delimited JSON-RPC client talking to MyCAD's CadHostBridgeServer.
    /// </summary>
    public sealed class MyCadRpcClient : IDisposable
    {
        private readonly TcpClient _client;
        private readonly StreamReader _reader;
        private readonly StreamWriter _writer;
        private readonly object _sync = new();
        private int _nextId;
        private bool _disposed;

        public MyCadRpcClient(string host = "127.0.0.1", int port = 18450)
        {
            _client = new TcpClient();
            _client.Connect(host, port);
            var stream = _client.GetStream();
            _reader = new StreamReader(stream, Encoding.UTF8);
            _writer = new StreamWriter(stream, new UTF8Encoding(false)) { AutoFlush = true };
        }

        public JsonElement Call(string method, object? parameters = null)
        {
            lock (_sync)
            {
                if (_disposed) throw new ObjectDisposedException(nameof(MyCadRpcClient));
                int id = Interlocked.Increment(ref _nextId);
                string payload = JsonSerializer.Serialize(new { id, method, @params = parameters ?? new { } });
                _writer.WriteLine(payload);

                string? line = _reader.ReadLine();
                if (line == null)
                    throw new IOException("MyCAD bridge closed the connection.");

                using var doc = JsonDocument.Parse(line);
                var root = doc.RootElement;
                if (root.TryGetProperty("error", out var err) && err.ValueKind == JsonValueKind.String)
                    throw new InvalidOperationException($"MyCAD RPC '{method}' failed: {err.GetString()}");

                if (root.TryGetProperty("result", out var res))
                    return res.Clone();

                return default;
            }
        }

        public void Dispose()
        {
            lock (_sync)
            {
                if (_disposed) return;
                _disposed = true;
                try { _writer.Dispose(); } catch { }
                try { _reader.Dispose(); } catch { }
                try { _client.Dispose(); } catch { }
            }
        }
    }
}
