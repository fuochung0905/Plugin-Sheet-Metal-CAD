using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Cad.Geometry.Mechanical
{
    public sealed class RemnantItem
    {
        public string Spec { get; set; } = string.Empty;
        public string Material { get; set; } = string.Empty;
        public double LengthMm { get; set; }
        public int Quantity { get; set; } = 1;
        public string Location { get; set; } = string.Empty;
    }

    /// <summary>
    /// Kho phôi dư dùng chung (file CSV trên ổ mạng): Quy cách;Vật liệu;Chiều dài;Số lượng;Vị trí.
    /// CUT_OPTIMIZE lấy phôi dư đúng quy cách trước khi mua cây mới, rồi trừ phôi đã dùng và cộng phôi dư mới.
    /// </summary>
    public static class RemnantInventory
    {
        public const string Header = "Quy cách;Vật liệu;Chiều dài (mm);Số lượng;Vị trí";

        public static List<RemnantItem> Parse(string csvText)
        {
            var items = new List<RemnantItem>();
            foreach (var rawLine in (csvText ?? string.Empty).Split('\n'))
            {
                string line = rawLine.Trim().TrimStart('﻿');
                if (line.Length == 0 || line.StartsWith("Quy cách", StringComparison.OrdinalIgnoreCase) || line.StartsWith("#")) continue;
                var fields = line.Split(';', '\t');
                if (fields.Length < 3) continue;
                if (!double.TryParse(fields[2].Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double length) || length <= 0) continue;
                int quantity = fields.Length > 3 && int.TryParse(fields[3].Trim(), out int parsed) ? parsed : 1;
                if (quantity <= 0) continue;
                items.Add(new RemnantItem
                {
                    Spec = fields[0].Trim(), Material = fields[1].Trim(), LengthMm = length, Quantity = quantity,
                    Location = fields.Length > 4 ? fields[4].Trim() : string.Empty
                });
            }
            return items;
        }

        public static string Format(IEnumerable<RemnantItem> items)
        {
            var builder = new StringBuilder().AppendLine(Header);
            foreach (var item in items.Where(item => item.Quantity > 0).OrderBy(item => item.Spec).ThenByDescending(item => item.LengthMm))
                builder.AppendLine($"{item.Spec};{item.Material};{item.LengthMm.ToString("0.#", CultureInfo.InvariantCulture)};{item.Quantity};{item.Location}");
            return builder.ToString();
        }

        /// <summary>Chuẩn hoá quy cách để so khớp: bỏ khoảng trắng, "x" và "×" như nhau, không phân biệt hoa thường.</summary>
        public static string NormalizeSpec(string spec) =>
            Regex.Replace((spec ?? string.Empty).ToUpperInvariant().Replace('×', 'X').Replace("*", "X"), @"\s+", string.Empty);

        public static bool Matches(RemnantItem item, string spec, string material) =>
            NormalizeSpec(item.Spec) == NormalizeSpec(spec) &&
            (string.IsNullOrWhiteSpace(item.Material) || string.Equals(item.Material.Trim(), (material ?? string.Empty).Trim(), StringComparison.OrdinalIgnoreCase));

        public static List<StockBar> ToStockBars(IEnumerable<RemnantItem> items, string spec, string material) =>
            items.Where(item => Matches(item, spec, material))
                 .Select(item => new StockBar { LengthMm = item.LengthMm, Qty = item.Quantity, IsRemnant = true, Label = $"Phôi dư {item.LengthMm:0}{(string.IsNullOrEmpty(item.Location) ? "" : " @" + item.Location)}" })
                 .ToList();

        /// <summary>Cập nhật kho sau khi cắt: trừ các phôi dư đã dùng, cộng các đuôi còn dùng được.</summary>
        public static List<RemnantItem> ApplyPlan(IReadOnlyList<RemnantItem> inventory, string spec, string material, CutPlanResult plan)
        {
            var updated = inventory.Select(item => new RemnantItem { Spec = item.Spec, Material = item.Material, LengthMm = item.LengthMm, Quantity = item.Quantity, Location = item.Location }).ToList();
            foreach (var bar in plan.Bars.Where(bar => bar.FromRemnant))
            {
                var used = updated.FirstOrDefault(item => Matches(item, spec, material) && Math.Abs(item.LengthMm - bar.StockLengthMm) < 0.5 && item.Quantity > 0);
                if (used != null) used.Quantity--;
            }
            foreach (var bar in plan.Bars.Where(bar => bar.RemainderIsUseful && bar.RemainderMm > 0))
            {
                double length = Math.Floor(bar.RemainderMm);
                var existing = updated.FirstOrDefault(item => Matches(item, spec, material) && Math.Abs(item.LengthMm - length) < 0.5 && string.IsNullOrEmpty(item.Location));
                if (existing != null) existing.Quantity++;
                else updated.Add(new RemnantItem { Spec = spec, Material = material, LengthMm = length, Quantity = 1 });
            }
            return updated.Where(item => item.Quantity > 0).ToList();
        }
    }
}
