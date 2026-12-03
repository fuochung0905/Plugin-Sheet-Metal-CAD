using System;
using System.Collections.Generic;

namespace Cad.Host
{
    /// <summary>Tạo entity vào một không gian (Model, Layout hiện hành hoặc định nghĩa block).</summary>
    public interface IEntityWriter
    {
        CadEntityId AddLine(Point3 start, Point3 end, EntityStyle? style = null);
        CadEntityId AddCircle(Point3 center, double radius, Vector3? normal = null, EntityStyle? style = null);
        /// <summary>Cung tròn: góc (radian) trong hệ OCS của pháp tuyến, ngược kim đồng hồ từ góc đầu tới góc cuối.</summary>
        CadEntityId AddArc(Point3 center, double radius, double startAngle, double endAngle, Vector3? normal = null, EntityStyle? style = null);
        /// <summary>Polyline 2D (đỉnh trong hệ OCS của pháp tuyến, tại cao độ <paramref name="elevation"/>).</summary>
        CadEntityId AddPolyline(IReadOnlyList<PolylineVertex> vertices, bool closed, double elevation = 0, Vector3? normal = null, EntityStyle? style = null);
        CadEntityId AddPolyline3d(IReadOnlyList<Point3> points, bool closed, EntityStyle? style = null);
        CadEntityId AddText(Point3 position, string text, double height, double rotation = 0, TextJustify justify = TextJustify.Left, EntityStyle? style = null);
        /// <summary>Chữ nhiều dòng; xuống dòng dùng "\P" như định dạng MText.</summary>
        CadEntityId AddMText(Point3 location, string contents, double height, double width = 0, Vector3? normal = null, EntityStyle? style = null);
        /// <summary>Đưa khối 3D (đang ở bộ nhớ) vào bản vẽ. Sau lệnh này khối thuộc bản vẽ — không Dispose nữa.</summary>
        CadEntityId AddSolid(ICadSolid solid, EntityStyle? style = null);
        CadEntityId AddBlockReference(string blockName, Matrix4 transform, EntityStyle? style = null);

        CadEntityId AddRotatedDimension(double angle, Point3 firstPoint, Point3 secondPoint, Point3 dimensionLinePoint, string text = "", DimensionAppearance? appearance = null, EntityStyle? style = null);
        CadEntityId AddAlignedDimension(Point3 firstPoint, Point3 secondPoint, Point3 dimensionLinePoint, string text = "", DimensionAppearance? appearance = null, EntityStyle? style = null);
        CadEntityId AddOrdinateDimension(bool alongX, Point3 origin, Point3 featurePoint, Point3 leaderEndPoint, string text = "", DimensionAppearance? appearance = null, EntityStyle? style = null);
        CadEntityId AddDiametricDimension(Point3 chordPoint, Point3 farChordPoint, double leaderLength, string text = "", DimensionAppearance? appearance = null, EntityStyle? style = null);
        CadEntityId AddTable(TableDefinition table, EntityStyle? style = null);
    }

    /// <summary>Dựng nội dung một định nghĩa block (toạ độ cục bộ của block).</summary>
    public interface IBlockBuilder : IEntityWriter
    {
        string Name { get; }
    }

    /// <summary>
    /// Giao dịch trên bản vẽ. Không Commit ⇒ mọi thay đổi bị huỷ khi Dispose.
    /// Bản thân giao dịch ghi vào Model Space; <see cref="CurrentSpace"/> ghi vào Layout/không gian đang mở.
    /// </summary>
    public interface ICadTransaction : IEntityWriter, IDisposable
    {
        void Commit();
        IEntityWriter CurrentSpace { get; }
        bool IsModelSpaceCurrent { get; }

        // ---------- Đọc ----------
        IEnumerable<CadEntityId> ModelSpaceEntities();
        IEnumerable<CadEntityId> CurrentSpaceEntities();
        EntityInfo GetInfo(CadEntityId id);
        bool Exists(CadEntityId id);
        Extents3? GetBounds(CadEntityId id);
        CadEntityId FindByHandle(long handle);
        /// <summary>Tách entity (block, region, polyline…) thành các đối tượng con — chỉ đọc, không thêm vào bản vẽ.</summary>
        IReadOnlyList<EntityInfo> Explode(CadEntityId id);

        // ---------- Sửa ----------
        void Transform(CadEntityId id, Matrix4 transform);
        void Erase(CadEntityId id);
        void SetStyle(CadEntityId id, EntityStyle style);
        /// <summary>Sao chép sâu (kèm metadata) vào Model Space; trả về ánh xạ id gốc → id bản sao.</summary>
        IReadOnlyDictionary<CadEntityId, CadEntityId> DeepClone(IReadOnlyList<CadEntityId> ids);
        /// <summary>Gom các entity vào một định nghĩa block mới (gốc = <paramref name="basePoint"/>), xoá bản gốc, chèn tham chiếu thay thế.</summary>
        CadEntityId GroupIntoBlock(IReadOnlyList<CadEntityId> ids, string blockName, Point3 basePoint);

        // ---------- Block & layer ----------
        bool HasBlock(string name);
        void DefineBlock(string name, Action<IBlockBuilder> build, string description = "");
        IEnumerable<CadEntityId> BlockContents(string name);
        void EnsureLayer(LayerDefinition layer);
        void EnsureLayer(string name, int colorIndex);
        /// <summary>Nạp kiểu nét từ file chuẩn; trả tên nếu thành công, rỗng nếu không có.</summary>
        string LoadLinetype(string name);
        IReadOnlyList<LayerDefinition> GetLayers();

        // ---------- Dữ liệu đính kèm (metadata) ----------
        /// <summary>Chuỗi (thường JSON) lưu trong từ điển mở rộng của entity theo khoá.</summary>
        string? ReadEntityData(CadEntityId id, string key);
        void WriteEntityData(CadEntityId id, string key, string value);
        void RemoveEntityData(CadEntityId id, string key);
        /// <summary>Danh sách khoá dữ liệu đang có trên entity.</summary>
        IReadOnlyList<string> GetEntityDataKeys(CadEntityId id);
        /// <summary>Nhãn ngắn gắn theo tên ứng dụng (XData) — dùng để lọc nhanh.</summary>
        string? ReadEntityTag(CadEntityId id, string applicationName);
        void WriteEntityTag(CadEntityId id, string applicationName, string value);
        /// <summary>Dữ liệu của cả bản vẽ (Named Objects Dictionary).</summary>
        string? ReadDocumentData(string key);
        void WriteDocumentData(string key, string value);

        // ---------- Khối 3D ----------
        /// <summary>Mở khối 3D trong bản vẽ để đọc/sửa (thay đổi ghi thẳng vào bản vẽ; Dispose không xoá khối).</summary>
        ICadSolid OpenSolid(CadEntityId id);
        /// <summary>Mọi khối 3D của entity (kể cả lồng trong block), là BẢN SAO đã đặt về WCS — phải Dispose.</summary>
        IReadOnlyList<ICadSolid> CollectSolidCopies(CadEntityId id);

        // ---------- Xuất ----------
        /// <summary>Xuất các entity ra DXF riêng, đổi layer theo bảng và dời theo ma trận.</summary>
        void ExportDxf(DxfExportRequest request);
    }

    public sealed class DxfExportRequest
    {
        public string FilePath { get; init; } = string.Empty;
        /// <summary>Entity nguồn → layer trong file đích.</summary>
        public IReadOnlyDictionary<CadEntityId, string> LayerOfEntity { get; init; } = new Dictionary<CadEntityId, string>();
        /// <summary>Layer đích cần tạo (tên → màu ACI); layer không có trong bảng thì giữ.</summary>
        public IReadOnlyDictionary<string, int> TargetLayers { get; init; } = new Dictionary<string, int>();
        public IReadOnlyCollection<string> NonPlottableLayers { get; init; } = Array.Empty<string>();
        public Matrix4 Transform { get; init; } = Matrix4.Identity;
        /// <summary>Phiên bản DXF: "R12", "R2000", "R2004", "R2007", "R2010", "R2013", "R2018".</summary>
        public string Version { get; init; } = "R2000";
        public bool StripEntityData { get; init; } = true;
    }
}
