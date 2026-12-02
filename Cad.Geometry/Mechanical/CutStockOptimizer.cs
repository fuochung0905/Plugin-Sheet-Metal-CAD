using System;
using System.Collections.Generic;
using System.Linq;

namespace Cad.Geometry.Mechanical
{
    /// <summary>Một loại chi tiết cần cắt từ thanh (cùng quy cách).</summary>
    public sealed class CutPiece
    {
        public string Label { get; init; } = string.Empty;
        public double LengthMm { get; init; }
        public int Qty { get; init; } = 1;
        /// <summary>Kiểu cắt hai đầu ("0°/0°", "45°/45°") — chỉ để in phiếu cắt.</summary>
        public string EndCuts { get; init; } = "0°/0°";
    }

    /// <summary>Cây phôi có thể dùng: thanh mới (Qty = -1: không giới hạn) hoặc phôi dư tồn kho.</summary>
    public sealed class StockBar
    {
        public double LengthMm { get; init; } = 6000;
        /// <summary>-1 = mua thêm không giới hạn.</summary>
        public int Qty { get; init; } = -1;
        public bool IsRemnant { get; init; }
        public string Label { get; init; } = string.Empty;
    }

    public sealed class CutOptions
    {
        /// <summary>Bề dày mạch cưa/lưỡi cắt (mm) — mất đi sau mỗi nhát cắt.</summary>
        public double KerfMm { get; init; } = 3.0;
        /// <summary>Phần bỏ đầu thanh (đầu xấu/vuông lại đầu) (mm).</summary>
        public double TrimStartMm { get; init; } = 10.0;
        /// <summary>Phôi dư ≥ giá trị này được giữ lại tái sử dụng (không tính là phế).</summary>
        public double MinUsefulRemnantMm { get; init; } = 300.0;
        /// <summary>Khối lượng/m để tính kg mua (0 = bỏ qua).</summary>
        public double MassKgPerM { get; init; }
    }

    public sealed class CutBarResult
    {
        public int Index { get; init; }
        public double StockLengthMm { get; init; }
        public bool FromRemnant { get; init; }
        public List<CutPiece> Pieces { get; } = new();
        public double UsedMm { get; set; }        // chiều dài chi tiết + mạch cưa + bỏ đầu
        public double RemainderMm { get; set; }   // phần còn lại cuối thanh
        public bool RemainderIsUseful { get; set; }
        /// <summary>Chuỗi cắt dễ đọc: "1250 + 1250 + 860 | dư 2610".</summary>
        public string Pattern => string.Join(" + ", Pieces.Select(p => p.LengthMm.ToString("0.#"))) +
                                 $" | dư {RemainderMm:0}" + (RemainderIsUseful ? " (giữ lại)" : "");
    }

    public sealed class CutPlanResult
    {
        public List<CutBarResult> Bars { get; } = new();
        /// <summary>Chi tiết dài hơn mọi cây phôi — cần nối hoặc đặt thanh dài hơn.</summary>
        public List<CutPiece> Unplaced { get; } = new();
        public int NewBarsUsed => Bars.Count(b => !b.FromRemnant);
        public int RemnantsUsed => Bars.Count(b => b.FromRemnant);
        public double TotalPieceLengthMm { get; set; }
        public double TotalStockLengthMm => Bars.Sum(b => b.StockLengthMm);
        /// <summary>Phế liệu thật = tổng phôi − tổng chi tiết − phôi dư giữ lại (gồm mạch cưa, bỏ đầu, đuôi ngắn).</summary>
        public double ScrapMm => Math.Max(0, TotalStockLengthMm - TotalPieceLengthMm - UsefulRemnantMm);
        public double UsefulRemnantMm => Bars.Where(b => b.RemainderIsUseful).Sum(b => b.RemainderMm);
        /// <summary>% phế liệu thật (mạch cưa + bỏ đầu + đuôi ngắn không dùng được) trên tổng chiều dài phôi.</summary>
        public double ScrapPercent => TotalStockLengthMm > 0 ? ScrapMm / TotalStockLengthMm * 100.0 : 0;
        /// <summary>Số cây mới theo từng chiều dài.</summary>
        public Dictionary<double, int> NewBarsByLength =>
            Bars.Where(b => !b.FromRemnant).GroupBy(b => b.StockLengthMm).ToDictionary(g => g.Key, g => g.Count());
        public string Algorithm { get; set; } = string.Empty;
    }

    /// <summary>
    /// Tối ưu cắt thanh 1 chiều (1D cutting stock) cho nhôm định hình / thép hộp / ống.
    /// Chạy nhiều heuristic (FFD, BFD, ghép cặp bù trừ) + cải thiện cục bộ, chọn phương án ít phôi mới nhất,
    /// ít phế nhất. Phôi dư tồn kho được dùng trước. Kết quả luôn hợp lệ (không vượt chiều dài cây).
    /// </summary>
    public static class CutStockOptimizer
    {
        public static CutPlanResult Optimize(IEnumerable<CutPiece> pieces, IEnumerable<StockBar> stock, CutOptions? options = null)
        {
            options ??= new CutOptions();
            var stockList = stock.Where(s => s.LengthMm > 0).ToList();
            if (stockList.Count == 0) stockList.Add(new StockBar { LengthMm = 6000 });

            // Bung số lượng thành từng chi tiết
            var all = new List<CutPiece>();
            foreach (var p in pieces)
                for (int i = 0; i < Math.Max(0, p.Qty); i++)
                    all.Add(new CutPiece { Label = p.Label, LengthMm = p.LengthMm, Qty = 1, EndCuts = p.EndCuts });

            double maxUsable = stockList.Max(s => Usable(s.LengthMm, options));
            var unplaced = all.Where(p => p.LengthMm + options.KerfMm > maxUsable + 1e-9).ToList();
            var placeable = all.Except(unplaced).ToList();

            CutPlanResult? best = null;
            foreach (var (name, run) in Strategies())
            {
                var res = run(placeable, stockList, options);
                res.Algorithm = name;
                Improve(res, stockList, options);
                if (best == null || Comparer<(int, double, double)>.Default.Compare(Score(res), Score(best)) < 0) best = res;
            }

            best!.Unplaced.AddRange(unplaced);
            best.TotalPieceLengthMm = placeable.Sum(p => p.LengthMm);
            Finalize(best, options);
            return best;
        }

        private static IEnumerable<(string, Func<List<CutPiece>, List<StockBar>, CutOptions, CutPlanResult>)> Strategies()
        {
            yield return ("First-Fit Decreasing", (p, s, o) => Pack(p.OrderByDescending(x => x.LengthMm), s, o, bestFit: false));
            yield return ("Best-Fit Decreasing", (p, s, o) => Pack(p.OrderByDescending(x => x.LengthMm), s, o, bestFit: true));
            yield return ("Ghép cặp bù trừ", PackComplementary);
        }

        /// <summary>(số cây mới, chiều dài phôi mới, -phôi dư hữu ích) — càng nhỏ càng tốt.</summary>
        private static (int, double, double) Score(CutPlanResult r) =>
            (r.Bars.Count(b => !b.FromRemnant),
             r.Bars.Where(b => !b.FromRemnant).Sum(b => b.StockLengthMm),
             -r.Bars.Max(b => (double?)Free(b)) ?? 0);

        private static double Usable(double stockLen, CutOptions o) => stockLen - o.TrimStartMm;
        private static double Need(CutPiece p, CutOptions o) => p.LengthMm + o.KerfMm;
        private static double Free(CutBarResult b) => b.StockLengthMm - b.UsedMm;

        private static CutPlanResult Pack(IEnumerable<CutPiece> ordered, List<StockBar> stock, CutOptions o, bool bestFit)
        {
            var res = new CutPlanResult();
            var remnantsLeft = stock.Where(s => s.IsRemnant).SelectMany(s => Enumerable.Repeat(s.LengthMm, Math.Max(0, s.Qty)))
                                    .OrderBy(l => l).ToList();
            var newStock = stock.Where(s => !s.IsRemnant).Select(s => s.LengthMm).Distinct().OrderBy(l => l).ToList();

            foreach (var piece in ordered)
            {
                double need = Need(piece, o);
                var candidates = res.Bars.Where(b => Free(b) >= need - 1e-9);
                var target = bestFit
                    ? candidates.OrderBy(b => Free(b) - need).FirstOrDefault()
                    : candidates.FirstOrDefault();

                if (target == null)
                {
                    // Ưu tiên phôi dư ngắn nhất đủ dài, sau đó cây mới ngắn nhất đủ dài
                    double rem = remnantsLeft.FirstOrDefault(l => Usable(l, o) >= need - 1e-9);
                    if (rem > 0)
                    {
                        remnantsLeft.Remove(rem);
                        target = NewBar(res, rem, true, o);
                    }
                    else
                    {
                        double len = newStock.FirstOrDefault(l => Usable(l, o) >= need - 1e-9);
                        if (len <= 0) continue; // không xảy ra vì đã lọc unplaced
                        target = NewBar(res, len, false, o);
                    }
                }

                target.Pieces.Add(piece);
                target.UsedMm += need;
            }
            return res;
        }

        /// <summary>Mỗi cây: đặt chi tiết dài nhất còn lại, rồi lấp bằng tổ hợp vừa khít nhất (tham lam theo khe trống).</summary>
        private static CutPlanResult PackComplementary(List<CutPiece> pieces, List<StockBar> stock, CutOptions o)
        {
            var res = new CutPlanResult();
            var left = pieces.OrderByDescending(p => p.LengthMm).ToList();
            var remnantsLeft = stock.Where(s => s.IsRemnant).SelectMany(s => Enumerable.Repeat(s.LengthMm, Math.Max(0, s.Qty)))
                                    .OrderBy(l => l).ToList();
            var newStock = stock.Where(s => !s.IsRemnant).Select(s => s.LengthMm).Distinct().OrderBy(l => l).ToList();

            while (left.Count > 0)
            {
                var first = left[0];
                double need = Need(first, o);
                double rem = remnantsLeft.FirstOrDefault(l => Usable(l, o) >= need - 1e-9);
                CutBarResult bar;
                if (rem > 0) { remnantsLeft.Remove(rem); bar = NewBar(res, rem, true, o); }
                else
                {
                    double len = newStock.FirstOrDefault(l => Usable(l, o) >= need - 1e-9);
                    if (len <= 0) { left.RemoveAt(0); continue; }
                    bar = NewBar(res, len, false, o);
                }

                bar.Pieces.Add(first); bar.UsedMm += need; left.RemoveAt(0);

                bool added = true;
                while (added)
                {
                    added = false;
                    double free = Free(bar);
                    // Chi tiết lớn nhất còn vừa khe
                    int idx = left.FindIndex(p => Need(p, o) <= free + 1e-9);
                    if (idx < 0) break;
                    // Thử cặp (i,j) lấp khe tốt hơn một chi tiết đơn
                    double single = Need(left[idx], o);
                    int bi = idx, bj = -1; double bestFill = single;
                    for (int i = idx; i < left.Count && i < idx + 60; i++)
                    {
                        double ni = Need(left[i], o);
                        for (int j = i + 1; j < left.Count && j < i + 60; j++)
                        {
                            double s = ni + Need(left[j], o);
                            if (s <= free + 1e-9 && s > bestFill) { bestFill = s; bi = i; bj = j; }
                        }
                    }
                    var take = new List<int> { bi };
                    if (bj >= 0) take.Add(bj);
                    foreach (int k in take.OrderByDescending(k => k))
                    {
                        bar.Pieces.Add(left[k]); bar.UsedMm += Need(left[k], o); left.RemoveAt(k);
                    }
                    added = true;
                }
            }
            return res;
        }

        /// <summary>Cải thiện cục bộ: thử dồn các chi tiết của thanh ít tải nhất sang các thanh khác để bỏ bớt một cây.</summary>
        private static void Improve(CutPlanResult res, List<StockBar> stock, CutOptions o)
        {
            bool changed = true;
            int guard = 0;
            while (changed && guard++ < 50)
            {
                changed = false;
                foreach (var victim in res.Bars.Where(b => !b.FromRemnant).OrderBy(b => b.UsedMm).ToList())
                {
                    var others = res.Bars.Where(b => b != victim).ToList();
                    var frees = others.ToDictionary(b => b, Free);
                    var moves = new List<(CutPiece, CutBarResult)>();
                    bool ok = true;
                    foreach (var p in victim.Pieces.OrderByDescending(p => p.LengthMm))
                    {
                        double need = Need(p, o);
                        var dest = others.Where(b => frees[b] >= need - 1e-9).OrderBy(b => frees[b] - need).FirstOrDefault();
                        if (dest == null) { ok = false; break; }
                        frees[dest] -= need;
                        moves.Add((p, dest));
                    }
                    if (!ok) continue;
                    foreach (var (p, dest) in moves) { dest.Pieces.Add(p); dest.UsedMm += Need(p, o); }
                    res.Bars.Remove(victim);
                    changed = true;
                    break;
                }
            }
        }

        private static CutBarResult NewBar(CutPlanResult res, double len, bool remnant, CutOptions o)
        {
            var bar = new CutBarResult { Index = res.Bars.Count + 1, StockLengthMm = len, FromRemnant = remnant, UsedMm = o.TrimStartMm };
            res.Bars.Add(bar);
            return bar;
        }

        private static void Finalize(CutPlanResult res, CutOptions o)
        {
            // Sắp xếp: phôi dư trước, rồi theo độ dài; đánh lại số; chi tiết trong thanh dài→ngắn
            var ordered = res.Bars.OrderBy(b => b.FromRemnant ? 0 : 1).ThenByDescending(b => b.StockLengthMm).ThenByDescending(b => b.UsedMm).ToList();
            res.Bars.Clear();
            int i = 1;
            foreach (var b in ordered)
            {
                var sorted = b.Pieces.OrderByDescending(p => p.LengthMm).ToList();
                b.Pieces.Clear(); b.Pieces.AddRange(sorted);
                var nb = new CutBarResult
                {
                    Index = i++, StockLengthMm = b.StockLengthMm, FromRemnant = b.FromRemnant,
                    UsedMm = b.UsedMm, RemainderMm = Math.Max(0, b.StockLengthMm - b.UsedMm)
                };
                // Nhát cắt cuối không cần nếu phần dư ≈ 0: trả lại một mạch cưa
                if (nb.RemainderMm < o.KerfMm) nb.RemainderMm = 0;
                nb.RemainderIsUseful = nb.RemainderMm >= o.MinUsefulRemnantMm;
                nb.Pieces.AddRange(b.Pieces);
                res.Bars.Add(nb);
            }
        }
    }
}
