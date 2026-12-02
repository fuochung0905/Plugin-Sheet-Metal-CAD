using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security;
using System.Text;

namespace Cad.Geometry.Export
{
    /// <summary>Một sheet Excel: tiêu đề, dòng tiêu đề cột, các dòng dữ liệu (string hoặc số).</summary>
    public sealed class XlsxSheet
    {
        public string Name { get; init; } = "Sheet1";
        /// <summary>Dòng tiêu đề lớn phía trên bảng (tùy chọn).</summary>
        public string Title { get; init; } = string.Empty;
        public IReadOnlyList<string> Headers { get; init; } = Array.Empty<string>();
        public List<object?[]> Rows { get; } = new();
        /// <summary>Độ rộng cột (ký tự). Rỗng = tự tính.</summary>
        public double[] ColumnWidths { get; init; } = Array.Empty<double>();
        /// <summary>Các dòng chú thích dưới bảng (vd tổng cộng).</summary>
        public List<object?[]> FooterRows { get; } = new();
    }

    /// <summary>
    /// Ghi file .xlsx (Office Open XML) tối giản, không cần thư viện ngoài:
    /// nhiều sheet, chuỗi Unicode (tiếng Việt), số thực, dòng tiêu đề in đậm có nền, cố định dòng tiêu đề.
    /// </summary>
    public static class XlsxWriter
    {
        public static void Write(string path, IEnumerable<XlsxSheet> sheets)
        {
            var list = sheets.ToList();
            if (list.Count == 0) throw new ArgumentException("Cần ít nhất một sheet.");
            var names = UniqueSheetNames(list.Select(s => s.Name));

            string? dir = Path.GetDirectoryName(Path.GetFullPath(path));
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            using var fs = new FileStream(path, FileMode.Create, FileAccess.Write);
            using var zip = new ZipArchive(fs, ZipArchiveMode.Create);

            Add(zip, "[Content_Types].xml", ContentTypes(list.Count));
            Add(zip, "_rels/.rels",
                "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
                "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"xl/workbook.xml\"/>" +
                "</Relationships>");
            Add(zip, "xl/workbook.xml", Workbook(names));
            Add(zip, "xl/_rels/workbook.xml.rels", WorkbookRels(list.Count));
            Add(zip, "xl/styles.xml", Styles());
            for (int i = 0; i < list.Count; i++)
                Add(zip, $"xl/worksheets/sheet{i + 1}.xml", Sheet(list[i]));
        }

        // Style index: 0 thường, 1 tiêu đề cột (đậm, nền xám, viền), 2 ô dữ liệu có viền, 3 số có viền (#,##0.##), 4 tiêu đề lớn (đậm 14), 5 chân bảng đậm
        private const int SNormal = 0, SHeader = 1, SCell = 2, SNumber = 3, STitle = 4, SFooter = 5;

        private static string Sheet(XlsxSheet s)
        {
            var sb = new StringBuilder();
            int cols = Math.Max(s.Headers.Count, s.Rows.Concat(s.FooterRows).Select(r => r.Length).DefaultIfEmpty(0).Max());
            int headerRow = string.IsNullOrEmpty(s.Title) ? 1 : 3;

            sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
            sb.Append("<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\">");
            sb.Append("<sheetViews><sheetView workbookViewId=\"0\">");
            if (s.Headers.Count > 0)
                sb.Append($"<pane ySplit=\"{headerRow}\" topLeftCell=\"A{headerRow + 1}\" activePane=\"bottomLeft\" state=\"frozen\"/>");
            sb.Append("</sheetView></sheetViews>");

            if (cols > 0)
            {
                sb.Append("<cols>");
                for (int c = 0; c < cols; c++)
                {
                    double w = c < s.ColumnWidths.Length && s.ColumnWidths[c] > 0 ? s.ColumnWidths[c] : AutoWidth(s, c);
                    sb.Append($"<col min=\"{c + 1}\" max=\"{c + 1}\" width=\"{F(w)}\" customWidth=\"1\"/>");
                }
                sb.Append("</cols>");
            }

            sb.Append("<sheetData>");
            int r = 1;
            if (!string.IsNullOrEmpty(s.Title))
            {
                sb.Append($"<row r=\"{r}\">").Append(CellXml(0, r, s.Title, STitle)).Append("</row>");
                r = headerRow;
            }
            if (s.Headers.Count > 0)
            {
                sb.Append($"<row r=\"{r}\">");
                for (int c = 0; c < s.Headers.Count; c++) sb.Append(CellXml(c, r, s.Headers[c], SHeader));
                sb.Append("</row>");
                r++;
            }
            foreach (var row in s.Rows)
            {
                sb.Append($"<row r=\"{r}\">");
                for (int c = 0; c < row.Length; c++) sb.Append(CellXml(c, r, row[c], IsNumber(row[c]) ? SNumber : SCell));
                sb.Append("</row>");
                r++;
            }
            if (s.FooterRows.Count > 0) r++;
            foreach (var row in s.FooterRows)
            {
                sb.Append($"<row r=\"{r}\">");
                for (int c = 0; c < row.Length; c++) sb.Append(CellXml(c, r, row[c], SFooter));
                sb.Append("</row>");
                r++;
            }
            sb.Append("</sheetData>");
            if (!string.IsNullOrEmpty(s.Title) && cols > 1)
                sb.Append($"<mergeCells count=\"1\"><mergeCell ref=\"A1:{ColName(cols - 1)}1\"/></mergeCells>");
            sb.Append("<pageMargins left=\"0.5\" right=\"0.5\" top=\"0.6\" bottom=\"0.6\" header=\"0.3\" footer=\"0.3\"/>");
            sb.Append("<pageSetup orientation=\"landscape\" paperSize=\"9\" fitToWidth=\"1\" fitToHeight=\"0\"/>");
            sb.Append("</worksheet>");
            return sb.ToString();
        }

        private static string CellXml(int col, int row, object? value, int style)
        {
            string refName = ColName(col) + row.ToString(CultureInfo.InvariantCulture);
            if (value == null) return $"<c r=\"{refName}\" s=\"{style}\"/>";
            if (IsNumber(value))
            {
                double d = Convert.ToDouble(value, CultureInfo.InvariantCulture);
                if (double.IsNaN(d) || double.IsInfinity(d)) return $"<c r=\"{refName}\" s=\"{style}\"/>";
                return $"<c r=\"{refName}\" s=\"{style}\"><v>{F(d)}</v></c>";
            }
            string text = Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty;
            return $"<c r=\"{refName}\" s=\"{style}\" t=\"inlineStr\"><is><t xml:space=\"preserve\">{Esc(text)}</t></is></c>";
        }

        private static bool IsNumber(object? v) =>
            v is double or float or int or long or decimal or short;

        private static double AutoWidth(XlsxSheet s, int c)
        {
            int len = c < s.Headers.Count ? s.Headers[c].Length : 6;
            foreach (var row in s.Rows.Take(500))
                if (c < row.Length && row[c] != null)
                    len = Math.Max(len, (IsNumber(row[c]) ? F(Convert.ToDouble(row[c], CultureInfo.InvariantCulture)) : row[c]!.ToString() ?? "").Length);
            return Math.Min(60, Math.Max(6, len * 1.15 + 2));
        }

        private static string ColName(int index)
        {
            var sb = new StringBuilder();
            index++;
            while (index > 0)
            {
                int m = (index - 1) % 26;
                sb.Insert(0, (char)('A' + m));
                index = (index - 1) / 26;
            }
            return sb.ToString();
        }

        private static string F(double d) => d.ToString("0.############", CultureInfo.InvariantCulture);

        private static string Esc(string s)
        {
            // Loại ký tự điều khiển không hợp lệ trong XML
            var clean = new string(s.Where(ch => ch == '\t' || ch == '\n' || ch == '\r' || ch >= 0x20).ToArray());
            return SecurityElement.Escape(clean) ?? string.Empty;
        }

        private static List<string> UniqueSheetNames(IEnumerable<string> names)
        {
            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var result = new List<string>();
            foreach (var raw in names)
            {
                string n = new string((raw ?? "Sheet").Where(ch => "[]:*?/\\".IndexOf(ch) < 0).ToArray()).Trim();
                if (n.Length == 0) n = "Sheet";
                if (n.Length > 31) n = n.Substring(0, 31);
                string candidate = n;
                int k = 2;
                while (!used.Add(candidate))
                {
                    string suffix = $" ({k++})";
                    candidate = (n.Length + suffix.Length > 31 ? n.Substring(0, 31 - suffix.Length) : n) + suffix;
                }
                result.Add(candidate);
            }
            return result;
        }

        private static string ContentTypes(int sheetCount)
        {
            var sb = new StringBuilder();
            sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
            sb.Append("<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">");
            sb.Append("<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>");
            sb.Append("<Default Extension=\"xml\" ContentType=\"application/xml\"/>");
            sb.Append("<Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/>");
            sb.Append("<Override PartName=\"/xl/styles.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml\"/>");
            for (int i = 1; i <= sheetCount; i++)
                sb.Append($"<Override PartName=\"/xl/worksheets/sheet{i}.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/>");
            sb.Append("</Types>");
            return sb.ToString();
        }

        private static string Workbook(List<string> names)
        {
            var sb = new StringBuilder();
            sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
            sb.Append("<workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"><sheets>");
            for (int i = 0; i < names.Count; i++)
                sb.Append($"<sheet name=\"{Esc(names[i])}\" sheetId=\"{i + 1}\" r:id=\"rId{i + 1}\"/>");
            sb.Append("</sheets></workbook>");
            return sb.ToString();
        }

        private static string WorkbookRels(int sheetCount)
        {
            var sb = new StringBuilder();
            sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
            sb.Append("<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">");
            for (int i = 1; i <= sheetCount; i++)
                sb.Append($"<Relationship Id=\"rId{i}\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet\" Target=\"worksheets/sheet{i}.xml\"/>");
            sb.Append($"<Relationship Id=\"rId{sheetCount + 1}\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles\" Target=\"styles.xml\"/>");
            sb.Append("</Relationships>");
            return sb.ToString();
        }

        private static string Styles() =>
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
            "<styleSheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\">" +
            "<numFmts count=\"1\"><numFmt numFmtId=\"164\" formatCode=\"#,##0.##\"/></numFmts>" +
            "<fonts count=\"3\">" +
            "<font><sz val=\"11\"/><name val=\"Calibri\"/></font>" +
            "<font><b/><sz val=\"11\"/><name val=\"Calibri\"/></font>" +
            "<font><b/><sz val=\"14\"/><name val=\"Calibri\"/></font>" +
            "</fonts>" +
            "<fills count=\"3\"><fill><patternFill patternType=\"none\"/></fill><fill><patternFill patternType=\"gray125\"/></fill>" +
            "<fill><patternFill patternType=\"solid\"><fgColor rgb=\"FFD9D9D9\"/><bgColor indexed=\"64\"/></patternFill></fill></fills>" +
            "<borders count=\"2\"><border><left/><right/><top/><bottom/><diagonal/></border>" +
            "<border><left style=\"thin\"/><right style=\"thin\"/><top style=\"thin\"/><bottom style=\"thin\"/><diagonal/></border></borders>" +
            "<cellStyleXfs count=\"1\"><xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\"/></cellStyleXfs>" +
            "<cellXfs count=\"6\">" +
            "<xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\"/>" +
            "<xf numFmtId=\"0\" fontId=\"1\" fillId=\"2\" borderId=\"1\" xfId=\"0\" applyFont=\"1\" applyFill=\"1\" applyBorder=\"1\" applyAlignment=\"1\"><alignment horizontal=\"center\" vertical=\"center\" wrapText=\"1\"/></xf>" +
            "<xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"1\" xfId=\"0\" applyBorder=\"1\"/>" +
            "<xf numFmtId=\"164\" fontId=\"0\" fillId=\"0\" borderId=\"1\" xfId=\"0\" applyNumberFormat=\"1\" applyBorder=\"1\"/>" +
            "<xf numFmtId=\"0\" fontId=\"2\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyFont=\"1\"/>" +
            "<xf numFmtId=\"164\" fontId=\"1\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyFont=\"1\" applyNumberFormat=\"1\"/>" +
            "</cellXfs>" +
            "<cellStyles count=\"1\"><cellStyle name=\"Normal\" xfId=\"0\" builtinId=\"0\"/></cellStyles>" +
            "</styleSheet>";

        private static void Add(ZipArchive zip, string name, string content)
        {
            var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
            using var w = new StreamWriter(entry.Open(), new UTF8Encoding(false));
            w.Write(content);
        }
    }
}
