using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using AutoCAD.Shared.Events;
using AutoCAD.Shared.Persistence;
using Cad.Geometry.Export;
using Cad.Geometry.Mechanical;
using Cad.Contracts.Common;
using AutoCAD.Shared.Extensions;
using MechanicalToolkit.Core;
using MechanicalToolkit.UI;
using ParamFieldSpec = MechanicalToolkit.UI.ParamFieldSpec;
using AutoCAD.Shared.UI;

namespace MechanicalToolkit
{
    /// <summary>Lệnh xuất sản xuất: BOM chuẩn xưởng, tối ưu cắt thanh, xuất Excel.</summary>
    public class ProductionCommands
    {
        // ============================================================
        // MACHINE_BOM — Bảng kê vật tư (bản vẽ + Excel: BOM, phiếu cắt, tổng hợp mua)
        // ============================================================
        [CommandMethod("MACHINE_BOM", CommandFlags.UsePickSet)]
        public void MachineBom()
        {
            var doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var ed = doc.Editor;
            if (!DrawingUnitsGuard.Confirm(doc)) return;

            var projectSettings = ProjectSettingsService.Read(doc.Database);
            var dlg = ComponentParamsDialog.Prompt(
                "MACHINE_BOM",
                "Bảng Kê Vật Tư (MACHINE_BOM)",
                "Gom theo quy cách / vật liệu / chiều dài cắt. Bỏ qua lỗ & nút cụm. Thanh khung được tối ưu cắt theo cây phôi.",
                ParamFieldSpec.Combo("scope", "Phạm vi", new[] { "Toàn bản vẽ", "Chọn đối tượng" }, "Toàn bản vẽ"),
                ParamFieldSpec.Check("byAsm", "Tách dòng theo cụm (AssemblyId)", false),
                ParamFieldSpec.Check("table", "Chèn bảng BOM vào bản vẽ", true),
                ParamFieldSpec.Check("excel", "Xuất Excel (BOM + phiếu cắt + tổng hợp mua)", true),
                ParamFieldSpec.Str("stock", "Cây phôi mới (mm, vd 6000 hoặc 6000,5800)", projectSettings.StockBarLengths),
                ParamFieldSpec.Num("kerf", "Mạch cưa", projectSettings.SawKerfMillimeters),
                ParamFieldSpec.Num("trim", "Bỏ đầu thanh", projectSettings.TrimStartMillimeters));
            if (dlg == null) return;

            IEnumerable<ObjectId>? only = null;
            if (dlg.GetString("scope").StartsWith("Chọn"))
            {
                var sel = ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\nChọn các cấu kiện cần lập BOM: " });
                if (sel.Status != PromptStatus.OK) return;
                only = sel.Value.GetObjectIds();
            }

            using (doc.LockDocument())
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                var parts = ProductionReportService.CollectParts(doc.Database, tr, only, out int massFromSolid);
                if (parts.Count == 0)
                {
                    ed.WriteMessage("\n[MACHINE_BOM] Không có cấu kiện nào mang metadata cơ khí. Hãy dựng chi tiết bằng các lệnh của bộ công cụ.");
                    tr.Commit();
                    return;
                }

                var bom = BomBuilder.Build(parts, new BomOptions { SplitByAssembly = dlg.GetBool("byAsm", false) });
                var cutOpt = new CutOptions { KerfMm = dlg.GetDouble("kerf", projectSettings.SawKerfMillimeters), TrimStartMm = dlg.GetDouble("trim", projectSettings.TrimStartMillimeters) };
                var cuts = ProductionReportService.OptimizeCuts(parts, ProductionReportService.ParseStock(dlg.GetString("stock", projectSettings.StockBarLengths), ""), cutOpt);

                ed.WriteMessage($"\n[MACHINE_BOM] {bom.Rows.Count} dòng vật tư, {bom.TotalQty} chi tiết, tổng ≈ {bom.TotalMassKg:0.##} kg " +
                                $"(bỏ qua {bom.SkippedFeatures} lỗ/nút cụm; {massFromSolid} khối lượng tính từ khối 3D).");
                if (bom.UnknownMassRows > 0)
                {
                    ed.WriteMessage($"\n  ! {bom.UnknownMassRows} dòng chưa xác định được khối lượng (xem cột Ghi chú trong Excel).");
                    foreach (var row in bom.Rows.Where(row => row.UnitMassKg <= 0).Take(20))
                        AutoCAD.Shared.UI.WarningCenter.Add("MACHINE_BOM", $"Chưa có khối lượng: {row.Category} {row.Spec} ({row.Material})");
                }
                foreach (var c in cuts)
                    ed.WriteMessage($"\n  Thanh {c.Group.Spec}: {c.Group.PieceCount} đoạn → {string.Join(", ", c.Plan.NewBarsByLength.Select(kv => $"{kv.Value} cây {kv.Key:0}"))}, phế {c.Plan.ScrapPercent:0.0}%");

                if (dlg.GetBool("table", true))
                {
                    var pt = ed.GetPointWcs("\nChọn điểm đặt bảng BOM <Enter = bỏ qua>: ");
                    if (pt.Status == PromptStatus.OK)
                        ProductionReportService.InsertBomTable(doc.Database, tr, pt.Value, bom, ProductionReportService.SuggestTextHeight(doc.Database));
                }
                tr.Commit();

                if (dlg.GetBool("excel", true))
                    ExportExcel(ed, doc.Database, "BOM", new List<XlsxSheet>
                    {
                        ProductionReportService.BomSheet(bom, $"BẢNG KÊ VẬT TƯ — {System.IO.Path.GetFileNameWithoutExtension(doc.Name)} — {DateTime.Now:dd/MM/yyyy}"),
                        ProductionReportService.CutSheet(cuts, cutOpt),
                        ProductionReportService.PurchaseSheet(cuts)
                    });
            }
            DrawingEventHub.NotifyManualChange("MACHINE_BOM");
        }

        // ============================================================
        // CUT_OPTIMIZE — Tối ưu cắt thanh 1D (nhôm định hình / thép hộp / ống)
        // ============================================================
        [CommandMethod("CUT_OPTIMIZE", CommandFlags.UsePickSet)]
        public void CutOptimize()
        {
            var doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var ed = doc.Editor;
            if (!DrawingUnitsGuard.Confirm(doc)) return;

            // Lấy lựa chọn sẵn trước khi mở hộp thoại (hộp thoại làm mất pickfirst)
            ObjectId[]? preselected = null;
            var implied = ed.SelectImplied();
            if (implied.Status == PromptStatus.OK && implied.Value != null && implied.Value.Count > 0)
                preselected = implied.Value.GetObjectIds();

            var projectSettings = ProjectSettingsService.Read(doc.Database);
            var dlg = ComponentParamsDialog.Prompt(
                "CUT_OPTIMIZE",
                "Tối Ưu Cắt Thanh (CUT_OPTIMIZE)",
                "Xếp các đoạn cần cắt vào cây phôi sao cho ít cây và ít phế nhất. Dùng phôi dư tồn kho trước.",
                ParamFieldSpec.Str("stock", "Cây phôi mới (mm, vd 6000 hoặc 6000,5800)", projectSettings.StockBarLengths),
                ParamFieldSpec.Str("remnants", "Phôi dư tồn kho (vd 2500x2; 1800x1)", ""),
                ParamFieldSpec.Num("kerf", "Mạch cưa", projectSettings.SawKerfMillimeters),
                ParamFieldSpec.Num("trim", "Bỏ đầu thanh", projectSettings.TrimStartMillimeters),
                ParamFieldSpec.Num("keep", "Giữ phôi dư từ", 300.0),
                ParamFieldSpec.Check("inventory", "Dùng kho phôi dư chung (file CSV)", true),
                ParamFieldSpec.Check("table", "Chèn phiếu cắt vào bản vẽ", true),
                ParamFieldSpec.Check("excel", "Xuất Excel", true));
            if (dlg == null) return;

            IEnumerable<ObjectId>? only = preselected;
            if (only == null)
            {
                var sel = ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\nChọn các thanh cần cắt <Enter = toàn bộ thanh trong bản vẽ>: " });
                if (sel.Status == PromptStatus.OK) only = sel.Value.GetObjectIds();
                else if (sel.Status != PromptStatus.Error && sel.Status != PromptStatus.None) return; // Esc
            }

            var cutOpt = new CutOptions
            {
                KerfMm = Math.Max(0, dlg.GetDouble("kerf", projectSettings.SawKerfMillimeters)),
                TrimStartMm = Math.Max(0, dlg.GetDouble("trim", projectSettings.TrimStartMillimeters)),
                MinUsefulRemnantMm = Math.Max(0, dlg.GetDouble("keep", 300))
            };
            var stock = ProductionReportService.ParseStock(dlg.GetString("stock", projectSettings.StockBarLengths), dlg.GetString("remnants", ""));
            bool useInventory = dlg.GetBool("inventory", true);
            string inventoryPath = ChangeManagementCommands.ResolveRemnantInventoryPath(projectSettings);
            var inventory = useInventory ? ChangeManagementCommands.LoadRemnantInventory(inventoryPath, ed) : new List<RemnantItem>();
            IReadOnlyList<StockBar> StockFor(CutListBuilder.SpecGroup group) =>
                stock.Concat(RemnantInventory.ToStockBars(inventory, group.Spec, group.Material)).ToList();

            using (doc.LockDocument())
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                var parts = ProductionReportService.CollectParts(doc.Database, tr, only, out _);
                var cuts = ProductionReportService.OptimizeCuts(parts, StockFor, cutOpt);
                if (cuts.Count == 0)
                {
                    ed.WriteMessage("\n[CUT_OPTIMIZE] Không tìm thấy thanh khung/ống có chiều dài cắt trong vùng chọn.");
                    tr.Commit();
                    return;
                }

                foreach (var c in cuts)
                {
                    ed.WriteMessage($"\n\n=== {c.Group.Spec} ({c.Group.Material}) — {c.Group.PieceCount} đoạn, {c.Plan.TotalPieceLengthMm / 1000:0.00} m ===");
                    ed.WriteMessage($"\n  Cần mua: {string.Join(", ", c.Plan.NewBarsByLength.Select(kv => $"{kv.Value} cây × {kv.Key:0}"))}" +
                                    (c.Plan.RemnantsUsed > 0 ? $" + dùng {c.Plan.RemnantsUsed} phôi dư" : "") +
                                    $" | phế {c.Plan.ScrapPercent:0.0}% | giữ lại {c.Plan.UsefulRemnantMm / 1000:0.00} m" +
                                    (c.Group.KgPerM > 0 ? $" | ≈ {c.PurchaseKg:0.#} kg" : ""));
                    foreach (var b in c.Plan.Bars.Take(40))
                        ed.WriteMessage($"\n  #{b.Index,-3} {(b.FromRemnant ? "dư " : "")}{b.StockLengthMm:0}: {b.Pattern}");
                    if (c.Plan.Bars.Count > 40) ed.WriteMessage($"\n  ... ({c.Plan.Bars.Count - 40} cây nữa — xem Excel)");
                    foreach (var u in c.Plan.Unplaced)
                    {
                        ed.WriteMessage($"\n  ! Đoạn {u.LengthMm:0} dài hơn cây phôi — cần nối hoặc đặt thanh dài hơn.");
                        AutoCAD.Shared.UI.WarningCenter.Add("CUT_OPTIMIZE", $"{c.Group.Spec}: đoạn {u.LengthMm:0} mm dài hơn cây phôi — cần nối hoặc đặt thanh dài hơn.");
                    }
                }

                if (dlg.GetBool("table", true))
                {
                    var pt = ed.GetPointWcs("\nChọn điểm đặt phiếu cắt <Enter = bỏ qua>: ");
                    if (pt.Status == PromptStatus.OK)
                        ProductionReportService.InsertCutTable(doc.Database, tr, pt.Value, cuts, ProductionReportService.SuggestTextHeight(doc.Database));
                }
                tr.Commit();

                if (useInventory)
                    ChangeManagementCommands.OfferInventoryUpdate(ed, inventoryPath, inventory, cuts);

                if (dlg.GetBool("excel", true))
                    ExportExcel(ed, doc.Database, "PhieuCat", new List<XlsxSheet>
                    {
                        ProductionReportService.CutSheet(cuts, cutOpt),
                        ProductionReportService.PurchaseSheet(cuts)
                    });
            }
            DrawingEventHub.NotifyManualChange("CUT_OPTIMIZE");
        }

        // ============================================================
        // MASS_CALC — Khối lượng & trọng tâm theo vật liệu từng chi tiết
        // ============================================================
        [CommandMethod("MASS_CALC", CommandFlags.UsePickSet)]
        public void MassCalc()
        {
            var doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var ed = doc.Editor;
            if (!DrawingUnitsGuard.Confirm(doc)) return;

            ObjectId[]? ids = null;
            var implied = ed.SelectImplied();
            if (implied.Status == PromptStatus.OK && implied.Value != null && implied.Value.Count > 0)
                ids = implied.Value.GetObjectIds();

            var matNames = MechanicalStandardsCatalog.Materials.Select(m => $"{m.Name} ({m.DensityKgM3:0} kg/m³)").ToArray();
            var dlg = ComponentParamsDialog.Prompt(
                "MASS_CALC",
                "Khối Lượng & Trọng Tâm (MASS_CALC)",
                "Khối lượng riêng lấy theo vật liệu trong metadata của từng chi tiết. Vật liệu dưới đây chỉ dùng cho khối chưa khai báo.",
                ParamFieldSpec.Combo("mat", "Vật liệu mặc định (khối chưa khai báo)", matNames, matNames[0]),
                ParamFieldSpec.Num("supports", "Số chân / bánh xe đỡ", 4.0, "chiếc"),
                ParamFieldSpec.Num("sf", "Hệ số an toàn tải", 1.5, ""),
                ParamFieldSpec.Check("mark", "Đánh dấu trọng tâm CG trên bản vẽ", true),
                ParamFieldSpec.Check("table", "Chèn bảng khối lượng theo vật liệu", false));
            if (dlg == null) return;

            if (ids == null)
            {
                var sel = ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\nChọn cụm chi tiết cần tính <Enter = toàn bản vẽ>: " });
                if (sel.Status == PromptStatus.OK) ids = sel.Value.GetObjectIds();
                else if (sel.Status == PromptStatus.Cancel) return;
            }

            int defIdx = Math.Max(0, Array.IndexOf(matNames, dlg.GetString("mat", matNames[0])));
            var defMat = MechanicalStandardsCatalog.Materials[defIdx];
            int supports = Math.Max(0, (int)Math.Round(dlg.GetDouble("supports", 4)));
            double sf = Math.Max(1.0, dlg.GetDouble("sf", 1.5));

            using (doc.LockDocument())
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                if (ids == null)
                {
                    var bt = (BlockTable)tr.GetObject(doc.Database.BlockTableId, OpenMode.ForRead);
                    var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead);
                    ids = ms.Cast<ObjectId>().ToArray();
                }

                var items = new List<MassItem>();
                var supportPoints = new List<(double X, double Y)>();
                int skippedBlocks = 0;
                foreach (var id in ids)
                {
                    if (id.IsErased || tr.GetObject(id, OpenMode.ForRead) is not Entity ent) continue;
                    MechanicalPartMeta? meta = null;
                    MechanicalMetadataService.TryReadPartMeta(tr, id, out meta);
                    if (meta != null && (meta.Category == "FrameFoot" || meta.Category.IndexOf("Caster", StringComparison.OrdinalIgnoreCase) >= 0))
                        supportPoints.Add((meta.AxisOriginX, meta.AxisOriginY));

                    if (ent is Solid3d solid)
                    {
                        Solid3dMassProperties mp;
                        try { mp = solid.MassProperties; } catch (System.Exception swallowedException) { AutoCAD.Shared.Utils.ErrorLog.Write("ProductionCommands", swallowedException); continue; }
                        if (mp.Volume <= 0) continue;
                        double density = meta?.DensityKgM3 > 0 ? meta.DensityKgM3 : MechanicalStandardsCatalog.FindMaterial(meta?.Material)?.DensityKgM3 ?? 0;
                        bool assumed = density <= 0;
                        if (assumed) density = defMat.DensityKgM3;
                        items.Add(new MassItem
                        {
                            Label = meta?.Spec ?? "Solid3d",
                            Material = assumed ? $"{defMat.Name} (mặc định)" : (meta?.Material ?? defMat.Name),
                            VolumeMm3 = mp.Volume,
                            DensityKgM3 = density,
                            Cx = mp.Centroid.X, Cy = mp.Centroid.Y, Cz = mp.Centroid.Z,
                            DensityAssumed = assumed
                        });
                    }
                    else if (meta != null && meta.UnitMassKg > 0 && meta.Role != PartRole.Feature && meta.Category != "SheetPart")
                    {
                        // Block bu lông, linh kiện mua ngoài...: dùng khối lượng khai báo, đặt tại tâm bao
                        Point3d c;
                        try
                        {
                            var e = ent.GeometricExtents;
                            c = new Point3d((e.MinPoint.X + e.MaxPoint.X) / 2, (e.MinPoint.Y + e.MaxPoint.Y) / 2, (e.MinPoint.Z + e.MaxPoint.Z) / 2);
                        }
                        catch (System.Exception swallowedException) { AutoCAD.Shared.Utils.ErrorLog.Write("ProductionCommands", swallowedException); c = MechanicalMetadataService.GetAxisOrigin(meta); }
                        items.Add(new MassItem { Label = meta.Spec, Material = meta.Material, GivenMassKg = meta.UnitMassKg * Math.Max(1, meta.Qty), Cx = c.X, Cy = c.Y, Cz = c.Z });
                    }
                    else if (ent is BlockReference)
                    {
                        skippedBlocks++;
                    }
                }

                var sum = MassAggregator.Aggregate(items);
                if (sum.ItemCount == 0)
                {
                    ed.WriteMessage("\n[MASS_CALC] Không có khối 3D hoặc linh kiện có khối lượng trong vùng chọn.");
                    tr.Commit();
                    return;
                }

                ed.WriteMessage($"\n[MASS_CALC] {sum.ItemCount} chi tiết | TỔNG = {sum.TotalMassKg:0.###} kg | CG = ({sum.Cx:0.#}, {sum.Cy:0.#}, {sum.Cz:0.#})");
                foreach (var r in sum.ByMaterial)
                    ed.WriteMessage($"\n   {r.Material,-28} {r.Count,4} ct  {r.MassKg,10:0.###} kg  ({r.Percent:0.#}%)");
                if (sum.AssumedDensityCount > 0)
                {
                    ed.WriteMessage($"\n   ! {sum.AssumedDensityCount} khối chưa khai báo vật liệu → tính theo {defMat.Name}.");
                    AutoCAD.Shared.UI.WarningCenter.Add("MASS_CALC", $"{sum.AssumedDensityCount} khối chưa khai báo vật liệu → tạm tính theo {defMat.Name}.");
                }
                if (skippedBlocks > 0)
                    ed.WriteMessage($"\n   ! Bỏ qua {skippedBlocks} block (chưa tính khối bên trong block).");
                if (supports > 0)
                    ed.WriteMessage($"\n   Tải mỗi chân/bánh xe (chia đều {supports} điểm, hệ số {sf:0.##}): ≈ {sum.LoadPerSupportKg(supports, sf):0.#} kg — trọng tâm lệch thì điểm gần CG chịu nhiều hơn.");

                // Phân bố theo vị trí trọng tâm khi trong vùng chọn có chân tăng chỉnh/bánh xe thật
                if (supportPoints.Count >= 3)
                {
                    var reactions = BeamCalculator.DistributeToSupports(supportPoints, sum.TotalMassKg, sum.Cx, sum.Cy);
                    ed.WriteMessage($"\n   Tải từng chân theo trọng tâm ({supportPoints.Count} chân, hệ số {sf:0.##}):");
                    foreach (var reaction in reactions)
                        ed.WriteMessage($"\n     chân ({reaction.X:0}, {reaction.Y:0}): {reaction.LoadKg * sf:0.#} kg");
                    double heaviestLoad = reactions.Max(reaction => reaction.LoadKg) * sf;
                    ed.WriteMessage($"\n   → Chọn chân/bánh xe tải định mức ≥ {heaviestLoad:0} kg.");
                    if (reactions.Any(reaction => reaction.LoadKg < 0))
                    {
                        ed.WriteMessage("\n   ! Có chân chịu lực âm: trọng tâm nằm ngoài đa giác chân — máy có nguy cơ lật, cần mở rộng chân hoặc neo sàn.");
                        AutoCAD.Shared.UI.WarningCenter.Add("MASS_CALC", "Trọng tâm nằm ngoài đa giác chân đế — nguy cơ lật máy.");
                    }
                }

                if (dlg.GetBool("mark", true))
                {
                    AutoCAD.Shared.Utils.LayerHelper.EnsureLayer(doc.Database, tr, "ISO_CENTER", 1);
                    double size = Math.Max(10, ProductionReportService.SuggestTextHeight(doc.Database) * 4);
                    var cg = new Point3d(sum.Cx, sum.Cy, sum.Cz);
                    foreach (var v in new[] { Vector3d.XAxis, Vector3d.YAxis, Vector3d.ZAxis })
                        doc.Database.AppendToModelSpace(tr, new Line(cg - v * size, cg + v * size) { Layer = "ISO_CENTER" });
                    doc.Database.AppendToModelSpace(tr, new DBText
                    {
                        TextString = $"CG {sum.TotalMassKg:0.##} kg",
                        Position = cg + new Vector3d(size * 0.3, size * 0.3, 0),
                        Height = size * 0.25,
                        Layer = "ISO_CENTER"
                    });
                }

                if (dlg.GetBool("table", false))
                {
                    var pt = ed.GetPointWcs("\nChọn điểm đặt bảng khối lượng <Enter = bỏ qua>: ");
                    if (pt.Status == PromptStatus.OK)
                    {
                        var rows = sum.ByMaterial.Select(r => new[] { r.Material, r.Count.ToString(), r.MassKg.ToString("0.###"), r.Percent.ToString("0.#") + "%" }).ToList();
                        rows.Add(new[] { "TỔNG", sum.ItemCount.ToString(), sum.TotalMassKg.ToString("0.###"), "100%" });
                        rows.Add(new[] { "Trọng tâm CG", $"X {sum.Cx:0.#}", $"Y {sum.Cy:0.#}", $"Z {sum.Cz:0.#}" });
                        double th = ProductionReportService.SuggestTextHeight(doc.Database);
                        AutoCAD.Shared.Utils.TableHelper.CreateTable(doc.Database, tr, pt.Value, "KHỐI LƯỢNG & TRỌNG TÂM",
                            new[] { "Vật liệu", "Số CT", "KL (kg)", "Tỷ lệ" }, rows, th, th * 2.4, th * 16);
                    }
                }
                tr.Commit();
            }
            DrawingEventHub.NotifyManualChange("MASS_CALC");
        }

        private static void ExportExcel(Editor ed, Database db, string suffix, List<XlsxSheet> sheets)
        {
            string? path = ProductionReportService.AskSavePath(ProductionReportService.DefaultExcelPath(db, suffix));
            if (path == null) return;
            try
            {
                XlsxWriter.Write(path, sheets);
                ed.WriteMessage($"\n  → Đã xuất Excel: {path}");
                ProductionReportService.TryOpenFile(path);
            }
            catch (System.IO.IOException ex)
            {
                ed.WriteMessage($"\n  ! Không ghi được file (đang mở trong Excel?): {ex.Message}");
            }
        }
    }

}
