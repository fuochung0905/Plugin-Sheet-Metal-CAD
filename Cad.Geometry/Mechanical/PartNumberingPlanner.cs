using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Cad.Contracts.Common;

namespace Cad.Geometry.Mechanical
{
    public sealed class PartNumberingOptions
    {
        public string ProjectCode { get; init; } = "DA01";
        public string Pattern { get; init; } = "{DuAn}-{Nhom}-{STT}";
        public bool NumberStandardParts { get; init; }
        /// <summary>true = đánh lại toàn bộ (bỏ mã cũ). Mặc định giữ mã đã phát hành, chỉ cấp mã cho vật tư mới.</summary>
        public bool Renumber { get; init; }
    }

    public sealed class PartNumberingResult
    {
        /// <summary>PartId → mã chi tiết mới (chỉ những cấu kiện cần ghi).</summary>
        public Dictionary<string, string> NumberByPartId { get; } = new(StringComparer.Ordinal);
        public int NewNumberCount { get; set; }
        public int KeptNumberCount { get; set; }
        public List<string> Warnings { get; } = new();
    }

    /// <summary>
    /// Cấp mã chi tiết theo quy tắc công ty: mọi cấu kiện cùng một dòng BOM dùng chung một mã;
    /// mã đã có được giữ nguyên (không đánh lại khi thêm chi tiết), mã mới nối tiếp số lớn nhất của nhóm.
    /// </summary>
    public static class PartNumberingPlanner
    {
        /// <summary>Mã nhóm theo loại cấu kiện.</summary>
        public static string GroupCode(MechanicalPartMeta part, string procurement)
        {
            if (procurement == BomBuilder.Purchased)
                return part.Role == PartRole.Fastener || part.Category == "Fastener" ? "TC" : "MN";   // TC = tiêu chuẩn
            return part.Category switch
            {
                "FrameMember" => "KH",
                "SheetPart" => "TON",
                "Pipe" or "PipeFitting" or "Elbow" => "ONG",
                "GussetPlate" or "Plate" => "TAM",
                _ => "CT"
            };
        }

        public static string Format(string pattern, string projectCode, string groupCode, int sequence) =>
            (string.IsNullOrWhiteSpace(pattern) ? "{DuAn}-{Nhom}-{STT}" : pattern)
                .Replace("{DuAn}", projectCode)
                .Replace("{Nhom}", groupCode)
                .Replace("{STT}", sequence.ToString("000", CultureInfo.InvariantCulture));

        public static PartNumberingResult Assign(IReadOnlyList<MechanicalPartMeta> parts, PartNumberingOptions options)
        {
            var result = new PartNumberingResult();
            var bom = BomBuilder.Build(parts);
            var partsByRow = parts
                .Select(part => (Part: part, Row: BomBuilder.FindItemNumber(bom, part)))
                .Where(entry => entry.Row > 0)
                .GroupBy(entry => entry.Row)
                .ToDictionary(group => group.Key, group => group.Select(entry => entry.Part).ToList());

            // Số thứ tự lớn nhất đang dùng của từng nhóm (để nối tiếp)
            var highestSequence = new Dictionary<string, int>(StringComparer.Ordinal);
            var assignedNumbers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (!options.Renumber)
            {
                foreach (var part in parts.Where(part => !string.IsNullOrWhiteSpace(part.PartNumber)))
                {
                    assignedNumbers.Add(part.PartNumber);
                    foreach (string group in new[] { "KH", "TON", "ONG", "TAM", "CT", "MN", "TC" })
                    {
                        int sequence = TryParseSequence(part.PartNumber, options, group);
                        if (sequence > 0) highestSequence[group] = Math.Max(highestSequence.TryGetValue(group, out int current) ? current : 0, sequence);
                    }
                }
            }

            foreach (var row in bom.Rows.OrderBy(row => row.ItemNo))
            {
                if (!partsByRow.TryGetValue(row.ItemNo, out var rowParts)) continue;
                string groupCode = GroupCode(rowParts[0], row.Procurement);
                if (groupCode == "TC" && !options.NumberStandardParts) continue;

                string number = string.Empty;
                if (!options.Renumber)
                {
                    var existingNumbers = rowParts.Select(part => part.PartNumber).Where(value => !string.IsNullOrWhiteSpace(value)).Distinct().ToList();
                    if (existingNumbers.Count > 1)
                        result.Warnings.Add($"Dòng BOM {row.ItemNo} ({row.Spec}) có {existingNumbers.Count} mã khác nhau ({string.Join(", ", existingNumbers)}) — giữ {existingNumbers[0]}.");
                    if (existingNumbers.Count > 0) number = existingNumbers[0];
                }

                if (string.IsNullOrEmpty(number))
                {
                    int nextSequence = (highestSequence.TryGetValue(groupCode, out int current) ? current : 0) + 1;
                    number = Format(options.Pattern, options.ProjectCode, groupCode, nextSequence);
                    while (assignedNumbers.Contains(number)) number = Format(options.Pattern, options.ProjectCode, groupCode, ++nextSequence);
                    highestSequence[groupCode] = nextSequence;
                    assignedNumbers.Add(number);
                    result.NewNumberCount++;
                }
                else
                {
                    result.KeptNumberCount++;
                }

                foreach (var part in rowParts.Where(part => part.PartNumber != number))
                    result.NumberByPartId[part.PartId] = number;
            }

            // Cùng một mã nhưng nằm ở hai dòng BOM khác nhau = trùng mã cho vật tư khác nhau
            foreach (var duplicate in parts.Where(part => !string.IsNullOrWhiteSpace(part.PartNumber) && !result.NumberByPartId.ContainsKey(part.PartId))
                         .GroupBy(part => part.PartNumber, StringComparer.OrdinalIgnoreCase)
                         .Where(group => group.Select(part => BomBuilder.FindItemNumber(bom, part)).Distinct().Count() > 1))
                result.Warnings.Add($"Mã {duplicate.Key} đang dùng cho nhiều quy cách khác nhau — kiểm tra lại (PART_NUMBER với tùy chọn đánh lại).");
            return result;
        }

        private static int TryParseSequence(string partNumber, PartNumberingOptions options, string groupCode)
        {
            string template = Regex.Escape(Format(options.Pattern, options.ProjectCode, groupCode, 0)).Replace("000", "(\\d+)");
            var match = Regex.Match(partNumber, "^" + template + "$", RegexOptions.IgnoreCase);
            return match.Success && int.TryParse(match.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int sequence) ? sequence : 0;
        }
    }
}
