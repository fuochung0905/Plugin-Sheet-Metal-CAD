using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using AutoCAD.Shared.Persistence;
using AutoCAD.Shared.Utils;
using Cad.Contracts.Common;
using Cad.Geometry.Export;
using Cad.Geometry.Mechanical;

namespace MechanicalToolkit.Core
{
    /// <summary>Kết quả tối ưu cắt cho một quy cách.</summary>
    public sealed class SpecCutResult
    {
        public CutListBuilder.SpecGroup Group { get; init; } = new();
        public CutPlanResult Plan { get; init; } = new();
        public double PurchaseKg => Plan.NewBarsByLength.Sum(kv => kv.Key / 1000.0 * kv.Value * Group.KgPerM);
    }

    /// <summary>Dịch vụ lập BOM, tối ưu cắt thanh và xuất Excel/bảng bản vẽ từ metadata.</summary>
    public static class ProductionReportService
    {
        /// <summary>
        /// Quét cấu kiện (toàn bản vẽ hoặc danh sách chọn). Dựng cây để AssemblyId của dữ liệu cũ được suy ra.
        /// Chi tiết chưa có UnitMassKg mà là Solid3d: tính từ thể tích × khối lượng riêng (chỉ trong bộ nhớ).
        /// </summary>
        public static List<MechanicalPartMeta> CollectParts(Database db, Transaction tr, IEnumerable<ObjectId>? only, out int massFromSolid)
        {
            massFromSolid = 0;
            var tree = PartTreeService.ScanDrawing(db, tr);
            HashSet<ObjectId>? filter = only != null ? new HashSet<ObjectId>(only) : null;

            var result = new List<MechanicalPartMeta>();
            foreach (var node in tree.All)
            {
                if (filter != null && !filter.Contains(node.Ref)) continue;
                var m = node.Meta;
                if (m.UnitMassKg <= 0 && BomBuilder.ResolveKgPerMeter(m) <= 0 &&
                    tr.GetObject(node.Ref, OpenMode.ForRead) is Solid3d solid)
                {
                    try
                    {
                        double volMm3 = solid.MassProperties.Volume;
                        double density = m.DensityKgM3 > 0 ? m.DensityKgM3 : MechanicalStandardsCatalog.ResolveDensity(m.Material);
                        if (volMm3 > 0)
                        {
                            m.UnitMassKg = Math.Round(volMm3 * 1e-9 * density, 3);
                            massFromSolid++;
                        }
                    }
                    catch (System.Exception swallowedException)
                    {
                        AutoCAD.Shared.Utils.ErrorLog.Write("ProductionReportService", swallowedException);
                        // Solid lỗi hình học — bỏ qua khối lượng
                    }
                }
                result.Add(m);
            }
            return result;
        }

        public static List<SpecCutResult> OptimizeCuts(IEnumerable<MechanicalPartMeta> parts, IReadOnlyList<StockBar> stock, CutOptions baseOptions) =>
            OptimizeCuts(parts, _ => stock, baseOptions);

        /// <summary>Tối ưu từng quy cách với danh sách phôi riêng (vd cây mới + phôi dư trong kho đúng quy cách đó).</summary>
        public static List<SpecCutResult> OptimizeCuts(IEnumerable<MechanicalPartMeta> parts, Func<CutListBuilder.SpecGroup, IReadOnlyList<StockBar>> stockForGroup, CutOptions baseOptions)
        {
            var list = new List<SpecCutResult>();
            foreach (var g in CutListBuilder.Build(parts))
            {
                var opts = new CutOptions
                {
                    KerfMm = baseOptions.KerfMm,
                    TrimStartMm = baseOptions.TrimStartMm,
                    MinUsefulRemnantMm = baseOptions.MinUsefulRemnantMm,
                    MassKgPerM = g.KgPerM
                };
                list.Add(new SpecCutResult { Group = g, Plan = CutStockOptimizer.Optimize(g.Pieces, stockForGroup(g), opts) });
            }
            return list;
        }

        /// <summary>Đọc "6000" hoặc "6000, 5800" → danh sách cây mới; "2500x2; 1800x1" → phôi dư tồn kho.</summary>
        public static List<StockBar> ParseStock(string newBars, string remnants)
        {
            var list = new List<StockBar>();
            foreach (var tok in Split(newBars))
                if (double.TryParse(tok, NumberStyles.Float, CultureInfo.InvariantCulture, out double len) && len > 0)
                    list.Add(new StockBar { LengthMm = len, Qty = -1, Label = $"Cây {len:0}" });
            if (list.Count == 0) list.Add(new StockBar { LengthMm = 6000, Qty = -1, Label = "Cây 6000" });

            foreach (var tok in Split(remnants))
            {
                var parts = tok.ToLowerInvariant().Split('x', '*', '×');
                if (!double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double len) || len <= 0) continue;
                int qty = parts.Length > 1 && int.TryParse(parts[1], out int q) ? Math.Max(1, q) : 1;
                list.Add(new StockBar { LengthMm = len, Qty = qty, IsRemnant = true, Label = $"Phôi dư {len:0}" });
            }
            return list;
        }

        private static IEnumerable<string> Split(string s) =>
            (s ?? string.Empty).Replace(';', ',').Split(',').Select(t => t.Trim().Replace(" ", "")).Where(t => t.Length > 0);

        // ------------------------------------------------------------------ EXCEL
        public static string DefaultExcelPath(Database db, string suffix)
        {
            string dir, name;
            try
            {
                string dwg = db.Filename;
                bool saved = !string.IsNullOrEmpty(dwg) && File.Exists(dwg) &&
                             !dwg.EndsWith(".dwt", StringComparison.OrdinalIgnoreCase) &&
                             !Path.GetDirectoryName(dwg)!.Contains("Template", StringComparison.OrdinalIgnoreCase);
                dir = saved ? Path.GetDirectoryName(dwg)! : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                name = saved ? Path.GetFileNameWithoutExtension(dwg) : "BanVe";
            }
            catch (System.Exception swallowedException)
            {
                AutoCAD.Shared.Utils.ErrorLog.Write("ProductionReportService", swallowedException);
                dir = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                name = "BanVe";
            }
            return Path.Combine(dir, $"{name}_{suffix}_{DateTime.Now:yyyyMMdd_HHmm}.xlsx");
        }

        /// <summary>Hỏi nơi lưu (mặc định cạnh file DWG). Trả về null nếu người dùng hủy.</summary>
        public static string? AskSavePath(string defaultPath)
        {
            var dlg = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Lưu file Excel",
                Filter = "Excel (*.xlsx)|*.xlsx",
                FileName = Path.GetFileName(defaultPath),
                InitialDirectory = Path.GetDirectoryName(defaultPath),
                AddExtension = true,
                OverwritePrompt = true
            };
            return dlg.ShowDialog() == true ? dlg.FileName : null;
        }

        public static void TryOpenFile(string path)
        {
            try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
            catch (System.Exception swallowedException) { AutoCAD.Shared.Utils.ErrorLog.Write("ProductionReportService", swallowedException); /* không có Excel — bỏ qua */ }
        }

        public static XlsxSheet BomSheet(BomResult bom, string title)
        {
            var s = new XlsxSheet
            {
                Name = "BOM",
                Title = title,
                Headers = new[] { "STT", "Mã CT", "Nhóm", "Loại", "Quy cách", "Vật liệu", "Tiêu chuẩn", "Dài cắt (mm)", "Cắt đầu", "SL", "KL/chiếc (kg)", "Tổng KL (kg)", "Tổng dài (m)", "Cụm", "Nhà cung cấp", "Mã hàng", "Lắp ghép", "Ghi chú" },
                ColumnWidths = new double[] { 6, 16, 11, 16, 30, 18, 14, 12, 9, 6, 13, 13, 12, 18, 16, 16, 14, 18 }
            };
            foreach (var r in bom.Rows)
            {
                s.Rows.Add(new object?[]
                {
                    r.ItemNo, r.PartNumber, r.Procurement, r.Category, r.Spec, r.Material, r.Standard,
                    r.CutLengthMm > 0 ? r.CutLengthMm : null, r.EndCuts, r.Qty,
                    r.UnitMassKg > 0 ? r.UnitMassKg : null, r.UnitMassKg > 0 ? r.TotalMassKg : null,
                    r.CutLengthMm > 0 ? r.TotalLengthM : null, r.Assemblies, r.Vendor, r.VendorPartNumber, r.FitCode,
                    r.UnitMassKg <= 0 ? "Chưa có khối lượng" : r.MassEstimated ? "KL ước tính" : string.Empty
                });
            }
            s.FooterRows.Add(new object?[] { "", "", "", "", "TỔNG CỘNG", "", "", "", "", bom.TotalQty, "", bom.TotalMassKg });
            foreach (var proc in bom.Rows.GroupBy(r => r.Procurement))
                s.FooterRows.Add(new object?[] { "", "", "", "", $"  {proc.Key}", "", "", "", "", proc.Sum(r => r.Qty), "", Math.Round(proc.Sum(r => r.TotalMassKg), 2) });
            return s;
        }

        public static XlsxSheet CutSheet(IReadOnlyList<SpecCutResult> cuts, CutOptions opt)
        {
            var s = new XlsxSheet
            {
                Name = "Phiếu cắt thanh",
                Title = $"PHIẾU CẮT THANH — mạch cưa {opt.KerfMm:0.#} mm, bỏ đầu {opt.TrimStartMm:0} mm, giữ phôi dư ≥ {opt.MinUsefulRemnantMm:0} mm",
                Headers = new[] { "Quy cách", "Vật liệu", "Cây #", "Loại phôi", "Dài phôi (mm)", "Phương án cắt (mm)", "Số đoạn", "Dư (mm)", "Xử lý phần dư" },
                ColumnWidths = new double[] { 22, 16, 7, 11, 13, 60, 9, 10, 16 }
            };
            foreach (var c in cuts)
            {
                foreach (var b in c.Plan.Bars)
                {
                    s.Rows.Add(new object?[]
                    {
                        c.Group.Spec, c.Group.Material, b.Index, b.FromRemnant ? "Phôi dư" : "Cây mới", b.StockLengthMm,
                        string.Join(" + ", b.Pieces.Select(p => p.LengthMm.ToString("0.#", CultureInfo.InvariantCulture) + (p.EndCuts.Contains("45") ? "(45°)" : ""))),
                        b.Pieces.Count, b.RemainderMm, b.RemainderMm <= 0 ? "" : b.RemainderIsUseful ? "Giữ lại" : "Phế"
                    });
                }
                foreach (var u in c.Plan.Unplaced)
                    s.Rows.Add(new object?[] { c.Group.Spec, c.Group.Material, "!", "QUÁ DÀI", null, $"{u.LengthMm:0.#} — dài hơn cây phôi, cần nối/đặt thanh dài", 1, null, "" });
            }
            return s;
        }

        public static XlsxSheet PurchaseSheet(IReadOnlyList<SpecCutResult> cuts)
        {
            var s = new XlsxSheet
            {
                Name = "Tổng hợp mua thanh",
                Title = "TỔNG HỢP MUA VẬT TƯ DẠNG THANH",
                Headers = new[] { "Quy cách", "Vật liệu", "Số chi tiết", "Tổng dài chi tiết (m)", "Cây mới cần mua", "Phôi dư đã dùng", "Phế liệu (%)", "Phôi dư giữ lại (m)", "kg/m", "KL mua (kg)" },
                ColumnWidths = new double[] { 22, 16, 11, 18, 22, 14, 12, 17, 8, 12 }
            };
            foreach (var c in cuts)
            {
                string bars = string.Join(", ", c.Plan.NewBarsByLength.OrderByDescending(kv => kv.Key).Select(kv => $"{kv.Value} cây × {kv.Key:0}"));
                s.Rows.Add(new object?[]
                {
                    c.Group.Spec, c.Group.Material, c.Group.PieceCount, Math.Round(c.Plan.TotalPieceLengthMm / 1000.0, 2),
                    bars, c.Plan.RemnantsUsed, Math.Round(c.Plan.ScrapPercent, 1), Math.Round(c.Plan.UsefulRemnantMm / 1000.0, 2),
                    c.Group.KgPerM > 0 ? Math.Round(c.Group.KgPerM, 3) : null,
                    c.Group.KgPerM > 0 ? Math.Round(c.PurchaseKg, 1) : null
                });
            }
            return s;
        }

        // ------------------------------------------------------------------ BẢNG TRÊN BẢN VẼ
        public static ObjectId InsertBomTable(Database db, Transaction tr, Point3d pt, BomResult bom, double textHeight)
        {
            bool hasPartNumbers = bom.Rows.Any(r => !string.IsNullOrEmpty(r.PartNumber));
            string[] headers = { "STT", "Quy cách", "Vật liệu", "Dài cắt", "SL", "KL (kg)" };
            var rows = bom.Rows.Select(r => new[]
            {
                r.ItemNo.ToString(CultureInfo.InvariantCulture),
                hasPartNumbers && !string.IsNullOrEmpty(r.PartNumber) ? $"{r.PartNumber} — {r.Spec}" : r.Spec,
                r.Material,
                r.CutLengthMm > 0 ? r.CutLengthMm.ToString("0.#", CultureInfo.InvariantCulture) + (r.EndCuts.Contains("45") ? " (45°)" : "") : "-",
                r.Qty.ToString(CultureInfo.InvariantCulture),
                r.UnitMassKg > 0 ? r.TotalMassKg.ToString("0.##", CultureInfo.InvariantCulture) : "-"
            }).ToList();
            rows.Add(new[] { "", "TỔNG", "", "", bom.TotalQty.ToString(CultureInfo.InvariantCulture), bom.TotalMassKg.ToString("0.##", CultureInfo.InvariantCulture) });
            return TableHelper.CreateTable(db, tr, pt, "BẢNG KÊ VẬT TƯ (BOM)", headers, rows,
                textHeight: textHeight, rowHeight: textHeight * 2.4, columnWidth: textHeight * 14);
        }

        public static ObjectId InsertCutTable(Database db, Transaction tr, Point3d pt, IReadOnlyList<SpecCutResult> cuts, double textHeight)
        {
            string[] headers = { "Quy cách", "Cây", "Phôi", "Phương án cắt", "Dư" };
            var rows = new List<string[]>();
            foreach (var c in cuts)
                foreach (var b in c.Plan.Bars)
                    rows.Add(new[]
                    {
                        c.Group.Spec, b.Index.ToString(CultureInfo.InvariantCulture),
                        (b.FromRemnant ? "Dư " : "") + b.StockLengthMm.ToString("0", CultureInfo.InvariantCulture),
                        string.Join(" + ", b.Pieces.Select(p => p.LengthMm.ToString("0.#", CultureInfo.InvariantCulture))),
                        b.RemainderMm.ToString("0", CultureInfo.InvariantCulture) + (b.RemainderIsUseful ? " (giữ)" : "")
                    });
            return TableHelper.CreateTable(db, tr, pt, "PHIẾU CẮT THANH", headers, rows,
                textHeight: textHeight, rowHeight: textHeight * 2.4, columnWidth: textHeight * 22);
        }

        /// <summary>Chiều cao chữ bảng hợp với kích thước bản vẽ (≈ 1/150 đường chéo vùng vẽ, tối thiểu 2.5).</summary>
        public static double SuggestTextHeight(Database db)
        {
            try
            {
                var ext = db.Extmax - db.Extmin;
                double diag = ext.Length;
                if (double.IsNaN(diag) || diag <= 0 || diag > 1e8) return 3.5;
                return Math.Max(2.5, Math.Round(diag / 150.0, 1));
            }
            catch (System.Exception swallowedException)
            {
                AutoCAD.Shared.Utils.ErrorLog.Write("ProductionReportService", swallowedException);
                return 3.5;
            }
        }
    }
}
