using System;
using System.Collections.Generic;
using System.Linq;

namespace Cad.Contracts.Common
{
    /// <summary>
    /// Cây quan hệ RootAssemblyId → AssemblyId → ParentId dựng từ danh sách metadata (thuần .NET).
    /// TRef là tham chiếu tới entity thật (ObjectId trong AutoCAD, hoặc chỉ số trong unit test).
    /// Chịu được dữ liệu hỏng: PartId trùng, ParentId trỏ tới cấu kiện đã xóa, vòng lặp cha-con.
    /// </summary>
    public sealed class PartTree<TRef>
    {
        public sealed class Node
        {
            public TRef Ref { get; }
            public MechanicalPartMeta Meta { get; }
            public Node(TRef r, MechanicalPartMeta meta) { Ref = r; Meta = meta; }
        }

        private readonly Dictionary<string, Node> _byPartId = new(StringComparer.Ordinal);
        private readonly Dictionary<string, List<Node>> _children = new(StringComparer.Ordinal);
        private readonly List<Node> _all = new();

        /// <summary>Các PartId xuất hiện nhiều lần (thường do COPY entity có metadata).</summary>
        public IReadOnlyList<Node> DuplicatePartIds { get; }

        /// <summary>Cấu kiện có ParentId nhưng cha không còn trong bản vẽ.</summary>
        public IReadOnlyList<Node> Orphans { get; }

        public IReadOnlyList<Node> All => _all;

        public PartTree(IEnumerable<(TRef Ref, MechanicalPartMeta Meta)> items)
        {
            var dups = new List<Node>();
            foreach (var (r, meta) in items)
            {
                if (meta == null) continue;
                var node = new Node(r, meta);
                _all.Add(node);
                if (string.IsNullOrEmpty(meta.PartId)) continue;
                if (!_byPartId.TryAdd(meta.PartId, node)) dups.Add(node);
            }

            var orphans = new List<Node>();
            foreach (var node in _all)
            {
                string pid = node.Meta.ParentId;
                if (string.IsNullOrEmpty(pid)) continue;
                if (pid == node.Meta.PartId || !_byPartId.ContainsKey(pid))
                {
                    orphans.Add(node);
                    continue;
                }
                if (!_children.TryGetValue(pid, out var list))
                    _children[pid] = list = new List<Node>();
                list.Add(node);
            }

            DuplicatePartIds = dups;
            Orphans = orphans;
            ResolveAssemblyChain();
        }

        public bool TryGet(string partId, out Node node) => _byPartId.TryGetValue(partId ?? string.Empty, out node!);

        public IReadOnlyList<Node> GetDirectChildren(string partId) =>
            _children.TryGetValue(partId ?? string.Empty, out var list) ? list : (IReadOnlyList<Node>)Array.Empty<Node>();

        /// <summary>Toàn bộ con cháu (BFS), an toàn với vòng lặp.</summary>
        public List<Node> GetDescendants(string partId)
        {
            var result = new List<Node>();
            var visited = new HashSet<string>(StringComparer.Ordinal) { partId ?? string.Empty };
            var queue = new Queue<string>();
            queue.Enqueue(partId ?? string.Empty);
            while (queue.Count > 0)
            {
                foreach (var child in GetDirectChildren(queue.Dequeue()))
                {
                    if (!visited.Add(child.Meta.PartId)) continue;
                    result.Add(child);
                    queue.Enqueue(child.Meta.PartId);
                }
            }
            return result;
        }

        /// <summary>Chuỗi cha từ gần đến xa (không gồm chính nó).</summary>
        public List<Node> GetAncestors(string partId)
        {
            var result = new List<Node>();
            var visited = new HashSet<string>(StringComparer.Ordinal) { partId ?? string.Empty };
            if (!TryGet(partId ?? string.Empty, out var cur)) return result;
            while (!string.IsNullOrEmpty(cur.Meta.ParentId) && TryGet(cur.Meta.ParentId, out var parent))
            {
                if (!visited.Add(parent.Meta.PartId)) break; // vòng lặp
                result.Add(parent);
                cur = parent;
            }
            return result;
        }

        /// <summary>Các nút không có cha hợp lệ (gốc của cây hiển thị).</summary>
        public IEnumerable<Node> GetRoots() =>
            _all.Where(n => string.IsNullOrEmpty(n.Meta.ParentId) || !_byPartId.ContainsKey(n.Meta.ParentId) || n.Meta.ParentId == n.Meta.PartId);

        public IEnumerable<Node> GetAssemblyMembers(string assemblyId) =>
            _all.Where(n => n.Meta.AssemblyId == assemblyId || n.Meta.RootAssemblyId == assemblyId);

        /// <summary>
        /// Điền AssemblyId/RootAssemblyId còn thiếu từ chuỗi cha (chỉ trong bộ nhớ) —
        /// giúp dữ liệu tạo bởi lệnh cũ vẫn gom cụm đúng mà không phải ghi lại DWG.
        /// </summary>
        private void ResolveAssemblyChain()
        {
            foreach (var node in _all)
            {
                var m = node.Meta;
                if (!string.IsNullOrEmpty(m.AssemblyId) && !string.IsNullOrEmpty(m.RootAssemblyId)) continue;

                var ancestors = GetAncestors(m.PartId);
                if (string.IsNullOrEmpty(m.AssemblyId))
                {
                    var p = ancestors.FirstOrDefault();
                    m.AssemblyId = p == null
                        ? string.Empty
                        : (!string.IsNullOrEmpty(p.Meta.AssemblyId) ? p.Meta.AssemblyId : p.Meta.PartId);
                }
                if (string.IsNullOrEmpty(m.RootAssemblyId))
                {
                    var top = ancestors.LastOrDefault();
                    m.RootAssemblyId = top == null
                        ? m.AssemblyId
                        : FirstNonEmpty(top.Meta.RootAssemblyId, top.Meta.AssemblyId, top.Meta.PartId);
                }
            }
        }

        private static string FirstNonEmpty(params string[] values) =>
            values.FirstOrDefault(v => !string.IsNullOrEmpty(v)) ?? string.Empty;
    }

    /// <summary>Quy tắc kế thừa định danh cụm khi gắn cấu kiện con vào cấu kiện cha.</summary>
    public static class PartHierarchy
    {
        /// <summary>
        /// Gán ParentId/AssemblyId/RootAssemblyId cho <paramref name="child"/> từ <paramref name="parent"/>.
        /// parent == null: cấu kiện gốc, dùng <paramref name="ownAssemblyId"/> (vd FrameId) nếu có.
        /// </summary>
        public static void Inherit(MechanicalPartMeta child, MechanicalPartMeta? parent, string? ownAssemblyId = null)
        {
            if (child == null) throw new ArgumentNullException(nameof(child));

            if (parent == null || parent.PartId == child.PartId)
            {
                child.ParentId = string.Empty;
                if (!string.IsNullOrEmpty(ownAssemblyId)) child.AssemblyId = ownAssemblyId!;
                if (string.IsNullOrEmpty(child.RootAssemblyId)) child.RootAssemblyId = child.AssemblyId;
                return;
            }

            child.ParentId = parent.PartId;
            child.AssemblyId = !string.IsNullOrEmpty(ownAssemblyId)
                ? ownAssemblyId!
                : (!string.IsNullOrEmpty(parent.AssemblyId) ? parent.AssemblyId : parent.PartId);
            child.RootAssemblyId = !string.IsNullOrEmpty(parent.RootAssemblyId)
                ? parent.RootAssemblyId
                : (!string.IsNullOrEmpty(parent.AssemblyId) ? parent.AssemblyId : parent.PartId);
            if (string.IsNullOrEmpty(child.Module)) child.Module = parent.Module;
        }

        /// <summary>
        /// Cấp lại định danh cho bản sao một cụm (PART_COPY): mọi PartId mới, mọi AssemblyId trong cụm đổi theo CÙNG một ánh xạ,
        /// quan hệ cha–con trong cụm giữ nguyên; cha nằm ngoài cụm bị cắt (bản sao là cụm độc lập).
        /// Trả về bản sao metadata theo đúng thứ tự đầu vào.
        /// </summary>
        public static List<MechanicalPartMeta> RemapForCopy(IReadOnlyList<MechanicalPartMeta> originals, string copiedRootPartId, bool detachFromOutside = true)
        {
            var partIdMap = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var original in originals)
                if (!string.IsNullOrEmpty(original.PartId) && !partIdMap.ContainsKey(original.PartId))
                    partIdMap[original.PartId] = Guid.NewGuid().ToString("N");

            var assemblyIdMap = new Dictionary<string, string>(StringComparer.Ordinal);
            string MapAssembly(string assemblyId)
            {
                if (string.IsNullOrEmpty(assemblyId)) return assemblyId;
                if (!detachFromOutside) return partIdMap.TryGetValue(assemblyId, out var mappedOwner) ? mappedOwner : assemblyId;   // mảng: giữ cụm cũ
                if (partIdMap.TryGetValue(assemblyId, out var mappedPartId)) return mappedPartId;   // cụm đặt tên theo PartId của cha
                if (!assemblyIdMap.TryGetValue(assemblyId, out var mappedAssemblyId))
                {
                    int dashIndex = assemblyId.IndexOf('-');
                    string prefix = dashIndex > 0 && dashIndex <= 6 ? assemblyId.Substring(0, dashIndex) : "CPY";
                    mappedAssemblyId = NewAssemblyId(prefix);
                    assemblyIdMap[assemblyId] = mappedAssemblyId;
                }
                return mappedAssemblyId;
            }

            var copiedRoot = originals.FirstOrDefault(original => original.PartId == copiedRootPartId);
            string newRootAssemblyId = copiedRoot != null ? MapAssembly(copiedRoot.AssemblyId) : string.Empty;

            var copies = new List<MechanicalPartMeta>(originals.Count);
            foreach (var original in originals)
            {
                var copy = original.Clone();
                copy.PartId = partIdMap.TryGetValue(original.PartId ?? string.Empty, out var newPartId) ? newPartId : Guid.NewGuid().ToString("N");
                copy.ParentId = partIdMap.TryGetValue(original.ParentId ?? string.Empty, out var newParentId) ? newParentId
                    : detachFromOutside ? string.Empty : original.ParentId ?? string.Empty;
                copy.AssemblyId = MapAssembly(original.AssemblyId);
                copy.RootAssemblyId = !detachFromOutside ? original.RootAssemblyId
                    : !string.IsNullOrEmpty(newRootAssemblyId) ? newRootAssemblyId : copy.AssemblyId;
                copy.IsDirty = false;
                copy.DirtyReason = string.Empty;
                copy.ParentFrameAtSync = Array.Empty<double>();
                copy.ParentSizeAtSync = Array.Empty<double>();
                copy.OwnFrameAtSync = Array.Empty<double>();
                copy.Released = false;                 // bản sao là thiết kế mới, chưa phát hành
                copy.ReleasedRevision = string.Empty;
                copy.CreatedUtc = DateTime.UtcNow;
                copy.ModifiedUtc = DateTime.UtcNow;
                copies.Add(copy);
            }
            return copies;
        }

        /// <summary>Tạo mã cụm mới, có tiền tố dễ đọc (vd "FRM-1a2b3c4d").</summary>
        public static string NewAssemblyId(string prefix)
        {
            string p = string.IsNullOrWhiteSpace(prefix) ? "ASM" : prefix.Trim().ToUpperInvariant();
            return $"{p}-{Guid.NewGuid().ToString("N").Substring(0, 12)}";
        }
    }
}
