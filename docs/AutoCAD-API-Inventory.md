# Kiểm kê API AutoCAD của MasterCAD Suite

## Phạm vi

Kiểm tra mã nguồn ở sáu project plugin và lớp `Cad.Host.AutoCAD`. Phần danh mục bên dưới lấy các tham chiếu kiểu và tên member Autodesk từ metadata của bảy DLL `Acad2025_Debug`. Danh mục gộp các overload có cùng tên. Hằng số đã inline, thuộc tính được tìm qua reflection và câu lệnh gửi bằng chuỗi cần đối chiếu với mã nguồn.

`MyCad_Debug` biên dịch các lời gọi Autodesk trực tiếp dựa trên `MyCAD.AutoCAD.Compat`. `Cad.Host.AutoCAD` chạy cấu hình AutoCAD. `Cad.Host.MyCAD` dùng một đường JSON-RPC riêng cho MyCAD Python. Việc build hoặc test lớp tương thích C# không xác nhận hành vi của đường RPC.

## Đối chiếu theo nhóm

| Kiểu hoặc lớp API | Nơi sử dụng | Thực thi ở MyCAD |
| --- | --- | --- |
| `Solid3d` · `CreateBox`, `CreateFrustum`, `CreateSphere`, `CreateWedge`, `Extrude`, `Revolve` | MechanicalToolkit, MeshToSolid, PressureVessel, adapter AutoCAD | B-rep OCCT, dùng trực tiếp từ shim và hiển thị qua mesh tessellation |
| `Solid3d` · `BooleanOperation`, `CheckInterference`, `Slice`, `GetSection`, `MassProperties`, `IsNull`, `Clone`, `TransformBy`, `GeometricExtents` | SheetMetalLaser, MechanicalToolkit, MeshToSolid, PressureVessel, adapter AutoCAD | OCCT. Thể tích và trọng tâm được tính từ solid. Mặt cắt có lỗ trả về `Region` |
| `Region` · `CreateFromCurves`, `Area`, `BooleanOperation`, `Explode` | SheetMetalLaser, MechanicalToolkit, adapter AutoCAD | OCCT. Nối các đoạn thành wire phẳng. Hỗ trợ line, arc, circle, polyline có bulge và polyline 3D dạng đoạn thẳng. Đường biên khác line/circle được lấy mẫu khi explode |
| `Curve`, `Line`, `Circle`, `Arc`, `Polyline`, `Polyline3d` | AutoCAD.Shared, SheetMetalLaser, MechanicalToolkit, adapter AutoCAD | Hình học giải tích cho đầu/cuối, chiều dài, điểm theo khoảng cách, bulge, diện tích và biến đổi trong mặt phẳng đối tượng. `Polyline.Explode` tách đoạn thẳng và cung |
| `SubDMesh` · `Vertices`, `FaceArray`, `SetSubDMesh`, `ConvertToSolid` | MeshToSolid, adapter AutoCAD | OCCT khâu các mặt phẳng của lưới kín thành solid. Chuyển smooth subdivision chưa hỗ trợ |
| `Database` · `DeepCloneObjects`, `WblockCloneObjects`, `Wblock`, `DxfOut`, `ReadDwgFile` | SheetMetalLaser, AutoCAD.Shared, MechanicalToolkit, adapter AutoCAD | Clone entity sang model space/block đích. ACadSharp đọc/ghi hình học model space cơ bản, gồm polyline có bulge, line, arc, circle, point và text. Solid ACIS, block và thuộc tính, layout giấy và đầy đủ kiểu đối tượng DWG/DXF còn thiếu |
| `BlockReference` · `BlockTransform`, `TransformBy`, `Explode` | MechanicalToolkit, AutoCAD.Shared, adapter AutoCAD | Biến đổi đối tượng và bản sao của entity con trong định nghĩa của cùng một database. Còn thiếu dynamic block, sao chép định nghĩa block giữa các bản vẽ và hiển thị WPF đầy đủ |
| `Editor` · `GetEntity`, `GetSelection` | Các lệnh tương tác của plugin | Dùng ObjectId của entity tương thích đã có trong viewport. Filter đã đối chiếu có loại DXF và layer. Chọn mới trong lúc prompt và ánh xạ entity dựng sẵn/native của MyCAD còn thiếu |
| `DatabaseServices`, `ApplicationServices`, `EditorInput`, `PlottingServices`, `GraphicsInterface`, `Autodesk.Windows` | Giao dịch, metadata, layout, plot, transient graphics, palette và ribbon | Có shim hiện hữu. Chưa tương đương AutoCAD về rollback, event/document lifecycle, plot PDF/layout, transient graphics, selection nâng cao, dictionary/XData và UI host |

## Nguồn hình học đã đối chiếu

- `OCCT` là kernel đã có trong MyCAD. Cầu nối dùng `BRepPrimAPI`, `BRepAlgoAPI`, `BRepBuilderAPI`, `BRepGProp` và `BRepMesh`.
- `solidcraft/solidcore` có bề mặt API sweep, B-rep và offset riêng của Rust. `usd-brep` cung cấp SMLib/SM_API cùng chuyển đổi B-rep tới OpenUSD. Đợt này dùng kernel OCCT đã được tích hợp để tránh đưa thêm định dạng B-rep và vòng đời đối tượng vào plugin C#.
- Xuất/đọc DXF dùng ACadSharp, thư viện MyCAD desktop đã tham chiếu.

## Lệnh 3D Modeling trong MasterCAD for MyCAD

Nạp `MasterCAD.dll` từ cấu hình `MyCad_Release` trong MyCAD. Tab **3D Modeling** dùng các lệnh sau qua bộ tương thích `MyCAD.AutoCAD.Compat` và kernel OCCT.

| Nhóm | Lệnh |
|---|---|
| Khối cơ bản | `M3D_BOX`, `M3D_CYLINDER`, `M3D_CONE`, `M3D_SPHERE`, `M3D_WEDGE`, `M3D_TORUS`, `M3D_PYRAMID` |
| Biên dạng và tạo hình | `M3D_REGION`, `M3D_REGIONCUT`, `M3D_EXTRUDE`, `M3D_EXTRUDEDIR`, `M3D_REVOLVE`, `M3D_SWEEP`, `M3D_LOFT` |
| Boolean và mặt cắt | `M3D_UNION`, `M3D_SUBTRACT`, `M3D_INTERSECT`, `M3D_SLICE`, `M3D_SECTION`, `M3D_INTERFERENCE` |
| Chỉnh sửa và đo | `M3D_FILLET`, `M3D_CHAMFER`, `M3D_SHELL`, `M3D_PRESSPULL`, `M3D_MOVE`, `M3D_ROTATE`, `M3D_SCALE`, `M3D_MIRROR`, `M3D_MASSPROP` |

Biên dạng phẳng có thể gồm đường thẳng, đường tròn, cung và polyline. Dùng `M3D_REGIONCUT` để khoét lỗ trước khi đùn, quét hoặc loft. Loft yêu cầu chọn tiết diện theo thứ tự. Khi có lỗ, các tiết diện cần cùng số vòng và thứ tự tương ứng. Đặt biên dạng sweep ở đầu đường dẫn. Press Pull tác động theo pháp tuyến của mặt phẳng được chọn. Dùng bắt điểm khi chỉ định cạnh bo, cạnh vát hoặc mặt mở vỏ.

Trong MyCAD, các phép chỉnh sửa trên hoạt động với solid OCCT trong bản vẽ đang mở. Luồng xuất DWG/DXF hiện có có thể lưu hình học dưới dạng lưới mặt.

## Kiểm chứng tự động

- Build thành công ứng dụng MyCAD desktop x64, gồm DLL native OCCT và C++/CLI.
- Build thành công `AutoCADPlugins2025.sln` ở `MyCad_Debug|x64` và `Acad2025_Debug|x64`. Lượt build AutoCAD dùng `-p:SkipDesktopShortcut=true`.
- xUnit cấu hình `MyCad_Debug|x64` chạy 86 test, không lỗi hay bỏ qua. Test mới kiểm tra hình học OCCT, co ống MechanicalToolkit, chuyển lưới kín và round-trip DXF R2000. Hai test bridge Python thực sự tạo kết nối localhost.
- Bộ `MyCAD.CSharp.Tests` chạy 25 test x64, không lỗi hay bỏ qua.
- Lượt kiểm tra tự động chạy dưới dạng build và test. Quy trình thao tác và cấp phép trên giao diện plugin chưa được kiểm chứng.

```powershell
dotnet test Tests\MasterCAD.Tests\MasterCAD.Tests.csproj -c MyCad_Debug -p:Platform=x64
```

## Danh mục tham chiếu trong cấu hình AutoCAD 2025

Các tên dạng `get_*`, `set_*`, `add_*`, `remove_*` tương ứng với property và event trong CLR. `.ctor` là constructor.

Đọc 7 assembly. Tìm thấy 204 kiểu và 620 tên member.

### `Autodesk.AutoCAD.ApplicationServices.Application`
- **Cad.Host.AutoCAD** · `ShowModalDialog`, `ShowModelessDialog`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit.

### `Autodesk.AutoCAD.ApplicationServices.CommandEventArgs`
- **AutoCAD.Shared, Cad.Host.AutoCAD** · `get_GlobalCommandName`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD.

### `Autodesk.AutoCAD.ApplicationServices.CommandEventHandler`
- **AutoCAD.Shared, Cad.Host.AutoCAD** · `.ctor`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD.

### `Autodesk.AutoCAD.ApplicationServices.Core.Application`
- **AutoCAD.Shared, Cad.Host.AutoCAD** · `get_MainWindow`
- **AutoCAD.Shared, Cad.Host.AutoCAD, MasterCAD, MechanicalToolkit, MeshToSolid, PressureVessel, SheetMetalLaser** · `get_DocumentManager`
- **AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit** · `ShowModalWindow`
- **Cad.Host.AutoCAD** · `ShowAlertDialog`, `ShowModelessWindow`, `add_Idle`, `get_Version`, `remove_Idle`
- **Cad.Host.AutoCAD, MechanicalToolkit** · `GetSystemVariable`, `SetSystemVariable`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD, MasterCAD, MechanicalToolkit, MeshToSolid, PressureVessel, SheetMetalLaser.

### `Autodesk.AutoCAD.ApplicationServices.Document`
- **AutoCAD.Shared, Cad.Host.AutoCAD** · `add_CommandCancelled`, `add_CommandEnded`, `add_CommandFailed`, `add_CommandWillStart`, `add_ImpliedSelectionChanged`, `get_CommandInProgress`, `get_Window`, `remove_CommandCancelled`, `remove_CommandEnded`, `remove_CommandFailed`, `remove_CommandWillStart`, `remove_ImpliedSelectionChanged`
- **AutoCAD.Shared, Cad.Host.AutoCAD, MasterCAD, MechanicalToolkit, MeshToSolid, PressureVessel, SheetMetalLaser** · `get_Editor`
- **AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit** · `SendStringToExecute`, `get_Name`
- **AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, MeshToSolid, PressureVessel, SheetMetalLaser** · `LockDocument`, `get_Database`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD, MasterCAD, MechanicalToolkit, MeshToSolid, PressureVessel, SheetMetalLaser.

### `Autodesk.AutoCAD.ApplicationServices.DocumentCollection`
- **AutoCAD.Shared** · `add_DocumentDestroyed`, `remove_DocumentActivated`, `remove_DocumentDestroyed`, `remove_DocumentToBeDestroyed`
- **AutoCAD.Shared, Cad.Host.AutoCAD** · `add_DocumentActivated`, `add_DocumentToBeDestroyed`
- **AutoCAD.Shared, Cad.Host.AutoCAD, MasterCAD, MechanicalToolkit, MeshToSolid, PressureVessel, SheetMetalLaser** · `get_MdiActiveDocument`
- **Cad.Host.AutoCAD** · `GetEnumerator`, `get_IsApplicationContext`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD, MasterCAD, MechanicalToolkit, MeshToSolid, PressureVessel, SheetMetalLaser.

### `Autodesk.AutoCAD.ApplicationServices.DocumentCollectionEventArgs`
- **AutoCAD.Shared, Cad.Host.AutoCAD** · `get_Document`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD.

### `Autodesk.AutoCAD.ApplicationServices.DocumentCollectionEventHandler`
- **AutoCAD.Shared, Cad.Host.AutoCAD** · `.ctor`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD.

### `Autodesk.AutoCAD.ApplicationServices.DocumentDestroyedEventArgs`
- **AutoCAD.Shared** · `get_FileName`
- Kiểu được tham chiếu trong AutoCAD.Shared.

### `Autodesk.AutoCAD.ApplicationServices.DocumentDestroyedEventHandler`
- **AutoCAD.Shared** · `.ctor`
- Kiểu được tham chiếu trong AutoCAD.Shared.

### `Autodesk.AutoCAD.ApplicationServices.DocumentLock`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, MeshToSolid, PressureVessel, SheetMetalLaser.

### `Autodesk.AutoCAD.Colors.Color`
- **AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, SheetMetalLaser** · `FromColorIndex`
- **Cad.Host.AutoCAD** · `get_ColorIndex`, `get_IsByBlock`, `get_IsByLayer`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, SheetMetalLaser.

### `Autodesk.AutoCAD.Colors.ColorMethod`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, SheetMetalLaser.

### `Autodesk.AutoCAD.Colors.Transparency`
- **Cad.Host.AutoCAD, MechanicalToolkit** · `.ctor`
- Kiểu được tham chiếu trong Cad.Host.AutoCAD, MechanicalToolkit.

### `Autodesk.AutoCAD.DatabaseServices.AbstractViewTableRecord`
- **Cad.Host.AutoCAD** · `get_Height`, `get_Target`, `get_ViewTwist`, `get_Width`, `set_CenterPoint`, `set_Height`, `set_Width`
- **Cad.Host.AutoCAD, MechanicalToolkit** · `get_ViewDirection`
- **MechanicalToolkit** · `set_ViewDirection`
- Kiểu được tham chiếu trong Cad.Host.AutoCAD, MechanicalToolkit.

### `Autodesk.AutoCAD.DatabaseServices.AlignedDimension`
- **Cad.Host.AutoCAD, MechanicalToolkit** · `.ctor`
- Kiểu được tham chiếu trong Cad.Host.AutoCAD, MechanicalToolkit.

### `Autodesk.AutoCAD.DatabaseServices.Arc`
- **AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit** · `get_Center`, `get_Radius`
- **AutoCAD.Shared, Cad.Host.AutoCAD, SheetMetalLaser** · `get_Normal`
- **Cad.Host.AutoCAD, MechanicalToolkit, PressureVessel** · `.ctor`
- **Cad.Host.AutoCAD, MechanicalToolkit, SheetMetalLaser** · `get_EndAngle`, `get_StartAngle`
- **MechanicalToolkit** · `set_EndAngle`, `set_StartAngle`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, PressureVessel, SheetMetalLaser.

### `Autodesk.AutoCAD.DatabaseServices.AttachmentPoint`
- Kiểu được tham chiếu trong SheetMetalLaser.

### `Autodesk.AutoCAD.DatabaseServices.BlockReference`
- **AutoCAD.Shared, Cad.Host.AutoCAD** · `set_Position`
- **AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit** · `get_BlockTransform`
- **Cad.Host.AutoCAD** · `get_DynamicBlockTableRecord`, `get_IsDynamicBlock`, `get_Name`, `get_Normal`
- **Cad.Host.AutoCAD, MechanicalToolkit** · `.ctor`, `get_BlockTableRecord`, `get_Position`
- **MechanicalToolkit** · `set_BlockTransform`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit.

### `Autodesk.AutoCAD.DatabaseServices.BlockTable`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit.

### `Autodesk.AutoCAD.DatabaseServices.BlockTableRecord`
- **AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit** · `AppendEntity`, `GetEnumerator`, `ModelSpace`
- **Cad.Host.AutoCAD, MechanicalToolkit** · `.ctor`, `set_Comments`, `set_Origin`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit.

### `Autodesk.AutoCAD.DatabaseServices.BlockTableRecordEnumerator`
- **AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit** · `MoveNext`, `get_Current`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit.

### `Autodesk.AutoCAD.DatabaseServices.BooleanOperationType`
- Kiểu được tham chiếu trong Cad.Host.AutoCAD, MechanicalToolkit, MeshToSolid, PressureVessel.

### `Autodesk.AutoCAD.DatabaseServices.Cell`
- **AutoCAD.Shared, Cad.Host.AutoCAD** · `set_TextString`
- **Cad.Host.AutoCAD, MechanicalToolkit** · `get_TextString`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit.

### `Autodesk.AutoCAD.DatabaseServices.CellAlignment`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD.

### `Autodesk.AutoCAD.DatabaseServices.CellRange`
- **AutoCAD.Shared, Cad.Host.AutoCAD** · `set_Alignment`, `set_TextHeight`
- **AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit** · `get_Item`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit.

### `Autodesk.AutoCAD.DatabaseServices.Circle`
- **AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit** · `get_Normal`
- **AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, SheetMetalLaser** · `get_Center`, `get_Radius`
- **Cad.Host.AutoCAD, MechanicalToolkit, MeshToSolid** · `.ctor`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, MeshToSolid, SheetMetalLaser.

### `Autodesk.AutoCAD.DatabaseServices.Curve`
- **AutoCAD.Shared, Cad.Host.AutoCAD** · `get_StartParam`
- **AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, SheetMetalLaser** · `get_EndPoint`, `get_StartPoint`
- **AutoCAD.Shared, Cad.Host.AutoCAD, SheetMetalLaser** · `GetDistanceAtParameter`, `get_EndParam`
- **Cad.Host.AutoCAD, MechanicalToolkit, SheetMetalLaser** · `get_Closed`
- **SheetMetalLaser** · `GetPointAtDist`, `get_Area`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, SheetMetalLaser.

### `Autodesk.AutoCAD.DatabaseServices.DBDictionary`
- **AutoCAD.Shared, Cad.Host.AutoCAD** · `Contains`, `GetAt`, `SetAt`
- **Cad.Host.AutoCAD** · `Remove`
- **Cad.Host.AutoCAD, MechanicalToolkit** · `GetEnumerator`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit.

### `Autodesk.AutoCAD.DatabaseServices.DBDictionaryEntry`
- **Cad.Host.AutoCAD** · `get_Key`
- **Cad.Host.AutoCAD, MechanicalToolkit** · `get_Value`
- Kiểu được tham chiếu trong Cad.Host.AutoCAD, MechanicalToolkit.

### `Autodesk.AutoCAD.DatabaseServices.DBObject`
- **AutoCAD.Shared** · `get_Handle`
- **AutoCAD.Shared, Cad.Host.AutoCAD** · `CreateExtensionDictionary`, `get_Database`, `get_IsErased`, `get_OwnerId`, `set_XData`
- **AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit** · `UpgradeOpen`, `get_ObjectId`
- **AutoCAD.Shared, Cad.Host.AutoCAD, SheetMetalLaser** · `get_ExtensionDictionary`
- **Cad.Host.AutoCAD** · `GetXDataForApplication`, `get_IsWriteEnabled`
- **Cad.Host.AutoCAD, MechanicalToolkit** · `Erase`
- **Cad.Host.AutoCAD, SheetMetalLaser** · `ReleaseExtensionDictionary`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, MeshToSolid, SheetMetalLaser.

### `Autodesk.AutoCAD.DatabaseServices.DBObjectCollection`
- **Cad.Host.AutoCAD, MechanicalToolkit** · `Add`
- **Cad.Host.AutoCAD, MechanicalToolkit, SheetMetalLaser** · `.ctor`
- **Cad.Host.AutoCAD, SheetMetalLaser** · `GetEnumerator`
- **MechanicalToolkit** · `get_Count`, `get_Item`
- Kiểu được tham chiếu trong Cad.Host.AutoCAD, MechanicalToolkit, SheetMetalLaser.

### `Autodesk.AutoCAD.DatabaseServices.DBPoint`
- **Cad.Host.AutoCAD, MechanicalToolkit** · `get_Position`
- Kiểu được tham chiếu trong Cad.Host.AutoCAD, MechanicalToolkit.

### `Autodesk.AutoCAD.DatabaseServices.DBText`
- **Cad.Host.AutoCAD** · `AdjustAlignment`, `get_Height`, `get_Normal`, `get_TextString`, `set_Rotation`
- **Cad.Host.AutoCAD, MechanicalToolkit, SheetMetalLaser** · `.ctor`, `set_AlignmentPoint`, `set_Height`, `set_HorizontalMode`, `set_Position`, `set_TextString`, `set_VerticalMode`
- **Cad.Host.AutoCAD, SheetMetalLaser** · `get_Position`
- Kiểu được tham chiếu trong Cad.Host.AutoCAD, MechanicalToolkit, SheetMetalLaser.

### `Autodesk.AutoCAD.DatabaseServices.Database`
- **AutoCAD.Shared, Cad.Host.AutoCAD** · `TryGetObjectId`, `add_ObjectAppended`, `add_ObjectErased`, `add_ObjectModified`, `get_Insunits`, `get_NamedObjectsDictionaryId`, `get_RegAppTableId`, `get_Tablestyle`, `remove_ObjectAppended`, `remove_ObjectErased`, `remove_ObjectModified`
- **AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit** · `DeepCloneObjects`, `get_BlockTableId`, `get_CurrentSpaceId`
- **AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, MeshToSolid, PressureVessel, SheetMetalLaser** · `get_TransactionManager`
- **AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, SheetMetalLaser** · `get_LayerTableId`
- **AutoCAD.Shared, Cad.Host.AutoCAD, SheetMetalLaser** · `LoadLineTypeFile`, `get_LinetypeTableId`
- **Cad.Host.AutoCAD, MechanicalToolkit** · `CloseInput`, `ReadDwgFile`, `get_LayoutDictionaryId`
- **Cad.Host.AutoCAD, MechanicalToolkit, PressureVessel** · `get_Dimstyle`
- **Cad.Host.AutoCAD, MechanicalToolkit, SheetMetalLaser** · `.ctor`, `DxfOut`, `get_Filename`
- **Cad.Host.AutoCAD, SheetMetalLaser** · `WblockCloneObjects`
- **MechanicalToolkit** · `Purge`, `Wblock`, `get_Clayer`, `get_Extmax`, `get_Extmin`, `get_Handseed`, `get_TileMode`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, MeshToSolid, PressureVessel, SheetMetalLaser.

### `Autodesk.AutoCAD.DatabaseServices.DbDictionaryEnumerator`
- **Cad.Host.AutoCAD, MechanicalToolkit** · `MoveNext`, `get_Current`
- Kiểu được tham chiếu trong Cad.Host.AutoCAD, MechanicalToolkit.

### `Autodesk.AutoCAD.DatabaseServices.DiametricDimension`
- **Cad.Host.AutoCAD, MechanicalToolkit** · `.ctor`
- Kiểu được tham chiếu trong Cad.Host.AutoCAD, MechanicalToolkit.

### `Autodesk.AutoCAD.DatabaseServices.Dimension`
- **Cad.Host.AutoCAD, MechanicalToolkit** · `set_Dimasz`, `set_Dimdec`, `set_Dimexe`, `set_Dimexo`, `set_Dimtxt`, `set_Dimzin`
- Kiểu được tham chiếu trong Cad.Host.AutoCAD, MechanicalToolkit, SheetMetalLaser.

### `Autodesk.AutoCAD.DatabaseServices.DuplicateRecordCloning`
- Kiểu được tham chiếu trong Cad.Host.AutoCAD, MechanicalToolkit, SheetMetalLaser.

### `Autodesk.AutoCAD.DatabaseServices.DwgVersion`
- Kiểu được tham chiếu trong Cad.Host.AutoCAD, SheetMetalLaser.

### `Autodesk.AutoCAD.DatabaseServices.Ellipse`
- **Cad.Host.AutoCAD** · `get_Center`, `get_EndAngle`, `get_MajorRadius`, `get_Normal`, `get_StartAngle`
- Kiểu được tham chiếu trong Cad.Host.AutoCAD.

### `Autodesk.AutoCAD.DatabaseServices.Entity`
- **AutoCAD.Shared, Cad.Host.AutoCAD** · `SetDatabaseDefaults`
- **AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, MeshToSolid, PressureVessel, SheetMetalLaser** · `TransformBy`
- **AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, MeshToSolid, SheetMetalLaser** · `get_GeometricExtents`
- **AutoCAD.Shared, Cad.Host.AutoCAD, SheetMetalLaser** · `set_ColorIndex`
- **Cad.Host.AutoCAD** · `get_Color`, `get_ColorIndex`, `get_Linetype`, `set_LineWeight`
- **Cad.Host.AutoCAD, MechanicalToolkit** · `set_Transparency`
- **Cad.Host.AutoCAD, MechanicalToolkit, MeshToSolid, PressureVessel, SheetMetalLaser** · `set_Layer`
- **Cad.Host.AutoCAD, MechanicalToolkit, SheetMetalLaser** · `get_Layer`, `set_Color`
- **Cad.Host.AutoCAD, SheetMetalLaser** · `Explode`, `set_Linetype`
- **MechanicalToolkit** · `get_Ecs`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, MeshToSolid, PressureVessel, SheetMetalLaser.

### `Autodesk.AutoCAD.DatabaseServices.Extents3d`
- **AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit** · `.ctor`
- **AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, SheetMetalLaser** · `get_MaxPoint`, `get_MinPoint`
- **Cad.Host.AutoCAD** · `AddPoint`, `TransformBy`
- **MechanicalToolkit** · `AddExtents`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, MeshToSolid, SheetMetalLaser.

### `Autodesk.AutoCAD.DatabaseServices.FileOpenMode`
- Kiểu được tham chiếu trong Cad.Host.AutoCAD, MechanicalToolkit.

### `Autodesk.AutoCAD.DatabaseServices.Handle`
- **AutoCAD.Shared, Cad.Host.AutoCAD** · `.ctor`
- **AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit** · `get_Value`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit.

### `Autodesk.AutoCAD.DatabaseServices.Hatch`
- Kiểu được tham chiếu trong Cad.Host.AutoCAD, SheetMetalLaser.

### `Autodesk.AutoCAD.DatabaseServices.IdMapping`
- **AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, SheetMetalLaser** · `.ctor`, `Contains`, `get_Item`
- **MechanicalToolkit** · `GetEnumerator`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, SheetMetalLaser.

### `Autodesk.AutoCAD.DatabaseServices.IdPair`
- **AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, SheetMetalLaser** · `get_IsCloned`, `get_Value`
- **Cad.Host.AutoCAD, MechanicalToolkit** · `get_IsPrimary`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, SheetMetalLaser.

### `Autodesk.AutoCAD.DatabaseServices.LayerTable`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, SheetMetalLaser.

### `Autodesk.AutoCAD.DatabaseServices.LayerTableRecord`
- **AutoCAD.Shared, Cad.Host.AutoCAD** · `set_Description`, `set_LineWeight`, `set_LinetypeObjectId`
- **AutoCAD.Shared, Cad.Host.AutoCAD, SheetMetalLaser** · `.ctor`, `set_Color`, `set_IsPlottable`
- **Cad.Host.AutoCAD** · `get_Color`, `get_Description`, `get_IsPlottable`, `get_LineWeight`, `get_LinetypeObjectId`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD, SheetMetalLaser.

### `Autodesk.AutoCAD.DatabaseServices.Layout`
- **Cad.Host.AutoCAD, MechanicalToolkit** · `get_LayoutName`, `get_TabOrder`
- **MechanicalToolkit** · `get_BlockTableRecordId`
- Kiểu được tham chiếu trong Cad.Host.AutoCAD, MechanicalToolkit.

### `Autodesk.AutoCAD.DatabaseServices.LayoutManager`
- **Cad.Host.AutoCAD, MechanicalToolkit** · `get_Current`, `get_CurrentLayout`, `set_CurrentLayout`
- **MechanicalToolkit** · `CreateLayout`, `GetLayoutId`
- Kiểu được tham chiếu trong Cad.Host.AutoCAD, MechanicalToolkit.

### `Autodesk.AutoCAD.DatabaseServices.Leader`
- Kiểu được tham chiếu trong Cad.Host.AutoCAD, SheetMetalLaser.

### `Autodesk.AutoCAD.DatabaseServices.Line`
- **AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, MeshToSolid, PressureVessel, SheetMetalLaser** · `.ctor`
- **AutoCAD.Shared, MechanicalToolkit** · `get_Length`
- **Cad.Host.AutoCAD** · `get_Normal`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, MeshToSolid, PressureVessel, SheetMetalLaser.

### `Autodesk.AutoCAD.DatabaseServices.LineWeight`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD.

### `Autodesk.AutoCAD.DatabaseServices.LinetypeTable`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD, SheetMetalLaser.

### `Autodesk.AutoCAD.DatabaseServices.LinetypeTableRecord`
- Kiểu được tham chiếu trong Cad.Host.AutoCAD.

### `Autodesk.AutoCAD.DatabaseServices.MLeader`
- Kiểu được tham chiếu trong Cad.Host.AutoCAD, SheetMetalLaser.

### `Autodesk.AutoCAD.DatabaseServices.MText`
- **Cad.Host.AutoCAD** · `get_Normal`, `get_Text`, `get_TextHeight`, `set_Width`
- **Cad.Host.AutoCAD, MechanicalToolkit** · `set_Normal`
- **Cad.Host.AutoCAD, MechanicalToolkit, PressureVessel, SheetMetalLaser** · `.ctor`, `set_Contents`, `set_Location`, `set_TextHeight`
- **Cad.Host.AutoCAD, SheetMetalLaser** · `get_Location`
- **SheetMetalLaser** · `set_Attachment`, `set_Rotation`
- Kiểu được tham chiếu trong Cad.Host.AutoCAD, MechanicalToolkit, PressureVessel, SheetMetalLaser.

### `Autodesk.AutoCAD.DatabaseServices.ObjectErasedEventArgs`
- **AutoCAD.Shared, Cad.Host.AutoCAD** · `get_DBObject`, `get_Erased`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD.

### `Autodesk.AutoCAD.DatabaseServices.ObjectErasedEventHandler`
- **AutoCAD.Shared, Cad.Host.AutoCAD** · `.ctor`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD.

### `Autodesk.AutoCAD.DatabaseServices.ObjectEventArgs`
- **AutoCAD.Shared, Cad.Host.AutoCAD** · `get_DBObject`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD.

### `Autodesk.AutoCAD.DatabaseServices.ObjectEventHandler`
- **AutoCAD.Shared, Cad.Host.AutoCAD** · `.ctor`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD.

### `Autodesk.AutoCAD.DatabaseServices.ObjectId`
- **AutoCAD.Shared, Cad.Host.AutoCAD** · `get_Database`
- **AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit** · `get_Handle`, `get_IsErased`, `op_Equality`
- **AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, SheetMetalLaser** · `get_IsNull`, `get_Null`
- **AutoCAD.Shared, MechanicalToolkit** · `op_Inequality`
- **Cad.Host.AutoCAD** · `get_IsValid`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, MeshToSolid, PressureVessel, SheetMetalLaser.

### `Autodesk.AutoCAD.DatabaseServices.ObjectIdCollection`
- **AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, SheetMetalLaser** · `.ctor`
- **MechanicalToolkit** · `Add`, `GetEnumerator`, `get_Count`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, SheetMetalLaser.

### `Autodesk.AutoCAD.DatabaseServices.OpenCloseTransaction`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, SheetMetalLaser.

### `Autodesk.AutoCAD.DatabaseServices.OpenMode`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, MeshToSolid, SheetMetalLaser.

### `Autodesk.AutoCAD.DatabaseServices.OrdinateDimension`
- **Cad.Host.AutoCAD, MechanicalToolkit** · `.ctor`, `set_Origin`
- Kiểu được tham chiếu trong Cad.Host.AutoCAD, MechanicalToolkit.

### `Autodesk.AutoCAD.DatabaseServices.PlotSettings`
- **Cad.Host.AutoCAD, MechanicalToolkit** · `.ctor`, `get_CanonicalMediaName`, `get_ModelType`, `get_PlotConfigurationName`, `get_PlotPaperSize`
- Kiểu được tham chiếu trong Cad.Host.AutoCAD, MechanicalToolkit.

### `Autodesk.AutoCAD.DatabaseServices.PlotSettingsValidator`
- **Cad.Host.AutoCAD, MechanicalToolkit** · `GetCanonicalMediaNameList`, `RefreshLists`, `SetCanonicalMediaName`, `SetPlotConfigurationName`, `get_Current`
- Kiểu được tham chiếu trong Cad.Host.AutoCAD, MechanicalToolkit.

### `Autodesk.AutoCAD.DatabaseServices.Poly3dType`
- Kiểu được tham chiếu trong Cad.Host.AutoCAD, MechanicalToolkit.

### `Autodesk.AutoCAD.DatabaseServices.PolyFaceMesh`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD.

### `Autodesk.AutoCAD.DatabaseServices.PolygonMesh`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD.

### `Autodesk.AutoCAD.DatabaseServices.Polyline`
- **Cad.Host.AutoCAD** · `get_Elevation`, `get_Normal`, `set_Normal`
- **Cad.Host.AutoCAD, MechanicalToolkit** · `GetPoint3dAt`
- **Cad.Host.AutoCAD, MechanicalToolkit, PressureVessel, SheetMetalLaser** · `.ctor`, `AddVertexAt`, `set_Closed`
- **Cad.Host.AutoCAD, MechanicalToolkit, SheetMetalLaser** · `GetBulgeAt`, `get_NumberOfVertices`, `set_Elevation`
- **Cad.Host.AutoCAD, SheetMetalLaser** · `GetPoint2dAt`
- **MechanicalToolkit, SheetMetalLaser** · `get_Closed`
- **SheetMetalLaser** · `get_Length`
- Kiểu được tham chiếu trong Cad.Host.AutoCAD, MechanicalToolkit, PressureVessel, SheetMetalLaser.

### `Autodesk.AutoCAD.DatabaseServices.Polyline2d`
- Kiểu được tham chiếu trong Cad.Host.AutoCAD.

### `Autodesk.AutoCAD.DatabaseServices.Polyline3d`
- **Cad.Host.AutoCAD, MechanicalToolkit** · `.ctor`, `GetEnumerator`
- Kiểu được tham chiếu trong Cad.Host.AutoCAD, MechanicalToolkit.

### `Autodesk.AutoCAD.DatabaseServices.PolylineVertex3d`
- **Cad.Host.AutoCAD, MechanicalToolkit** · `get_Position`
- Kiểu được tham chiếu trong Cad.Host.AutoCAD, MechanicalToolkit.

### `Autodesk.AutoCAD.DatabaseServices.RadialDimension`
- **MechanicalToolkit** · `.ctor`
- Kiểu được tham chiếu trong MechanicalToolkit.

### `Autodesk.AutoCAD.DatabaseServices.RegAppTable`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD.

### `Autodesk.AutoCAD.DatabaseServices.RegAppTableRecord`
- **AutoCAD.Shared, Cad.Host.AutoCAD** · `.ctor`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD.

### `Autodesk.AutoCAD.DatabaseServices.Region`
- **Cad.Host.AutoCAD, MechanicalToolkit** · `BooleanOperation`, `CreateFromCurves`
- **Cad.Host.AutoCAD, SheetMetalLaser** · `get_Area`
- Kiểu được tham chiếu trong Cad.Host.AutoCAD, MechanicalToolkit, SheetMetalLaser.

### `Autodesk.AutoCAD.DatabaseServices.ResultBuffer`
- **AutoCAD.Shared** · `op_Inequality`
- **AutoCAD.Shared, Cad.Host.AutoCAD** · `.ctor`, `Add`, `GetEnumerator`, `op_Equality`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD.

### `Autodesk.AutoCAD.DatabaseServices.ResultBufferEnumerator`
- **AutoCAD.Shared, Cad.Host.AutoCAD** · `MoveNext`, `get_Current`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD.

### `Autodesk.AutoCAD.DatabaseServices.RotatedDimension`
- **Cad.Host.AutoCAD, MechanicalToolkit, PressureVessel** · `.ctor`
- Kiểu được tham chiếu trong Cad.Host.AutoCAD, MechanicalToolkit, PressureVessel.

### `Autodesk.AutoCAD.DatabaseServices.RowsCollection`
- **MechanicalToolkit** · `get_Count`
- Kiểu được tham chiếu trong MechanicalToolkit.

### `Autodesk.AutoCAD.DatabaseServices.Solid3d`
- **Cad.Host.AutoCAD** · `CreateSphere`
- **Cad.Host.AutoCAD, MechanicalToolkit** · `CheckInterference`, `Extrude`, `Revolve`, `Slice`, `get_IsNull`
- **Cad.Host.AutoCAD, MechanicalToolkit, MeshToSolid, PressureVessel** · `.ctor`, `BooleanOperation`, `CreateBox`, `CreateFrustum`
- **Cad.Host.AutoCAD, MechanicalToolkit, MeshToSolid, SheetMetalLaser** · `get_MassProperties`
- **Cad.Host.AutoCAD, SheetMetalLaser** · `GetSection`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, MeshToSolid, PressureVessel, SheetMetalLaser.

### `Autodesk.AutoCAD.DatabaseServices.Solid3dMassProperties`
- **Cad.Host.AutoCAD, MechanicalToolkit, MeshToSolid** · `get_Centroid`
- **Cad.Host.AutoCAD, MechanicalToolkit, MeshToSolid, SheetMetalLaser** · `get_Volume`
- Kiểu được tham chiếu trong Cad.Host.AutoCAD, MechanicalToolkit, MeshToSolid, SheetMetalLaser.

### `Autodesk.AutoCAD.DatabaseServices.Spline`
- **Cad.Host.AutoCAD** · `GetControlPointAt`, `GetFitPointAt`, `get_NumControlPoints`, `get_NumFitPoints`
- Kiểu được tham chiếu trong Cad.Host.AutoCAD.

### `Autodesk.AutoCAD.DatabaseServices.SubDMesh`
- **Cad.Host.AutoCAD** · `.ctor`, `ConvertToSolid`, `SetSubDMesh`
- **MeshToSolid** · `get_FaceArray`, `get_Vertices`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD, MeshToSolid.

### `Autodesk.AutoCAD.DatabaseServices.Surface`
- Kiểu được tham chiếu trong Cad.Host.AutoCAD.

### `Autodesk.AutoCAD.DatabaseServices.SymbolTable`
- **AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit** · `get_Item`
- **AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, SheetMetalLaser** · `Add`, `Has`
- **Cad.Host.AutoCAD, MechanicalToolkit** · `GetEnumerator`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, SheetMetalLaser.

### `Autodesk.AutoCAD.DatabaseServices.SymbolTableEnumerator`
- **Cad.Host.AutoCAD, MechanicalToolkit** · `MoveNext`, `get_Current`
- Kiểu được tham chiếu trong Cad.Host.AutoCAD, MechanicalToolkit.

### `Autodesk.AutoCAD.DatabaseServices.SymbolTableRecord`
- **AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, SheetMetalLaser** · `set_Name`
- **Cad.Host.AutoCAD** · `get_Name`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, SheetMetalLaser.

### `Autodesk.AutoCAD.DatabaseServices.SymbolUtilityServices`
- **AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, SheetMetalLaser** · `GetBlockModelSpaceId`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, SheetMetalLaser.

### `Autodesk.AutoCAD.DatabaseServices.Table`
- **AutoCAD.Shared, Cad.Host.AutoCAD** · `.ctor`, `GenerateLayout`, `SetColumnWidth`, `SetRowHeight`, `SetSize`, `set_TableStyle`
- **AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit** · `get_Cells`
- **MechanicalToolkit** · `get_Rows`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit.

### `Autodesk.AutoCAD.DatabaseServices.TextHorizontalMode`
- Kiểu được tham chiếu trong Cad.Host.AutoCAD, MechanicalToolkit, SheetMetalLaser.

### `Autodesk.AutoCAD.DatabaseServices.TextVerticalMode`
- Kiểu được tham chiếu trong Cad.Host.AutoCAD, MechanicalToolkit, SheetMetalLaser.

### `Autodesk.AutoCAD.DatabaseServices.Transaction`
- **AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, MeshToSolid, PressureVessel, SheetMetalLaser** · `Commit`
- **AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, MeshToSolid, SheetMetalLaser** · `GetObject`
- **AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, SheetMetalLaser** · `AddNewlyCreatedDBObject`
- **Cad.Host.AutoCAD** · `Abort`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, MeshToSolid, PressureVessel, SheetMetalLaser.

### `Autodesk.AutoCAD.DatabaseServices.TransactionManager`
- **AutoCAD.Shared** · `get_TopTransaction`
- **AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, MeshToSolid, PressureVessel, SheetMetalLaser** · `StartTransaction`
- **AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, SheetMetalLaser** · `StartOpenCloseTransaction`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, MeshToSolid, PressureVessel, SheetMetalLaser.

### `Autodesk.AutoCAD.DatabaseServices.TransformOverrule`
- **AutoCAD.Shared, Cad.Host.AutoCAD** · `.ctor`, `TransformBy`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD.

### `Autodesk.AutoCAD.DatabaseServices.TypedValue`
- **AutoCAD.Shared, Cad.Host.AutoCAD** · `get_TypeCode`, `get_Value`
- **AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit** · `.ctor`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit.

### `Autodesk.AutoCAD.DatabaseServices.UnitsValue`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD.

### `Autodesk.AutoCAD.DatabaseServices.ViewTableRecord`
- Kiểu được tham chiếu trong Cad.Host.AutoCAD, MechanicalToolkit.

### `Autodesk.AutoCAD.DatabaseServices.Xrecord`
- **AutoCAD.Shared, Cad.Host.AutoCAD** · `.ctor`, `get_Data`, `set_Data`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD.

### `Autodesk.AutoCAD.EditorInput.DrawJig`
- **AutoCAD.Shared, Cad.Host.AutoCAD** · `.ctor`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD.

### `Autodesk.AutoCAD.EditorInput.Editor`
- **AutoCAD.Shared** · `set_CurrentUserCoordinateSystem`
- **AutoCAD.Shared, Cad.Host.AutoCAD** · `Drag`, `UpdateScreen`
- **AutoCAD.Shared, Cad.Host.AutoCAD, MasterCAD, MechanicalToolkit, MeshToSolid, PressureVessel, SheetMetalLaser** · `WriteMessage`
- **AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit** · `SetImpliedSelection`
- **AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, MeshToSolid, SheetMetalLaser** · `GetEntity`
- **AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, SheetMetalLaser** · `GetKeywords`, `GetPoint`, `GetSelection`, `SelectImplied`, `get_CurrentUserCoordinateSystem`
- **Cad.Host.AutoCAD** · `GetDistance`, `Regen`
- **Cad.Host.AutoCAD, MechanicalToolkit** · `Command`, `GetCurrentView`, `GetInteger`, `SetCurrentView`
- **Cad.Host.AutoCAD, MechanicalToolkit, SheetMetalLaser** · `GetDouble`, `GetString`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD, MasterCAD, MechanicalToolkit, MeshToSolid, PressureVessel, SheetMetalLaser.

### `Autodesk.AutoCAD.EditorInput.Jig`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD.

### `Autodesk.AutoCAD.EditorInput.JigPromptOptions`
- **AutoCAD.Shared, Cad.Host.AutoCAD** · `set_UserInputControls`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD.

### `Autodesk.AutoCAD.EditorInput.JigPromptPointOptions`
- **AutoCAD.Shared, Cad.Host.AutoCAD** · `.ctor`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD.

### `Autodesk.AutoCAD.EditorInput.JigPrompts`
- **AutoCAD.Shared, Cad.Host.AutoCAD** · `AcquirePoint`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD.

### `Autodesk.AutoCAD.EditorInput.KeywordCollection`
- **AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, SheetMetalLaser** · `Add`, `set_Default`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, SheetMetalLaser.

### `Autodesk.AutoCAD.EditorInput.PromptCornerOptions`
- **AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit** · `set_AllowNone`, `set_BasePoint`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit.

### `Autodesk.AutoCAD.EditorInput.PromptDistanceOptions`
- **Cad.Host.AutoCAD** · `.ctor`, `set_BasePoint`, `set_DefaultValue`, `set_UseBasePoint`
- Kiểu được tham chiếu trong Cad.Host.AutoCAD.

### `Autodesk.AutoCAD.EditorInput.PromptDoubleOptions`
- **Cad.Host.AutoCAD, MechanicalToolkit, SheetMetalLaser** · `.ctor`, `set_DefaultValue`
- Kiểu được tham chiếu trong Cad.Host.AutoCAD, MechanicalToolkit, SheetMetalLaser.

### `Autodesk.AutoCAD.EditorInput.PromptDoubleResult`
- **Cad.Host.AutoCAD, MechanicalToolkit, SheetMetalLaser** · `get_Value`
- Kiểu được tham chiếu trong Cad.Host.AutoCAD, MechanicalToolkit, SheetMetalLaser.

### `Autodesk.AutoCAD.EditorInput.PromptEntityOptions`
- **AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit** · `set_AllowNone`
- **AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, SheetMetalLaser** · `.ctor`
- **Cad.Host.AutoCAD, MechanicalToolkit, SheetMetalLaser** · `AddAllowedClass`, `SetRejectMessage`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, SheetMetalLaser.

### `Autodesk.AutoCAD.EditorInput.PromptEntityResult`
- **AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, MeshToSolid, SheetMetalLaser** · `get_ObjectId`
- **Cad.Host.AutoCAD, MechanicalToolkit** · `get_PickedPoint`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, MeshToSolid, SheetMetalLaser.

### `Autodesk.AutoCAD.EditorInput.PromptIntegerOptions`
- **Cad.Host.AutoCAD, MechanicalToolkit** · `.ctor`, `set_DefaultValue`
- Kiểu được tham chiếu trong Cad.Host.AutoCAD, MechanicalToolkit.

### `Autodesk.AutoCAD.EditorInput.PromptIntegerResult`
- **Cad.Host.AutoCAD, MechanicalToolkit** · `get_Value`
- Kiểu được tham chiếu trong Cad.Host.AutoCAD, MechanicalToolkit.

### `Autodesk.AutoCAD.EditorInput.PromptKeywordOptions`
- **AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, SheetMetalLaser** · `.ctor`, `set_AllowNone`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, SheetMetalLaser.

### `Autodesk.AutoCAD.EditorInput.PromptNumericalOptions`
- **Cad.Host.AutoCAD, MechanicalToolkit, SheetMetalLaser** · `set_AllowNegative`, `set_AllowNone`, `set_AllowZero`, `set_UseDefaultValue`
- Kiểu được tham chiếu trong Cad.Host.AutoCAD, MechanicalToolkit, SheetMetalLaser.

### `Autodesk.AutoCAD.EditorInput.PromptOptions`
- **AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, SheetMetalLaser** · `get_Keywords`
- **Cad.Host.AutoCAD** · `set_AppendKeywordsToMessage`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, SheetMetalLaser.

### `Autodesk.AutoCAD.EditorInput.PromptPointOptions`
- **AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit** · `.ctor`, `set_UseBasePoint`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit.

### `Autodesk.AutoCAD.EditorInput.PromptPointResult`
- **AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, SheetMetalLaser** · `get_Value`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, SheetMetalLaser.

### `Autodesk.AutoCAD.EditorInput.PromptResult`
- **AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, MeshToSolid, SheetMetalLaser** · `get_Status`
- **AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, SheetMetalLaser** · `get_StringResult`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, MeshToSolid, SheetMetalLaser.

### `Autodesk.AutoCAD.EditorInput.PromptSelectionOptions`
- **AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, SheetMetalLaser** · `.ctor`, `set_MessageForAdding`
- **Cad.Host.AutoCAD** · `get_MessageForAdding`
- **Cad.Host.AutoCAD, MechanicalToolkit** · `add_KeywordInput`, `get_Keywords`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, SheetMetalLaser.

### `Autodesk.AutoCAD.EditorInput.PromptSelectionResult`
- **AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, SheetMetalLaser** · `get_Status`, `get_Value`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, SheetMetalLaser.

### `Autodesk.AutoCAD.EditorInput.PromptStatus`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, MeshToSolid, PressureVessel, SheetMetalLaser.

### `Autodesk.AutoCAD.EditorInput.PromptStringOptions`
- **Cad.Host.AutoCAD** · `set_DefaultValue`, `set_UseDefaultValue`
- **Cad.Host.AutoCAD, MechanicalToolkit, SheetMetalLaser** · `.ctor`, `set_AllowSpaces`
- Kiểu được tham chiếu trong Cad.Host.AutoCAD, MechanicalToolkit, SheetMetalLaser.

### `Autodesk.AutoCAD.EditorInput.SamplerStatus`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD.

### `Autodesk.AutoCAD.EditorInput.SelectedObject`
- **AutoCAD.Shared, MechanicalToolkit, SheetMetalLaser** · `get_ObjectId`
- Kiểu được tham chiếu trong AutoCAD.Shared, MechanicalToolkit, SheetMetalLaser.

### `Autodesk.AutoCAD.EditorInput.SelectionFilter`
- **Cad.Host.AutoCAD, MechanicalToolkit** · `.ctor`
- Kiểu được tham chiếu trong Cad.Host.AutoCAD, MechanicalToolkit.

### `Autodesk.AutoCAD.EditorInput.SelectionSet`
- **AutoCAD.Shared** · `GetEnumerator`
- **AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, SheetMetalLaser** · `GetObjectIds`
- **AutoCAD.Shared, MechanicalToolkit, SheetMetalLaser** · `get_Count`, `get_Item`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, SheetMetalLaser.

### `Autodesk.AutoCAD.EditorInput.SelectionTextInputEventArgs`
- **Cad.Host.AutoCAD, MechanicalToolkit** · `get_Input`
- Kiểu được tham chiếu trong Cad.Host.AutoCAD, MechanicalToolkit.

### `Autodesk.AutoCAD.EditorInput.SelectionTextInputEventHandler`
- **Cad.Host.AutoCAD, MechanicalToolkit** · `.ctor`
- Kiểu được tham chiếu trong Cad.Host.AutoCAD, MechanicalToolkit.

### `Autodesk.AutoCAD.EditorInput.UserInputControls`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD.

### `Autodesk.AutoCAD.Geometry.CoordinateSystem3d`
- **Cad.Host.AutoCAD, MechanicalToolkit** · `get_Zaxis`
- **MechanicalToolkit** · `get_Xaxis`
- Kiểu được tham chiếu trong Cad.Host.AutoCAD, MechanicalToolkit.

### `Autodesk.AutoCAD.Geometry.Int32Collection`
- **Cad.Host.AutoCAD** · `.ctor`, `Add`
- **MeshToSolid** · `get_Count`, `get_Item`
- Kiểu được tham chiếu trong Cad.Host.AutoCAD, MeshToSolid.

### `Autodesk.AutoCAD.Geometry.IntegerCollection`
- **AutoCAD.Shared, Cad.Host.AutoCAD** · `.ctor`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD.

### `Autodesk.AutoCAD.Geometry.Matrix3d`
- **AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit** · `ToArray`
- **AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, MeshToSolid, PressureVessel** · `op_Multiply`
- **AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, MeshToSolid, PressureVessel, SheetMetalLaser** · `Displacement`, `Rotation`
- **AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, SheetMetalLaser** · `Inverse`
- **AutoCAD.Shared, MechanicalToolkit** · `AlignCoordinateSystem`, `IsEqualTo`, `get_Identity`
- **Cad.Host.AutoCAD, MechanicalToolkit** · `.ctor`, `PlaneToWorld`, `get_CoordinateSystem3d`
- **MechanicalToolkit** · `GetScale`
- **SheetMetalLaser** · `WorldToPlane`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, MeshToSolid, PressureVessel, SheetMetalLaser.

### `Autodesk.AutoCAD.Geometry.PlanarEntity`
- **SheetMetalLaser** · `get_Normal`
- Kiểu được tham chiếu trong SheetMetalLaser.

### `Autodesk.AutoCAD.Geometry.Plane`
- **Cad.Host.AutoCAD, MechanicalToolkit, SheetMetalLaser** · `.ctor`
- Kiểu được tham chiếu trong Cad.Host.AutoCAD, MechanicalToolkit, SheetMetalLaser.

### `Autodesk.AutoCAD.Geometry.Point2d`
- **AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, PressureVessel, SheetMetalLaser** · `.ctor`
- **AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, SheetMetalLaser** · `get_X`, `get_Y`
- **SheetMetalLaser** · `GetDistanceTo`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, PressureVessel, SheetMetalLaser.

### `Autodesk.AutoCAD.Geometry.Point3d`
- **AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, MeshToSolid, PressureVessel** · `GetAsVector`
- **AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, MeshToSolid, PressureVessel, SheetMetalLaser** · `get_Origin`, `get_X`, `get_Y`, `get_Z`
- **AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, PressureVessel, SheetMetalLaser** · `.ctor`
- **AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, SheetMetalLaser** · `DistanceTo`, `TransformBy`, `op_Subtraction`
- **AutoCAD.Shared, MechanicalToolkit, MeshToSolid, SheetMetalLaser** · `op_Addition`
- **MechanicalToolkit** · `op_Inequality`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, MeshToSolid, PressureVessel, SheetMetalLaser.

### `Autodesk.AutoCAD.Geometry.Point3dCollection`
- **Cad.Host.AutoCAD, MechanicalToolkit** · `.ctor`
- **MeshToSolid** · `get_Item`
- Kiểu được tham chiếu trong Cad.Host.AutoCAD, MechanicalToolkit, MeshToSolid.

### `Autodesk.AutoCAD.Geometry.Tolerance`
- **MechanicalToolkit** · `.ctor`
- Kiểu được tham chiếu trong MechanicalToolkit.

### `Autodesk.AutoCAD.Geometry.Vector3d`
- **AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit** · `get_X`, `get_Y`, `get_Z`
- **AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, MeshToSolid, SheetMetalLaser** · `get_ZAxis`
- **AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, PressureVessel, SheetMetalLaser** · `.ctor`
- **AutoCAD.Shared, MechanicalToolkit** · `GetPerpendicularVector`, `TransformBy`
- **AutoCAD.Shared, MechanicalToolkit, MeshToSolid** · `CrossProduct`, `GetNormal`, `get_Length`
- **AutoCAD.Shared, MechanicalToolkit, MeshToSolid, PressureVessel, SheetMetalLaser** · `get_XAxis`
- **AutoCAD.Shared, MechanicalToolkit, MeshToSolid, SheetMetalLaser** · `op_Multiply`
- **AutoCAD.Shared, MechanicalToolkit, PressureVessel, SheetMetalLaser** · `get_YAxis`
- **AutoCAD.Shared, MechanicalToolkit, SheetMetalLaser** · `DotProduct`
- **MechanicalToolkit** · `IsParallelTo`, `Negate`, `op_Addition`, `op_Subtraction`
- **MechanicalToolkit, MeshToSolid** · `GetAngleTo`, `IsEqualTo`, `op_UnaryNegation`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, MeshToSolid, PressureVessel, SheetMetalLaser.

### `Autodesk.AutoCAD.GraphicsInterface.CommonDraw`
- **AutoCAD.Shared** · `get_SubEntityTraits`
- Kiểu được tham chiếu trong AutoCAD.Shared.

### `Autodesk.AutoCAD.GraphicsInterface.Drawable`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD.

### `Autodesk.AutoCAD.GraphicsInterface.DrawableOverrule`
- **AutoCAD.Shared** · `.ctor`, `WorldDraw`
- Kiểu được tham chiếu trong AutoCAD.Shared.

### `Autodesk.AutoCAD.GraphicsInterface.Geometry`
- **AutoCAD.Shared** · `Circle`
- **AutoCAD.Shared, Cad.Host.AutoCAD** · `Draw`, `PopModelTransform`, `PushModelTransform`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD.

### `Autodesk.AutoCAD.GraphicsInterface.SubEntityTraits`
- **AutoCAD.Shared** · `set_Color`
- Kiểu được tham chiếu trong AutoCAD.Shared.

### `Autodesk.AutoCAD.GraphicsInterface.TransientDrawingMode`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD.

### `Autodesk.AutoCAD.GraphicsInterface.TransientManager`
- **AutoCAD.Shared, Cad.Host.AutoCAD** · `AddTransient`, `EraseTransient`, `get_CurrentTransientManager`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD.

### `Autodesk.AutoCAD.GraphicsInterface.WorldDraw`
- **AutoCAD.Shared, Cad.Host.AutoCAD** · `get_Geometry`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD.

### `Autodesk.AutoCAD.GraphicsInterface.WorldGeometry`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD.

### `Autodesk.AutoCAD.Internal.CommandCallback`
- **Cad.Host.AutoCAD** · `.ctor`
- Kiểu được tham chiếu trong Cad.Host.AutoCAD.

### `Autodesk.AutoCAD.Internal.Utils`
- **Cad.Host.AutoCAD** · `AddCommand`
- Kiểu được tham chiếu trong Cad.Host.AutoCAD.

### `Autodesk.AutoCAD.PlottingServices.MatchingPolicy`
- Kiểu được tham chiếu trong Cad.Host.AutoCAD, MechanicalToolkit.

### `Autodesk.AutoCAD.PlottingServices.PlotEngine`
- **Cad.Host.AutoCAD, MechanicalToolkit** · `BeginDocument`, `BeginGenerateGraphics`, `BeginPage`, `BeginPlot`, `EndDocument`, `EndGenerateGraphics`, `EndPage`, `EndPlot`
- Kiểu được tham chiếu trong Cad.Host.AutoCAD, MechanicalToolkit.

### `Autodesk.AutoCAD.PlottingServices.PlotFactory`
- **Cad.Host.AutoCAD, MechanicalToolkit** · `CreatePublishEngine`, `get_ProcessPlotState`
- Kiểu được tham chiếu trong Cad.Host.AutoCAD, MechanicalToolkit.

### `Autodesk.AutoCAD.PlottingServices.PlotInfo`
- **Cad.Host.AutoCAD, MechanicalToolkit** · `.ctor`, `set_Layout`, `set_OverrideSettings`
- Kiểu được tham chiếu trong Cad.Host.AutoCAD, MechanicalToolkit.

### `Autodesk.AutoCAD.PlottingServices.PlotInfoValidator`
- **Cad.Host.AutoCAD, MechanicalToolkit** · `.ctor`, `Validate`, `set_MediaMatchingPolicy`
- Kiểu được tham chiếu trong Cad.Host.AutoCAD, MechanicalToolkit.

### `Autodesk.AutoCAD.PlottingServices.PlotMessageIndex`
- Kiểu được tham chiếu trong Cad.Host.AutoCAD, MechanicalToolkit.

### `Autodesk.AutoCAD.PlottingServices.PlotPageInfo`
- **Cad.Host.AutoCAD, MechanicalToolkit** · `.ctor`
- Kiểu được tham chiếu trong Cad.Host.AutoCAD, MechanicalToolkit.

### `Autodesk.AutoCAD.PlottingServices.PlotProgress`
- **Cad.Host.AutoCAD, MechanicalToolkit** · `get_IsPlotCancelled`, `set_IsVisible`, `set_LowerPlotProgressRange`, `set_LowerSheetProgressRange`, `set_PlotProgressPos`, `set_SheetProgressPos`, `set_StatusMsgString`, `set_UpperPlotProgressRange`, `set_UpperSheetProgressRange`
- Kiểu được tham chiếu trong Cad.Host.AutoCAD, MechanicalToolkit.

### `Autodesk.AutoCAD.PlottingServices.PlotProgressDialog`
- **Cad.Host.AutoCAD, MechanicalToolkit** · `.ctor`, `OnBeginPlot`, `OnBeginSheet`, `OnEndPlot`, `OnEndSheet`, `set_PlotMsgString`
- Kiểu được tham chiếu trong Cad.Host.AutoCAD, MechanicalToolkit.

### `Autodesk.AutoCAD.PlottingServices.ProcessPlotState`
- Kiểu được tham chiếu trong Cad.Host.AutoCAD, MechanicalToolkit.

### `Autodesk.AutoCAD.Runtime.CommandClassAttribute`
- **MasterCAD** · `.ctor`
- Kiểu được tham chiếu trong MasterCAD.

### `Autodesk.AutoCAD.Runtime.CommandFlags`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, SheetMetalLaser.

### `Autodesk.AutoCAD.Runtime.CommandMethodAttribute`
- **AutoCAD.Shared, MasterCAD, MechanicalToolkit, MeshToSolid, PressureVessel, SheetMetalLaser** · `.ctor`
- Kiểu được tham chiếu trong AutoCAD.Shared, MasterCAD, MechanicalToolkit, MeshToSolid, PressureVessel, SheetMetalLaser.

### `Autodesk.AutoCAD.Runtime.DisposableWrapper`
- **AutoCAD.Shared, Cad.Host.AutoCAD** · `get_IsDisposed`
- **AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit** · `op_Inequality`
- **AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, MeshToSolid, PressureVessel, SheetMetalLaser** · `op_Equality`
- **AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, SheetMetalLaser** · `Dispose`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, MeshToSolid, PressureVessel, SheetMetalLaser.

### `Autodesk.AutoCAD.Runtime.ErrorStatus`
- Kiểu được tham chiếu trong Cad.Host.AutoCAD, MechanicalToolkit.

### `Autodesk.AutoCAD.Runtime.Exception`
- **Cad.Host.AutoCAD** · `.ctor`
- **Cad.Host.AutoCAD, MechanicalToolkit** · `get_ErrorStatus`
- Kiểu được tham chiếu trong Cad.Host.AutoCAD, MechanicalToolkit, SheetMetalLaser.

### `Autodesk.AutoCAD.Runtime.ExtensionApplicationAttribute`
- **MasterCAD** · `.ctor`
- Kiểu được tham chiếu trong MasterCAD.

### `Autodesk.AutoCAD.Runtime.ExtensionLoader`
- **MasterCAD** · `Load`
- Kiểu được tham chiếu trong MasterCAD.

### `Autodesk.AutoCAD.Runtime.IExtensionApplication`
- Kiểu được tham chiếu trong MasterCAD.

### `Autodesk.AutoCAD.Runtime.Overrule`
- **AutoCAD.Shared** · `SetExtensionDictionaryEntryFilter`, `SetXDataFilter`
- **AutoCAD.Shared, Cad.Host.AutoCAD** · `AddOverrule`, `RemoveOverrule`, `set_Overruling`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD.

### `Autodesk.AutoCAD.Runtime.RXClass`
- **Cad.Host.AutoCAD** · `get_DxfName`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD.

### `Autodesk.AutoCAD.Runtime.RXObject`
- **AutoCAD.Shared, Cad.Host.AutoCAD** · `GetClass`
- **AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, SheetMetalLaser** · `Clone`
- **Cad.Host.AutoCAD** · `GetRXClass`
- **Cad.Host.AutoCAD, MechanicalToolkit** · `CopyFrom`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD, MechanicalToolkit, SheetMetalLaser.

### `Autodesk.AutoCAD.Windows.DockSides`
- Kiểu được tham chiếu trong Cad.Host.AutoCAD.

### `Autodesk.AutoCAD.Windows.Palette`
- Kiểu được tham chiếu trong Cad.Host.AutoCAD.

### `Autodesk.AutoCAD.Windows.PaletteSet`
- **Cad.Host.AutoCAD** · `.ctor`, `Activate`, `Add`, `AddVisual`, `get_Count`, `get_Dock`, `set_Dock`, `set_DockEnabled`, `set_MinimumSize`, `set_Size`, `set_Style`
- Kiểu được tham chiếu trong Cad.Host.AutoCAD.

### `Autodesk.AutoCAD.Windows.PaletteSetStyles`
- Kiểu được tham chiếu trong Cad.Host.AutoCAD.

### `Autodesk.AutoCAD.Windows.Window`
- **AutoCAD.Shared, Cad.Host.AutoCAD** · `Focus`
- **Cad.Host.AutoCAD** · `get_Visible`, `set_Visible`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD.

### `Autodesk.Windows.ComponentManager`
- **AutoCAD.Shared, Cad.Host.AutoCAD** · `add_ItemInitialized`, `get_Ribbon`, `remove_ItemInitialized`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD.

### `Autodesk.Windows.RibbonButton`
- **AutoCAD.Shared, Cad.Host.AutoCAD** · `.ctor`, `set_Orientation`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD.

### `Autodesk.Windows.RibbonCommandItem`
- **AutoCAD.Shared, Cad.Host.AutoCAD** · `get_CommandParameter`, `set_CommandHandler`, `set_CommandParameter`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD.

### `Autodesk.Windows.RibbonControl`
- **AutoCAD.Shared** · `FindTab`, `set_ActiveTab`
- **AutoCAD.Shared, Cad.Host.AutoCAD** · `get_Tabs`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD.

### `Autodesk.Windows.RibbonItem`
- **AutoCAD.Shared, Cad.Host.AutoCAD** · `set_Image`, `set_LargeImage`, `set_ResizeStyle`, `set_ShowImage`, `set_ShowText`, `set_Size`, `set_Text`, `set_ToolTip`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD.

### `Autodesk.Windows.RibbonItemCollection`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD.

### `Autodesk.Windows.RibbonItemEventArgs`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD.

### `Autodesk.Windows.RibbonItemResizeStyles`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD.

### `Autodesk.Windows.RibbonItemSize`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD.

### `Autodesk.Windows.RibbonPanel`
- **AutoCAD.Shared, Cad.Host.AutoCAD** · `.ctor`, `set_ResizeStyle`, `set_Source`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD.

### `Autodesk.Windows.RibbonPanelCollection`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD.

### `Autodesk.Windows.RibbonPanelSource`
- **AutoCAD.Shared, Cad.Host.AutoCAD** · `.ctor`, `get_Items`, `set_Id`, `set_Title`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD.

### `Autodesk.Windows.RibbonResizeStyles`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD.

### `Autodesk.Windows.RibbonRowBreak`
- **AutoCAD.Shared, Cad.Host.AutoCAD** · `.ctor`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD.

### `Autodesk.Windows.RibbonRowPanel`
- **AutoCAD.Shared, Cad.Host.AutoCAD** · `.ctor`, `get_Items`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD.

### `Autodesk.Windows.RibbonTab`
- **AutoCAD.Shared, Cad.Host.AutoCAD** · `.ctor`, `get_Panels`, `set_Id`, `set_IsActive`, `set_Title`
- **Cad.Host.AutoCAD** · `get_Id`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD.

### `Autodesk.Windows.RibbonTabCollection`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD.

### `Autodesk.Windows.RibbonToolTip`
- **AutoCAD.Shared, Cad.Host.AutoCAD** · `.ctor`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD.

### `Autodesk.Windows.RibbonToolTipBase`
- **AutoCAD.Shared, Cad.Host.AutoCAD** · `set_Content`, `set_Title`
- Kiểu được tham chiếu trong AutoCAD.Shared, Cad.Host.AutoCAD.
