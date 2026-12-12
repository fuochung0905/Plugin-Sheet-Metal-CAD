using AutoCAD.Shared.Localization;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace MechanicalToolkit.UI
{
    /// <summary>
    /// Vẽ hình xem trước 2D (Blueprint + Dim kích thước thực tế) ngay trên Dialog thông số
    /// theo các giá trị người dùng đang nhập/chọn.
    /// </summary>
    internal static class ComponentPreviewRenderer
    {
        private static readonly Brush GridBrush = CreateFrozenBrush(Color.FromRgb(25, 32, 44));
        private static readonly Brush PartStroke = CreateFrozenBrush(Color.FromRgb(78, 201, 176));
        private static readonly Brush PartFill = CreateFrozenBrush(Color.FromArgb(42, 78, 201, 176));
        private static readonly Brush SecondaryStroke = CreateFrozenBrush(Color.FromRgb(185, 198, 214));
        private static readonly Brush CenterBrush = CreateFrozenBrush(Color.FromRgb(224, 108, 117));
        private static readonly Brush DimBrush = CreateFrozenBrush(Color.FromRgb(229, 192, 123));
        private static readonly Brush AccentFill = CreateFrozenBrush(Color.FromArgb(55, 86, 156, 214));

        private static SolidColorBrush CreateFrozenBrush(Color color)
        {
            var b = new SolidColorBrush(color);
            b.Freeze();
            return b;
        }

        public static string Render(
            Canvas canvas,
            string cacheKey,
            IReadOnlyDictionary<string, string> values,
            IReadOnlyList<ParamFieldSpec> specs)
        {
            canvas.Children.Clear();
            double cw = canvas.Width > 0 ? canvas.Width : 360;
            double ch = canvas.Height > 0 ? canvas.Height : 320;
            DrawGrid(canvas, cw, ch);

            double Num(string key, double fallback)
            {
                if (values.TryGetValue(key, out var raw) &&
                    double.TryParse(raw.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) &&
                    v > 0)
                    return v;
                return fallback;
            }

            string Str(string key, string fallback = "") =>
                values.TryGetValue(key, out var raw) ? raw : fallback;

            bool Bool(string key, bool fallback = false) =>
                values.TryGetValue(key, out var raw) && bool.TryParse(raw, out bool b) ? b : fallback;

            switch (cacheKey.ToUpperInvariant())
            {
                case "CONVEYOR_ASSY":
                    DrawConveyor(canvas, cw, ch, Num("l", 2000), Num("w", 500), Num("h", 800),
                        (int)Math.Max(3, Num("rollers", 8)), Num("rDia", 60), Num("beltT", 6), Bool("includeFrame", false));
                    return $"L={Num("l", 2000):0.#} × W={Num("w", 500):0.#} × H={Num("h", 800):0.#} mm | {Math.Max(3, (int)Num("rollers", 8))} con lăn Ø{Num("rDia", 60):0.#}";

                case "FRAME_GEN":
                case "AI_FRAME":
                    DrawFrame(canvas, cw, ch, Num("l", 2000), Num("w", 800), Num("h", 850),
                        (int)Math.Max(0, Num("tiers", 0)), Bool("feet", true), Bool("top", false));
                    return $"Khung {Str("profile", "4040")} | L={Num("l", 2000):0.#} × W={Num("w", 800):0.#} × H={Num("h", 850):0.#} mm";

                case "STEEL_GEN":
                    DrawSteelSection(canvas, cw, ch, Str("shape", "HBeam"), Num("h", 200), Num("b", 200), Num("tw", 8), Num("tf", 12), Num("l", 1000));
                    return $"{Str("shape", "HBeam")} | H={Num("h", 200):0.#}, B={Num("b", 200):0.#}, tw={Num("tw", 8):0.#}, tf={Num("tf", 12):0.#} mm";

                case "SHAFT_GEN":
                    DrawShaft(canvas, cw, ch, Str("steps", "30x40,40x120,35x50,25x40"));
                    return $"Trục bậc: {Str("steps", "30x40,40x120,35x50,25x40")}";

                case "FLANGE_GEN":
                    DrawFlange(canvas, cw, ch, Num("od", 220), Num("id", 80), Num("pcd", 170), (int)Math.Max(3, Num("holes", 8)), Num("hdia", 14));
                    return $"OD={Num("od", 220):0.#} | ID={Num("id", 80):0.#} | PCD={Num("pcd", 170):0.#} | {(int)Num("holes", 8)}×Ø{Num("hdia", 14):0.#}";

                case "HOLE_GEN":
                    DrawHole(canvas, cw, ch, Num("dia", 12), Num("depth", 20), Str("type", "Through"));
                    return $"Lỗ Ø{Num("dia", 12):0.#} | Sâu={Num("depth", 20):0.#} mm";

                case "BOLT_GEN":
                    DrawBolt(canvas, cw, ch, Str("size", "M10"), Num("len", 40));
                    return $"Bu lông {Str("size", "M10")} × L={Num("len", 40):0.#} mm";

                case "BEARING_GEN":
                    DrawBearing(canvas, cw, ch, Str("kind", "Gối đỡ UCP"), Str("size", "205 (d=25)"));
                    return $"{Str("kind", "Gối đỡ UCP")} | {Str("size", "205 (d=25)")}";

                case "PULLEY_GEN":
                case "SPROCKET_GEN":
                case "GEAR_GEN":
                case "COUPLING_GEN":
                    DrawWheelPair(canvas, cw, ch, Num("d1", Num("d", 100)), Num("d2", Num("od", 150)), Num("c", Num("w", 30)), cacheKey);
                    break;

                case "MOTOR_GEN":
                case "GEARBOX_GEN":
                    DrawMotorOrGearbox(canvas, cw, ch, cacheKey, Num("bodyLen", 210), Num("shaftDia", 24), Num("ratio", 20));
                    break;

                case "SENSOR_GEN":
                case "CONTROLBOX_GEN":
                    DrawControlOrSensor(canvas, cw, ch, cacheKey, Str("kind", "Tiệm cận M18"), (int)Num("btns", 3), Num("w", 160), Num("h", 70));
                    break;

                case "PART_ARRAY":
                    DrawArray(canvas, cw, ch, Str("arrayMode", "Mảng tròn"), (int)Num("count", 4), Num("totalAngle", 360),
                        (int)Num("cols", 2), (int)Num("rows", 1), Num("colSpacing", 100), Num("rowSpacing", 100));
                    break;

                case "MF_NHOM_PROFILE":
                    DrawAluProfile2D(canvas, cw, ch, Str("size", "4040"), Num("l", 1000));
                    break;

                case "MF_THEP_HOP":
                    DrawSteelSection(canvas, cw, ch, "Box", Num("h", 40), Num("w", 40), Num("t", 2), Num("t", 2), Num("l", 1000));
                    break;

                case "MF_THEP_TAM":
                case "MF_BAN_MA":
                case "GUSSET_PLATE":
                    DrawPlate2D(canvas, cw, ch, cacheKey, Num("l", Num("w", 200)), Num("w", Num("h", 150)), Num("t", 10));
                    break;

                case "MF_KE_GOC_NHOM":
                    double keSize = ParseLeadingNum(Str("size", "40x40"), 40);
                    DrawCornerBracket2D(canvas, cw, ch, keSize, Num("t", 4));
                    return $"Ke góc {Str("size", "40x40")}";

                case "MF_CHAN_MAY":
                case "MF_BANH_XE":
                    DrawFootOrCaster2D(canvas, cw, ch, cacheKey, Num("d", 60), Num("h", 100));
                    break;

                case "PIPE_GEN":
                case "ELBOW_GEN":
                    DrawPipeOrElbow2D(canvas, cw, ch, cacheKey, Str("dn", "DN50"), Num("l", 1000), Num("angle", 90));
                    break;

                case "CYLINDER_GEN":
                    DrawCylinder2D(canvas, cw, ch, Num("bore", 32), Num("stroke", 100));
                    break;

                case "RAIL_GEN":
                case "BALLSCREW_GEN":
                    DrawLinear2D(canvas, cw, ch, cacheKey, Num("l", 600), Num("d", 16), Num("lead", 5));
                    break;

                case "KEY_GEN":
                case "CIRCLIP_GEN":
                    DrawKeyOrCirclip2D(canvas, cw, ch, cacheKey, Num("d", 25), Num("l", 40));
                    break;

                case "MF_RANH_T_NUT":
                    string tnutBolt = Str("bolt", "M8");
                    DrawTNut2D(canvas, cw, ch, tnutBolt);
                    return $"T-Nut rãnh nhôm + Bu lông {tnutBolt}";

                case "MF_NAP_BIT_NHOM":
                    DrawEndCap2D(canvas, cw, ch, Str("size", "4040"));
                    return $"Nắp bịt nhựa/nhôm {Str("size", "4040")}";

                case "MF_GIA_DO":
                    DrawSupportArm2D(canvas, cw, ch, Num("l", 150), Num("h", 120), Num("t", 6));
                    break;

                case "MF_CAT_VAT_45":
                    DrawMiter452D(canvas, cw, ch, Num("size", 40), Num("l", 500));
                    break;

                case "MF_HAN_KHUNG":
                    DrawWeldJoint2D(canvas, cw, ch, Num("leg", 5));
                    break;

                case "MF_TAM_CHE":
                case "MF_KINH_CHE":
                case "MF_LUOI_BAO_VE":
                    DrawGuardPanel2D(canvas, cw, ch, cacheKey, Num("w", 800), Num("h", 600), Num("t", 3));
                    break;

                case "MF_BAN_LE_KHOA":
                    DrawHinge2D(canvas, cw, ch, Num("w", 50), Num("h", 50));
                    break;

                case "GRID_FOOT_BOLT":
                    DrawGridFootBolt2D(canvas, cw, ch, Num("plate", 120), Str("bolt", "M12"));
                    break;

                case "CONNECT_MEMBERS":
                    DrawConnectMembers2D(canvas, cw, ch, Num("z", 150));
                    break;

                case "VALVE_GEN":
                    DrawValve2D(canvas, cw, ch, Str("kind", "5/2"));
                    break;

                case "FRL_GEN":
                    DrawFrl2D(canvas, cw, ch, Str("port", "G1/4"));
                    break;

                case "CALC_MOTOR":
                    DrawCalcMotor2D(canvas, cw, ch, Str("driveType", "Băng tải"), Num("load", 100), Num("pulley", 100), Num("convSpeed", 0.3), Num("diameter", 20), Num("length", 800), Num("tableDiameter", 500));
                    break;

                case "AXIS_GRID":
                    DrawAxisGrid2D(canvas, cw, ch, Str("xSpans", "1000,1000"), Str("ySpans", "600"));
                    break;

                case "PIPE_ROUTE":
                    DrawPipeRoute2D(canvas, cw, ch, Str("dn", "DN50"));
                    break;

                case "PART_REPLACE_FRAME":
                    DrawFrame(canvas, cw, ch, 2000, 800, 850, 0, true, false);
                    break;

                case "PART_REPLACE_BOLT":
                case "CALC_BOLT":
                    DrawBolt(canvas, cw, ch, Str("size", "M10"), Num("len", 40));
                    break;

                case "CALC_BEARING":
                    DrawBearing(canvas, cw, ch, "Vòng bi 6200", Str("size", "6205 (d=25)"));
                    break;

                case "CALC_CYLINDER":
                    DrawCylinder2D(canvas, cw, ch, Num("bore", 32), Num("stroke", 100));
                    break;

                case "CALC_SHAFT":
                    DrawShaft(canvas, cw, ch, "30x40,40x120,30x40");
                    break;

                case "CALC_WELD":
                    DrawWeldJoint2D(canvas, cw, ch, Num("leg", 5));
                    break;

                case "BEAM_CHECK":
                    DrawBeamCheck2D(canvas, cw, ch, Num("span", 1500), Num("load", 500));
                    break;

                case "GUARD_CHECK":
                    DrawGuardPanel2D(canvas, cw, ch, "MF_LUOI_BAO_VE", Num("gap", 10), Num("dist", 120), 2);
                    break;

                case "FIT_ASSIGN":
                case "TOL_FIT_CHECK":
                    DrawIsoFit2D(canvas, cw, ch, Num("dia", 25), Str("fit", "H7/g6"));
                    break;

                case "TITLE_BLOCK":
                    DrawTitleBlock2D(canvas, cw, ch, Str("paper", "A3"));
                    break;

                case "FLAT_DIM":
                    DrawPlate2D(canvas, cw, ch, "MF_BAN_MA", 300, 180, 3);
                    break;

                case "CUT_OPTIMIZE":
                    DrawCutOptimize2D(canvas, cw, ch, Num("stockLen", 6000));
                    break;

                case "MACHINE_BOM":
                case "BOM_COMPARE":
                case "PART_NUMBER":
                case "REV_ADD":
                    DrawTablePreview2D(canvas, cw, ch, cacheKey);
                    break;

                case "CLASH_CHECK":
                case "MASS_CALC":
                    DrawCgCheck2D(canvas, cw, ch, cacheKey);
                    break;

                case "PART_LIBRARY":
                case "PART_LIBRARY_ITEM":
                case "PART_TAG_VENDOR":
                    DrawVendorBadge2D(canvas, cw, ch, Str("item", Str("category", "Thư viện chuẩn")));
                    break;

                default:
                    DrawGenericSpecBox(canvas, cw, ch, values, specs);
                    break;
            }

            return BuildSummaryText(values, specs);
        }

        private static string BuildSummaryText(IReadOnlyDictionary<string, string> values, IReadOnlyList<ParamFieldSpec> specs)
        {
            var items = new List<string>();
            foreach (var s in specs)
            {
                if (s.Kind != ParamFieldKind.Number) continue;
                if (values.TryGetValue(s.Key, out var v) && !string.IsNullOrWhiteSpace(v))
                    items.Add($"{s.Key.ToUpperInvariant()}={v}{s.Unit}");
                if (items.Count >= 5) break;
            }
            return string.Join(" | ", items);
        }

        private static void DrawGrid(Canvas c, double w, double h)
        {
            const double step = 24;
            for (double x = step; x < w; x += step)
                c.Children.Add(new Line { X1 = x, Y1 = 0, X2 = x, Y2 = h, Stroke = GridBrush, StrokeThickness = 1 });
            for (double y = step; y < h; y += step)
                c.Children.Add(new Line { X1 = 0, Y1 = y, X2 = w, Y2 = y, Stroke = GridBrush, StrokeThickness = 1 });
        }

        private static void DrawConveyor(Canvas c, double cw, double ch, double L, double W, double H, int rollers, double rDia, double beltT, bool includeFrame)
        {
            double drawW = cw - 90;
            double left = 45;
            double topY = includeFrame ? 88 : 115;
            double beltH = Math.Clamp(beltT * 1.1, 6, 12);
            double rPx = Math.Clamp(rDia * 0.25, 10, 22);

            // Belt top bar
            var belt = new Rectangle { Width = drawW, Height = beltH, Fill = AccentFill, Stroke = PartStroke, StrokeThickness = 1.5 };
            Canvas.SetLeft(belt, left);
            Canvas.SetTop(belt, topY);
            c.Children.Add(belt);

            // Rollers
            int shown = Math.Min(rollers, 12);
            double rY = topY + beltH + rPx * 0.5;
            for (int i = 0; i < shown; i++)
            {
                double cx = left + rPx * 0.5 + (drawW - rPx) * i / Math.Max(1, shown - 1);
                var el = new Ellipse { Width = rPx, Height = rPx, Fill = PartFill, Stroke = SecondaryStroke, StrokeThickness = 1.2 };
                Canvas.SetLeft(el, cx - rPx * 0.5);
                Canvas.SetTop(el, rY - rPx * 0.5);
                c.Children.Add(el);
            }

            // Frame legs + motor
            double bottomY = topY + beltH + rPx + (includeFrame ? 85 : 22);
            if (includeFrame)
            {
                var sideBeam = new Rectangle { Width = drawW, Height = 12, Fill = PartFill, Stroke = PartStroke, StrokeThickness = 1.3 };
                Canvas.SetLeft(sideBeam, left);
                Canvas.SetTop(sideBeam, rY + rPx * 0.5);
                c.Children.Add(sideBeam);

                foreach (double lx in new[] { left + 10, left + drawW - 22 })
                {
                    var leg = new Rectangle { Width = 12, Height = bottomY - (rY + rPx * 0.5), Fill = PartFill, Stroke = PartStroke, StrokeThickness = 1.2 };
                    Canvas.SetLeft(leg, lx);
                    Canvas.SetTop(leg, rY + rPx * 0.5);
                    c.Children.Add(leg);
                }
            }

            // Motor box on left
            var motor = new Rectangle { Width = 38, Height = 24, Fill = AccentFill, Stroke = SecondaryStroke, StrokeThickness = 1.2, RadiusX = 3, RadiusY = 3 };
            Canvas.SetLeft(motor, left + 26);
            Canvas.SetTop(motor, rY + rPx * 0.5 + 18);
            c.Children.Add(motor);

            // Dims
            DrawHDim(c, left, left + drawW, topY - 26, $"L = {L:0.#}");
            DrawVDim(c, left + drawW + 24, topY, bottomY, includeFrame ? $"H = {H:0.#}" : $"W = {W:0.#}");
            DrawLeaderDim(c, left + drawW * 0.5, rY, left + drawW * 0.5 + 42, rY + 34, $"{rollers}×Ø{rDia:0.#}");
        }

        private static void DrawFrame(Canvas c, double cw, double ch, double L, double W, double H, int tiers, bool feet, bool top)
        {
            double maxDim = Math.Max(L, H);
            double scale = Math.Min((cw - 110) / Math.Max(1, L), (ch - 100) / Math.Max(1, H));
            double fw = Math.Max(90, L * scale);
            double fh = Math.Max(70, H * scale);
            double left = (cw - fw) * 0.5 - 10;
            double topY = (ch - fh) * 0.5;
            double bar = 10;

            if (top)
            {
                var plate = new Rectangle { Width = fw + 8, Height = 6, Fill = AccentFill, Stroke = PartStroke, StrokeThickness = 1.2 };
                Canvas.SetLeft(plate, left - 4);
                Canvas.SetTop(plate, topY - 6);
                c.Children.Add(plate);
            }

            // Top & bottom beams
            AddBox(c, left, topY, fw, bar);
            AddBox(c, left, topY + fh - 26, fw, bar);
            // Left & right posts
            AddBox(c, left, topY, bar, fh - (feet ? 14 : 0));
            AddBox(c, left + fw - bar, topY, bar, fh - (feet ? 14 : 0));

            for (int t = 1; t <= Math.Min(tiers, 4); t++)
            {
                double ty = topY + (fh - 36) * t / (tiers + 1);
                AddBox(c, left + bar, ty, fw - 2 * bar, 7);
            }

            if (feet)
            {
                AddBox(c, left - 2, topY + fh - 10, 14, 10, AccentFill);
                AddBox(c, left + fw - bar - 2, topY + fh - 10, 14, 10, AccentFill);
            }

            DrawHDim(c, left, left + fw, topY - 22, $"L = {L:0.#}");
            DrawVDim(c, left + fw + 22, topY, topY + fh, $"H = {H:0.#}");
            DrawLeaderDim(c, left + fw * 0.5, topY + fh - 21, left + fw * 0.5 + 30, topY + fh + 16, $"W = {W:0.#}");
        }

        private static void DrawSteelSection(Canvas c, double cw, double ch, string shape, double H, double B, double tw, double tf, double L)
        {
            double scale = Math.Min(150 / Math.Max(1, H), 150 / Math.Max(1, B));
            double ph = Math.Max(50, H * scale);
            double pb = Math.Max(40, B * scale);
            double ptw = Math.Clamp(tw * scale, 5, pb * 0.35);
            double ptf = Math.Clamp(tf * scale, 6, ph * 0.25);
            double x0 = (cw - pb) * 0.5;
            double y0 = (ch - ph) * 0.5;

            if (shape.StartsWith("U"))
            {
                AddBox(c, x0, y0, pb, ptf);
                AddBox(c, x0, y0 + ph - ptf, pb, ptf);
                AddBox(c, x0, y0, ptw, ph);
            }
            else if (shape.StartsWith("L"))
            {
                AddBox(c, x0, y0, ptw, ph);
                AddBox(c, x0, y0 + ph - ptf, pb, ptf);
            }
            else if (shape.StartsWith("Box"))
            {
                var outer = new Rectangle { Width = pb, Height = ph, Fill = PartFill, Stroke = PartStroke, StrokeThickness = 1.6 };
                Canvas.SetLeft(outer, x0);
                Canvas.SetTop(outer, y0);
                c.Children.Add(outer);
                var inner = new Rectangle { Width = Math.Max(10, pb - 2 * ptw), Height = Math.Max(10, ph - 2 * ptf), Fill = CreateFrozenBrush(Color.FromRgb(13, 17, 23)), Stroke = PartStroke, StrokeThickness = 1.2 };
                Canvas.SetLeft(inner, x0 + ptw);
                Canvas.SetTop(inner, y0 + ptf);
                c.Children.Add(inner);
            }
            else
            {
                // HBeam / IBeam
                AddBox(c, x0, y0, pb, ptf);
                AddBox(c, x0, y0 + ph - ptf, pb, ptf);
                AddBox(c, x0 + (pb - ptw) * 0.5, y0 + ptf, ptw, ph - 2 * ptf);
            }

            DrawVDim(c, x0 - 20, y0, y0 + ph, $"H={H:0.#}", textOnLeft: true);
            DrawHDim(c, x0, x0 + pb, y0 - 22, $"B={B:0.#}");
            DrawLeaderDim(c, x0 + pb * 0.5, y0 + ph * 0.5, x0 + pb + 28, y0 + ph * 0.5 - 12, $"tw={tw:0.#}");
            DrawLeaderDim(c, x0 + pb - 6, y0 + ptf * 0.5, x0 + pb + 28, y0 + 18, $"tf={tf:0.#}");
        }

        private static void DrawShaft(Canvas c, double cw, double ch, string stepsRaw)
        {
            var segs = new List<(double D, double L)>();
            foreach (var part in stepsRaw.Split(',', StringSplitOptions.RemoveEmptyEntries))
            {
                var kv = part.Trim().Split('x', 'X', '*');
                if (kv.Length == 2 &&
                    double.TryParse(kv[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double d) &&
                    double.TryParse(kv[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double l) && d > 0 && l > 0)
                    segs.Add((d, l));
            }
            if (segs.Count == 0) segs.AddRange(new[] { (30.0, 40.0), (40.0, 120.0), (35.0, 50.0) });

            double totalL = segs.Sum(s => s.L);
            double maxD = segs.Max(s => s.D);
            double scaleX = (cw - 80) / Math.Max(1, totalL);
            double scaleY = 120 / Math.Max(1, maxD);
            double cx = 40;
            double cy = ch * 0.5;

            c.Children.Add(new Line { X1 = 20, Y1 = cy, X2 = cw - 20, Y2 = cy, Stroke = CenterBrush, StrokeThickness = 1, StrokeDashArray = new DoubleCollection { 6, 3 } });

            foreach (var (d, l) in segs)
            {
                double w = Math.Max(16, l * scaleX);
                double h = Math.Max(18, d * scaleY);
                AddBox(c, cx, cy - h * 0.5, w, h);
                DrawHDim(c, cx, cx + w, cy + h * 0.5 + 22, $"{l:0.#}");
                DrawText(c, cx + w * 0.5, cy - h * 0.5 - 14, $"Ø{d:0.#}", DimBrush);
                cx += w;
            }
        }

        private static void DrawFlange(Canvas c, double cw, double ch, double od, double id, double pcd, int holes, double hdia)
        {
            double scale = 180 / Math.Max(1, od);
            double rOd = Math.Max(40, od * scale * 0.5);
            double rId = Math.Clamp(id * scale * 0.5, 10, rOd - 12);
            double rPcd = Math.Clamp(pcd * scale * 0.5, rId + 6, rOd - 6);
            double cx = cw * 0.5;
            double cy = ch * 0.5;

            AddCircle(c, cx, cy, rOd, PartFill, PartStroke, 1.6);
            AddCircle(c, cx, cy, rId, CreateFrozenBrush(Color.FromRgb(13, 17, 23)), PartStroke, 1.4);
            var pcdCircle = new Ellipse { Width = rPcd * 2, Height = rPcd * 2, Stroke = CenterBrush, StrokeThickness = 1, StrokeDashArray = new DoubleCollection { 5, 3 } };
            Canvas.SetLeft(pcdCircle, cx - rPcd);
            Canvas.SetTop(pcdCircle, cy - rPcd);
            c.Children.Add(pcdCircle);

            double rHole = Math.Clamp(hdia * scale * 0.5, 3, 10);
            for (int i = 0; i < Math.Min(holes, 24); i++)
            {
                double a = 2 * Math.PI * i / holes;
                AddCircle(c, cx + rPcd * Math.Cos(a), cy + rPcd * Math.Sin(a), rHole, AccentFill, SecondaryStroke, 1.1);
            }

            DrawHDim(c, cx - rOd, cx + rOd, cy - rOd - 20, $"OD = {od:0.#}");
            DrawHDim(c, cx - rPcd, cx + rPcd, cy + rOd + 22, $"PCD = {pcd:0.#}");
            DrawLeaderDim(c, cx + rId * 0.7, cy - rId * 0.7, cx + rOd + 30, cy - rOd + 14, $"ID={id:0.#}");
        }

        private static void DrawHole(Canvas c, double cw, double ch, double dia, double depth, string type)
        {
            double cx = cw * 0.5;
            double cy = ch * 0.5;
            AddBox(c, 50, cy - 50, cw - 100, 100, AccentFill);
            double r = Math.Clamp(dia * 2.2, 16, 48);
            AddBox(c, cx - r, cy - 50, r * 2, type.Contains("Through") ? 100 : Math.Clamp(depth * 2.2, 30, 80), CreateFrozenBrush(Color.FromRgb(13, 17, 23)));
            c.Children.Add(new Line { X1 = cx, Y1 = cy - 68, X2 = cx, Y2 = cy + 68, Stroke = CenterBrush, StrokeThickness = 1, StrokeDashArray = new DoubleCollection { 6, 3 } });
            DrawHDim(c, cx - r, cx + r, cy - 68, $"Ø{dia:0.#}");
            if (!type.Contains("Through")) DrawVDim(c, cx + r + 24, cy - 50, cy - 50 + Math.Clamp(depth * 2.2, 30, 80), $"Sâu={depth:0.#}");
        }

        private static void DrawBolt(Canvas c, double cw, double ch, string size, double len)
        {
            double cx = cw * 0.5 + 16;
            double cy = ch * 0.5;
            double d = 18;
            double l = Math.Clamp(len * 2.4, 65, 150);
            double x0 = cx - l * 0.5 - 12;
            AddBox(c, x0, cy - 20, 20, 40, AccentFill); // Head
            AddBox(c, x0 + 20, cy - d * 0.5, l, d);      // Shank
            AddBox(c, x0 + 20 + l - 26, cy - 18, 16, 36, AccentFill); // Nut
            c.Children.Add(new Line { X1 = x0 - 12, Y1 = cy, X2 = x0 + 20 + l + 16, Y2 = cy, Stroke = CenterBrush, StrokeThickness = 1, StrokeDashArray = new DoubleCollection { 6, 3 } });
            string lenLabel = len > 0 ? $"L = {len:0.#}" : "L = Tự động";
            DrawHDim(c, x0 + 20, x0 + 20 + l, cy + 44, lenLabel);
            string sizeLabel = size.Contains("Tự động") ? "Auto" : size;
            DrawVDim(c, x0 - 18, cy - 20, cy + 20, sizeLabel, textOnLeft: true);
        }

        private static void DrawBearing(Canvas c, double cw, double ch, string kind, string size)
        {
            double cx = cw * 0.5;
            double cy = ch * 0.5;
            if (kind.StartsWith("Gối"))
            {
                AddCircle(c, cx, cy - 10, 48, PartFill, PartStroke, 1.5);
                AddBox(c, cx - 85, cy + 22, 170, 22, AccentFill);
                AddCircle(c, cx, cy - 10, 22, CreateFrozenBrush(Color.FromRgb(13, 17, 23)), PartStroke, 1.4);
                AddCircle(c, cx - 60, cy + 33, 5, CreateFrozenBrush(Color.FromRgb(13, 17, 23)), DimBrush, 1.2);
                AddCircle(c, cx + 60, cy + 33, 5, CreateFrozenBrush(Color.FromRgb(13, 17, 23)), DimBrush, 1.2);
            }
            else
            {
                AddCircle(c, cx, cy, 62, PartFill, PartStroke, 1.6);
                AddCircle(c, cx, cy, 46, AccentFill, SecondaryStroke, 1.1);
                AddCircle(c, cx, cy, 26, CreateFrozenBrush(Color.FromRgb(13, 17, 23)), PartStroke, 1.4);
            }
            DrawHDim(c, cx - 85, cx + 85, cy + 68, size);
        }

        private static void DrawWheelPair(Canvas c, double cw, double ch, double d1, double d2, double dist, string key)
        {
            double cy = ch * 0.5;
            if (key == "PULLEY_GEN")
            {
                double r1 = Math.Clamp(d1 * 0.25, 18, 42);
                double r2 = Math.Clamp(d2 * 0.25, 22, 56);
                double x1 = 95, x2 = cw - 95;
                AddCircle(c, x1, cy, r1, PartFill, PartStroke, 1.5);
                AddCircle(c, x2, cy, r2, PartFill, PartStroke, 1.5);
                c.Children.Add(new Line { X1 = x1, Y1 = cy - r1, X2 = x2, Y2 = cy - r2, Stroke = SecondaryStroke, StrokeThickness = 1.4 });
                c.Children.Add(new Line { X1 = x1, Y1 = cy + r1, X2 = x2, Y2 = cy + r2, Stroke = SecondaryStroke, StrokeThickness = 1.4 });
                DrawHDim(c, x1, x2, cy + Math.Max(r1, r2) + 26, $"C = {dist:0.#}");
                DrawText(c, x1, cy - r1 - 14, $"D1={d1:0.#}", DimBrush);
                DrawText(c, x2, cy - r2 - 14, $"D2={d2:0.#}", DimBrush);
            }
            else
            {
                double r = Math.Clamp(Math.Max(d1, d2) * 0.35, 36, 76);
                AddCircle(c, cw * 0.5, cy, r, PartFill, PartStroke, 1.6);
                AddCircle(c, cw * 0.5, cy, r * 0.32, CreateFrozenBrush(Color.FromRgb(13, 17, 23)), PartStroke, 1.4);
                DrawHDim(c, cw * 0.5 - r, cw * 0.5 + r, cy - r - 20, $"D = {Math.Max(d1, d2):0.#}");
            }
        }

        private static void DrawMotorOrGearbox(Canvas c, double cw, double ch, string key, double len, double shaftDia, double ratio)
        {
            double cx = cw * 0.5;
            double cy = ch * 0.5 + 6;
            if (key == "MOTOR_GEN")
            {
                AddBox(c, cx - 80, cy - 38, 120, 76, PartFill);
                AddBox(c, cx - 50, cy - 56, 42, 18, AccentFill); // Terminal box
                AddBox(c, cx + 40, cy - 10, 42, 20, AccentFill); // Shaft
                AddBox(c, cx - 65, cy + 38, 90, 12, AccentFill); // Feet
                DrawHDim(c, cx - 80, cx + 40, cy + 68, $"L = {len:0.#}");
                DrawVDim(c, cx + 96, cy - 10, cy + 10, $"Ø{shaftDia:0.#}");
            }
            else
            {
                AddBox(c, cx - 55, cy - 45, 110, 90, PartFill);
                AddCircle(c, cx + 20, cy, 18, AccentFill, PartStroke, 1.4);
                DrawHDim(c, cx - 55, cx + 55, cy + 66, $"Tỉ số i = {ratio:0.#}");
            }
        }

        private static void DrawControlOrSensor(Canvas c, double cw, double ch, string key, string kind, int btns, double w, double h)
        {
            double cx = cw * 0.5;
            double cy = ch * 0.5;
            if (key == "SENSOR_GEN")
            {
                AddBox(c, cx - 14, cy - 48, 28, 92, PartFill);
                AddBox(c, cx - 22, cy - 18, 44, 10, AccentFill); // Locknut 1
                AddBox(c, cx - 22, cy + 8, 44, 10, AccentFill);  // Locknut 2
                DrawText(c, cx, cy - 64, kind, DimBrush);
            }
            else
            {
                double bw = Math.Clamp(w, 120, 210);
                double bh = Math.Clamp(h, 64, 110);
                AddBox(c, cx - bw * 0.5, cy - bh * 0.5, bw, bh, PartFill);
                int n = Math.Clamp(btns, 1, 5);
                for (int i = 0; i < n; i++)
                {
                    double bx = cx - bw * 0.5 + bw * (i + 1) / (n + 1);
                    AddCircle(c, bx, cy, i == n - 1 && n >= 3 ? 14 : 10, AccentFill, SecondaryStroke, 1.3);
                }
                DrawHDim(c, cx - bw * 0.5, cx + bw * 0.5, cy + bh * 0.5 + 24, $"W = {w:0.#}");
            }
        }

        private static void DrawArray(Canvas c, double cw, double ch, string mode, int count, double totalAngle, int cols, int rows, double colSp, double rowSp)
        {
            double cx = cw * 0.5;
            double cy = ch * 0.5;
            if (mode.Contains("chữ nhật"))
            {
                int cc = Math.Clamp(cols, 1, 6);
                int rr = Math.Clamp(rows, 1, 5);
                double dx = 32, dy = 32;
                double x0 = cx - (cc - 1) * dx * 0.5;
                double y0 = cy - (rr - 1) * dy * 0.5;
                for (int r = 0; r < rr; r++)
                    for (int col = 0; col < cc; col++)
                        AddCircle(c, x0 + col * dx, y0 + r * dy, 9, PartFill, PartStroke, 1.3);
                if (cc > 1) DrawHDim(c, x0, x0 + dx, y0 + (rr - 1) * dy + 24, $"{colSp:0.#}");
                if (rr > 1) DrawVDim(c, x0 + (cc - 1) * dx + 24, y0, y0 + dy, $"{rowSp:0.#}");
            }
            else
            {
                double rad = 68;
                AddCircle(c, cx, cy, rad, Brushes.Transparent, CenterBrush, 1);
                int n = Math.Clamp(count, 2, 16);
                for (int i = 0; i < n; i++)
                {
                    double a = (totalAngle * Math.PI / 180.0) * i / (Math.Abs(totalAngle - 360) < 1 ? n : Math.Max(1, n - 1));
                    AddCircle(c, cx + rad * Math.Cos(a), cy + rad * Math.Sin(a), 8, PartFill, PartStroke, 1.3);
                }
                DrawHDim(c, cx - rad, cx + rad, cy + rad + 22, $"{count} vị trí / {totalAngle:0.#}°");
            }
        }

        private static void DrawAluProfile2D(Canvas c, double cw, double ch, string size, double len)
        {
            double s = 110;
            double x0 = (cw - s) * 0.5;
            double y0 = (ch - s) * 0.5;
            AddBox(c, x0, y0, s, s, PartFill);
            AddCircle(c, cw * 0.5, ch * 0.5, 14, CreateFrozenBrush(Color.FromRgb(13, 17, 23)), PartStroke, 1.3);
            double slot = 20;
            // 4 rãnh T-slot
            AddBox(c, cw * 0.5 - slot * 0.5, y0, slot, 16, CreateFrozenBrush(Color.FromRgb(13, 17, 23)));
            AddBox(c, cw * 0.5 - slot * 0.5, y0 + s - 16, slot, 16, CreateFrozenBrush(Color.FromRgb(13, 17, 23)));
            AddBox(c, x0, ch * 0.5 - slot * 0.5, 16, slot, CreateFrozenBrush(Color.FromRgb(13, 17, 23)));
            AddBox(c, x0 + s - 16, ch * 0.5 - slot * 0.5, 16, slot, CreateFrozenBrush(Color.FromRgb(13, 17, 23)));
            DrawHDim(c, x0, x0 + s, y0 - 20, size);
            DrawVDim(c, x0 + s + 20, y0, y0 + s, $"L={len:0.#}");
        }

        private static void DrawPlate2D(Canvas c, double cw, double ch, string key, double w, double h, double t)
        {
            double scale = Math.Min((cw - 110) / Math.Max(1, w), (ch - 100) / Math.Max(1, h));
            double pw = Math.Max(60, w * scale);
            double ph = Math.Max(50, h * scale);
            double x0 = (cw - pw) * 0.5 - 8;
            double y0 = (ch - ph) * 0.5;
            if (key == "GUSSET_PLATE")
            {
                var poly = new Polygon
                {
                    Points = new PointCollection { new(x0, y0), new(x0, y0 + ph), new(x0 + pw, y0 + ph) },
                    Fill = PartFill,
                    Stroke = PartStroke,
                    StrokeThickness = 1.6
                };
                c.Children.Add(poly);
            }
            else
            {
                AddBox(c, x0, y0, pw, ph, PartFill);
                if (key == "MF_BAN_MA")
                {
                    foreach (double hx in new[] { x0 + 14, x0 + pw - 14 })
                        foreach (double hy in new[] { y0 + 14, y0 + ph - 14 })
                            AddCircle(c, hx, hy, 5, CreateFrozenBrush(Color.FromRgb(13, 17, 23)), DimBrush, 1.2);
                }
            }
            DrawHDim(c, x0, x0 + pw, y0 + ph + 22, $"W={w:0.#}");
            DrawVDim(c, x0 + pw + 20, y0, y0 + ph, $"H={h:0.#}");
            DrawText(c, x0 + pw * 0.5, y0 - 18, $"t = {t:0.#} mm", DimBrush);
        }

        private static void DrawCornerBracket2D(Canvas c, double cw, double ch, double size, double t)
        {
            double s = 110;
            double x0 = (cw - s) * 0.5;
            double y0 = (ch - s) * 0.5;
            AddBox(c, x0, y0, 18, s, PartFill);
            AddBox(c, x0, y0 + s - 18, s, 18, PartFill);
            c.Children.Add(new Line { X1 = x0 + 18, Y1 = y0 + 14, X2 = x0 + s - 14, Y2 = y0 + s - 18, Stroke = SecondaryStroke, StrokeThickness = 1.4 });
            DrawHDim(c, x0, x0 + s, y0 + s + 22, $"{size:0.#}");
            DrawVDim(c, x0 - 20, y0, y0 + s, $"{size:0.#}");
            DrawText(c, cw * 0.5 + 24, ch * 0.5 - 24, $"t={t:0.#}", DimBrush);
        }

        private static void DrawFootOrCaster2D(Canvas c, double cw, double ch, string key, double d, double h)
        {
            double cx = cw * 0.5;
            double cy = ch * 0.5;
            if (key == "MF_BANH_XE")
            {
                AddBox(c, cx - 34, cy - 56, 68, 12, AccentFill);
                AddCircle(c, cx, cy + 16, 40, PartFill, PartStroke, 1.6);
                AddCircle(c, cx, cy + 16, 12, AccentFill, SecondaryStroke, 1.2);
                DrawVDim(c, cx + 52, cy - 56, cy + 56, $"H={h:0.#}");
                DrawHDim(c, cx - 40, cx + 40, cy + 74, $"Ø{d:0.#}");
            }
            else
            {
                AddBox(c, cx - 8, cy - 56, 16, 86, PartFill);
                AddBox(c, cx - 36, cy + 30, 72, 16, AccentFill);
                DrawVDim(c, cx + 48, cy - 56, cy + 46, $"H={h:0.#}");
                DrawHDim(c, cx - 36, cx + 36, cy + 66, $"Ø{d:0.#}");
            }
        }

        private static void DrawPipeOrElbow2D(Canvas c, double cw, double ch, string key, string dn, double len, double angle)
        {
            double cy = ch * 0.5;
            if (key == "ELBOW_GEN")
            {
                double cx = cw * 0.5 - 20;
                var arc = new Path
                {
                    Stroke = PartStroke,
                    StrokeThickness = 18,
                    Data = Geometry.Parse($"M {cx},{cy + 50} A 70,70 0 0 1 {cx + 70},{cy - 20}")
                };
                c.Children.Add(arc);
                DrawText(c, cx + 35, cy - 50, $"{dn} | {angle:0.#}°", DimBrush);
            }
            else
            {
                AddBox(c, 50, cy - 26, cw - 100, 52, PartFill);
                c.Children.Add(new Line { X1 = 35, Y1 = cy, X2 = cw - 35, Y2 = cy, Stroke = CenterBrush, StrokeThickness = 1, StrokeDashArray = new DoubleCollection { 6, 3 } });
                DrawHDim(c, 50, cw - 50, cy + 46, $"L = {len:0.#}");
                DrawVDim(c, 34, cy - 26, cy + 26, dn, textOnLeft: true);
            }
        }

        private static void DrawCylinder2D(Canvas c, double cw, double ch, double bore, double stroke)
        {
            double cy = ch * 0.5;
            double bodyW = 110;
            double rodW = Math.Clamp(stroke * 0.6, 30, 100);
            double x0 = (cw - bodyW - rodW) * 0.5;
            AddBox(c, x0, cy - 26, bodyW, 52, PartFill);
            AddBox(c, x0 + bodyW, cy - 8, rodW, 16, AccentFill);
            c.Children.Add(new Line { X1 = x0 - 15, Y1 = cy, X2 = x0 + bodyW + rodW + 15, Y2 = cy, Stroke = CenterBrush, StrokeThickness = 1, StrokeDashArray = new DoubleCollection { 6, 3 } });
            DrawHDim(c, x0 + bodyW, x0 + bodyW + rodW, cy + 36, $"Hành trình={stroke:0.#}");
            DrawVDim(c, x0 - 16, cy - 26, cy + 26, $"Ø{bore:0.#}", textOnLeft: true);
        }

        private static void DrawLinear2D(Canvas c, double cw, double ch, string key, double len, double d, double lead)
        {
            double cy = ch * 0.5;
            AddBox(c, 45, cy - 10, cw - 90, 20, PartFill);
            AddBox(c, cw * 0.5 - 28, cy - 26, 56, 52, AccentFill);
            c.Children.Add(new Line { X1 = 30, Y1 = cy, X2 = cw - 30, Y2 = cy, Stroke = CenterBrush, StrokeThickness = 1, StrokeDashArray = new DoubleCollection { 6, 3 } });
            DrawHDim(c, 45, cw - 45, cy + 48, $"L = {len:0.#}");
            if (key == "BALLSCREW_GEN") DrawText(c, cw * 0.5, cy - 48, $"Ø{d:0.#} × bước {lead:0.#}", DimBrush);
        }

        private static void DrawKeyOrCirclip2D(Canvas c, double cw, double ch, string key, double d, double len)
        {
            double cx = cw * 0.5;
            double cy = ch * 0.5;
            if (key == "CIRCLIP_GEN")
            {
                AddCircle(c, cx, cy, 62, PartFill, PartStroke, 2.0);
                AddCircle(c, cx, cy, 42, CreateFrozenBrush(Color.FromRgb(13, 17, 23)), PartStroke, 1.4);
                DrawHDim(c, cx - 62, cx + 62, cy + 82, $"Trục/Lỗ Ø{d:0.#}");
            }
            else
            {
                AddBox(c, cx - 65, cy - 18, 130, 36, PartFill);
                DrawHDim(c, cx - 65, cx + 65, cy + 38, $"L = {len:0.#}");
                DrawText(c, cx, cy - 38, $"Trục Ø{d:0.#}", DimBrush);
            }
        }

        private static void DrawCalcMotor2D(Canvas c, double cw, double ch, string driveType, double load, double pulley, double speed, double dia, double len, double tableDia)
        {
            if (driveType.Contains("Vít me"))
                DrawLinear2D(c, cw, ch, "BALLSCREW_GEN", len, dia, 10);
            else if (driveType.Contains("Bàn xoay"))
                DrawFlange(c, cw, ch, tableDia, 40, tableDia * 0.7, 6, 12);
            else
                DrawConveyor(c, cw, ch, 2000, 500, 800, 6, pulley, 6, false);
        }

        private static void DrawTNut2D(Canvas c, double cw, double ch, string thread)
        {
            double cx = cw * 0.5;
            double cy = ch * 0.5 + 16;
            // Thân T-Nut (mặt cắt chữ T ngược)
            AddBox(c, cx - 56, cy - 10, 112, 22, PartFill); // Đế rộng
            AddBox(c, cx - 26, cy - 32, 52, 22, PartFill);  // Cổ vào rãnh
            // Bu lông lục giác chìm cắm từ trên xuống
            AddBox(c, cx - 14, cy - 78, 28, 18, AccentFill); // Đầu trụ
            AddBox(c, cx - 9, cy - 60, 18, 56, AccentFill);  // Thân ren
            c.Children.Add(new Line { X1 = cx, Y1 = cy - 92, X2 = cx, Y2 = cy + 26, Stroke = CenterBrush, StrokeThickness = 1, StrokeDashArray = new DoubleCollection { 6, 3 } });
            DrawHDim(c, cx - 56, cx + 56, cy + 32, $"T-Nut {thread}");
            DrawVDim(c, cx + 68, cy - 32, cy + 12, "Rãnh 8/10");
            DrawLeaderDim(c, cx + 14, cy - 69, cx + 48, cy - 76, $"Bu lông {thread}");
        }

        private static void DrawEndCap2D(Canvas c, double cw, double ch, string size)
        {
            double w = size.Contains("4080") ? 140 : 100;
            double h = 100;
            double x0 = (cw - w) * 0.5;
            double y0 = (ch - h) * 0.5;
            AddBox(c, x0, y0, w, h, PartFill);
            AddCircle(c, cw * 0.5, ch * 0.5, 16, AccentFill, PartStroke, 1.4);
            DrawHDim(c, x0, x0 + w, y0 - 20, size);
            DrawText(c, cw * 0.5, y0 + h + 14, "Chốt định vị tâm", DimBrush);
        }

        private static void DrawSupportArm2D(Canvas c, double cw, double ch, double l, double h, double t)
        {
            double x0 = cw * 0.5 - 65;
            double y0 = ch * 0.5 - 55;
            AddBox(c, x0, y0, 16, 110, PartFill);
            AddBox(c, x0, y0, 130, 16, PartFill);
            var rib = new Polygon
            {
                Points = new PointCollection { new(x0 + 16, y0 + 16), new(x0 + 95, y0 + 16), new(x0 + 16, y0 + 90) },
                Fill = AccentFill,
                Stroke = SecondaryStroke,
                StrokeThickness = 1.2
            };
            c.Children.Add(rib);
            DrawHDim(c, x0, x0 + 130, y0 - 20, $"L = {l:0.#}");
            DrawVDim(c, x0 - 18, y0, y0 + 110, $"H = {h:0.#}", textOnLeft: true);
            DrawText(c, x0 + 68, y0 + 52, $"t={t:0.#}", DimBrush);
        }

        private static void DrawMiter452D(Canvas c, double cw, double ch, double size, double len)
        {
            double x0 = 60, y0 = ch * 0.5 - 22, w = cw - 120, h = 44;
            var poly = new Polygon
            {
                Points = new PointCollection { new(x0, y0), new(x0 + w, y0), new(x0 + w - h, y0 + h), new(x0 + h, y0 + h) },
                Fill = PartFill,
                Stroke = PartStroke,
                StrokeThickness = 1.6
            };
            c.Children.Add(poly);
            DrawHDim(c, x0, x0 + w, y0 - 20, $"L = {len:0.#}");
            DrawText(c, x0 + w - 26, y0 + h + 12, "45°", DimBrush);
            DrawVDim(c, x0 - 18, y0, y0 + h, $"{size:0.#}", textOnLeft: true);
        }

        private static void DrawWeldJoint2D(Canvas c, double cw, double ch, double leg)
        {
            double cx = cw * 0.5 - 20, cy = ch * 0.5 + 25;
            AddBox(c, cx - 18, cy - 90, 26, 90, PartFill);
            AddBox(c, cx - 40, cy, 130, 24, PartFill);
            var weld = new Polygon
            {
                Points = new PointCollection { new(cx + 8, cy), new(cx + 8, cy - 26), new(cx + 34, cy) },
                Fill = DimBrush,
                Stroke = PartStroke,
                StrokeThickness = 1.2
            };
            c.Children.Add(weld);
            DrawLeaderDim(c, cx + 18, cy - 12, cx + 56, cy - 42, $"Chân hàn z={leg:0.#}");
        }

        private static void DrawGuardPanel2D(Canvas c, double cw, double ch, string key, double w, double h, double t)
        {
            double pw = 160, ph = 120;
            double x0 = (cw - pw) * 0.5, y0 = (ch - ph) * 0.5;
            AddBox(c, x0, y0, pw, ph, key == "MF_KINH_CHE" ? AccentFill : PartFill);
            if (key == "MF_LUOI_BAO_VE")
            {
                for (double x = x0 + 20; x < x0 + pw; x += 20)
                    c.Children.Add(new Line { X1 = x, Y1 = y0, X2 = x, Y2 = y0 + ph, Stroke = SecondaryStroke, StrokeThickness = 0.8 });
                for (double y = y0 + 20; y < y0 + ph; y += 20)
                    c.Children.Add(new Line { X1 = x0, Y1 = y, X2 = x0 + pw, Y2 = y, Stroke = SecondaryStroke, StrokeThickness = 0.8 });
            }
            DrawHDim(c, x0, x0 + pw, y0 - 20, $"W = {w:0.#}");
            DrawVDim(c, x0 + pw + 20, y0, y0 + ph, $"H = {h:0.#}");
            DrawText(c, cw * 0.5, y0 + ph + 12, $"Dày t = {t:0.#} mm", DimBrush);
        }

        private static void DrawHinge2D(Canvas c, double cw, double ch, double w, double h)
        {
            double cx = cw * 0.5, cy = ch * 0.5;
            AddBox(c, cx - 64, cy - 45, 56, 90, PartFill);
            AddBox(c, cx + 8, cy - 45, 56, 90, PartFill);
            AddBox(c, cx - 8, cy - 52, 16, 104, AccentFill);
            foreach (double hx in new[] { cx - 44, cx - 24, cx + 24, cx + 44 })
                foreach (double hy in new[] { cy - 26, cy + 26 })
                    AddCircle(c, hx, hy, 4, CreateFrozenBrush(Color.FromRgb(13, 17, 23)), DimBrush, 1.1);
            DrawHDim(c, cx - 64, cx + 64, cy + 68, $"W = {w:0.#}");
            DrawVDim(c, cx + 78, cy - 45, cy + 45, $"H = {h:0.#}");
        }

        private static void DrawGridFootBolt2D(Canvas c, double cw, double ch, double plate, string bolt)
        {
            double cx = cw * 0.5, cy = ch * 0.5;
            AddBox(c, cx - 55, cy - 55, 110, 110, PartFill);
            AddBox(c, cx - 22, cy - 22, 44, 44, AccentFill);
            foreach (double hx in new[] { cx - 38, cx + 38 })
                foreach (double hy in new[] { cy - 38, cy + 38 })
                    AddCircle(c, hx, hy, 6, CreateFrozenBrush(Color.FromRgb(13, 17, 23)), DimBrush, 1.3);
            DrawHDim(c, cx - 55, cx + 55, cy + 72, $"Bản mã {plate:0.#}×{plate:0.#} | {bolt}");
        }

        private static void DrawConnectMembers2D(Canvas c, double cw, double ch, double z)
        {
            double cy = ch * 0.5;
            AddBox(c, 70, cy - 75, 16, 150, PartFill);
            AddBox(c, cw - 86, cy - 75, 16, 150, PartFill);
            AddBox(c, 86, cy + 30, cw - 172, 14, AccentFill);
            DrawVDim(c, cw - 52, cy + 37, cy + 75, $"z = {z:0.#}");
        }

        private static void DrawValve2D(Canvas c, double cw, double ch, string kind)
        {
            double cx = cw * 0.5, cy = ch * 0.5;
            AddBox(c, cx - 65, cy - 22, 130, 44, PartFill);
            AddBox(c, cx - 95, cy - 16, 30, 32, AccentFill); // Coil 1
            AddBox(c, cx + 65, cy - 16, 30, 32, AccentFill); // Coil 2
            foreach (double px in new[] { cx - 32, cx, cx + 32 })
                AddCircle(c, px, cy + 22, 5, CreateFrozenBrush(Color.FromRgb(13, 17, 23)), DimBrush, 1.2);
            DrawText(c, cx, cy - 42, $"Van điện từ {kind}", DimBrush);
        }

        private static void DrawFrl2D(Canvas c, double cw, double ch, string port)
        {
            double cx = cw * 0.5, cy = ch * 0.5;
            AddBox(c, cx - 80, cy - 40, 160, 26, AccentFill);
            foreach (double bx in new[] { cx - 52, cx, cx + 52 })
                AddBox(c, bx - 16, cy - 14, 32, 64, PartFill);
            AddCircle(c, cx, cy - 60, 16, PartFill, DimBrush, 1.4); // Đồng hồ áp suất
            DrawText(c, cx, cy + 64, $"Bộ lọc khí nén FRL ({port})", DimBrush);
        }

        private static double ParseLeadingNum(string raw, double fallback)
        {
            if (string.IsNullOrWhiteSpace(raw)) return fallback;
            var sb = new System.Text.StringBuilder();
            foreach (char ch in raw)
            {
                if (char.IsDigit(ch) || ((ch == '.' || ch == ',') && sb.Length > 0)) sb.Append(ch);
                else if (sb.Length > 0) break;
            }
            return double.TryParse(sb.ToString().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && v > 0 ? v : fallback;
        }

        private static void DrawAxisGrid2D(Canvas c, double cw, double ch, string xRaw, string yRaw)
        {
            double x0 = 60, x1 = cw - 60, y0 = 55, y1 = ch - 55;
            for (int i = 0; i < 3; i++)
            {
                double x = x0 + (x1 - x0) * i / 2.0;
                c.Children.Add(new Line { X1 = x, Y1 = y0, X2 = x, Y2 = y1, Stroke = CenterBrush, StrokeThickness = 1, StrokeDashArray = new DoubleCollection { 6, 3 } });
                AddCircle(c, x, y0 - 14, 10, PartFill, PartStroke, 1.1);
                DrawText(c, x, y0 - 21, (i + 1).ToString(), DimBrush);
            }
            for (int j = 0; j < 2; j++)
            {
                double y = y0 + 30 + (y1 - y0 - 60) * j;
                c.Children.Add(new Line { X1 = x0 - 18, Y1 = y, X2 = x1 + 18, Y2 = y, Stroke = CenterBrush, StrokeThickness = 1, StrokeDashArray = new DoubleCollection { 6, 3 } });
                AddCircle(c, x0 - 30, y, 10, PartFill, PartStroke, 1.1);
                DrawText(c, x0 - 30, y - 7, ((char)('A' + j)).ToString(), DimBrush);
            }
            DrawHDim(c, x0, x1, y1 + 18, $"X: {xRaw}");
        }

        private static void DrawPipeRoute2D(Canvas c, double cw, double ch, string dn)
        {
            double x0 = 65, y0 = ch * 0.5 + 40;
            var pts = new PointCollection { new(x0, y0), new(x0 + 110, y0), new(x0 + 110, y0 - 80), new(cw - 65, y0 - 80) };
            c.Children.Add(new Polyline { Points = pts, Stroke = PartStroke, StrokeThickness = 8 });
            DrawText(c, cw * 0.5, ch * 0.5 + 62, $"Tuyến ống {dn}", DimBrush);
        }

        private static void DrawBeamCheck2D(Canvas c, double cw, double ch, double span, double load)
        {
            double x0 = 55, x1 = cw - 55, cy = ch * 0.5;
            AddBox(c, x0, cy - 8, x1 - x0, 16, PartFill);
            c.Children.Add(new Line { X1 = cw * 0.5, Y1 = cy - 52, X2 = cw * 0.5, Y2 = cy - 12, Stroke = DimBrush, StrokeThickness = 2 });
            DrawText(c, cw * 0.5, cy - 70, $"F = {load:0.#} kg", DimBrush);
            DrawHDim(c, x0, x1, cy + 32, $"Nhịp L = {span:0.#}");
        }

        private static void DrawIsoFit2D(Canvas c, double cw, double ch, double dia, string fit)
        {
            double cx = cw * 0.5, cy = ch * 0.5;
            AddBox(c, cx - 70, cy - 48, 140, 96, AccentFill);
            AddBox(c, cx - 85, cy - 22, 170, 44, PartFill);
            c.Children.Add(new Line { X1 = cx - 95, Y1 = cy, X2 = cx + 95, Y2 = cy, Stroke = CenterBrush, StrokeThickness = 1, StrokeDashArray = new DoubleCollection { 6, 3 } });
            DrawText(c, cx, cy - 70, $"Ø{dia:0.#} {fit}", DimBrush);
        }

        private static void DrawTitleBlock2D(Canvas c, double cw, double ch, string paper)
        {
            double x0 = 55, y0 = 50, w = cw - 110, h = ch - 100;
            AddBox(c, x0, y0, w, h, Brushes.Transparent);
            AddBox(c, x0 + w - 95, y0 + h - 42, 95, 42, AccentFill);
            DrawText(c, cw * 0.5, y0 + 16, $"Khổ giấy {paper}", DimBrush);
        }

        private static void DrawCutOptimize2D(Canvas c, double cw, double ch, double stockLen)
        {
            double x0 = 45, w = cw - 90, cy = ch * 0.5;
            AddBox(c, x0, cy - 14, w * 0.42, 28, PartFill);
            AddBox(c, x0 + w * 0.44, cy - 14, w * 0.34, 28, PartFill);
            AddBox(c, x0 + w * 0.80, cy - 14, w * 0.20, 28, AccentFill);
            DrawHDim(c, x0, x0 + w, cy + 34, $"Cây phôi {stockLen:0.#} mm (Dư)");
        }

        private static void DrawTablePreview2D(Canvas c, double cw, double ch, string key)
        {
            double x0 = 55, y0 = 65, w = cw - 110, h = ch - 130;
            AddBox(c, x0, y0, w, h, PartFill);
            AddBox(c, x0, y0, w, 26, AccentFill);
            for (int r = 1; r <= 4; r++)
                c.Children.Add(new Line { X1 = x0, Y1 = y0 + r * 36, X2 = x0 + w, Y2 = y0 + r * 36, Stroke = SecondaryStroke, StrokeThickness = 0.9 });
            DrawText(c, cw * 0.5, y0 + 6, key, DimBrush);
        }

        private static void DrawCgCheck2D(Canvas c, double cw, double ch, string key)
        {
            double cx = cw * 0.5, cy = ch * 0.5;
            AddBox(c, cx - 65, cy - 45, 130, 90, PartFill);
            AddCircle(c, cx, cy, 14, AccentFill, DimBrush, 1.5);
            c.Children.Add(new Line { X1 = cx - 24, Y1 = cy, X2 = cx + 24, Y2 = cy, Stroke = CenterBrush, StrokeThickness = 1.2 });
            c.Children.Add(new Line { X1 = cx, Y1 = cy - 24, X2 = cx, Y2 = cy + 24, Stroke = CenterBrush, StrokeThickness = 1.2 });
            DrawText(c, cx, cy + 56, key == "MASS_CALC" ? "Trọng tâm CG & Khối lượng" : "Kiểm tra va chạm 3D", DimBrush);
        }

        private static void DrawVendorBadge2D(Canvas c, double cw, double ch, string label)
        {
            double cx = cw * 0.5, cy = ch * 0.5;
            AddBox(c, cx - 80, cy - 40, 160, 80, PartFill);
            DrawText(c, cx, cy - 8, label, DimBrush);
        }

        private static void DrawGenericSpecBox(Canvas c, double cw, double ch, IReadOnlyDictionary<string, string> values, IReadOnlyList<ParamFieldSpec> specs)
        {
            double w = 150, h = 90;
            double x0 = (cw - w) * 0.5, y0 = (ch - h) * 0.5;
            AddBox(c, x0, y0, w, h, PartFill);
            var nums = specs.Where(s => s.Kind == ParamFieldKind.Number).Take(2).ToList();
            if (nums.Count >= 1 && values.TryGetValue(nums[0].Key, out var v0))
                DrawHDim(c, x0, x0 + w, y0 - 22, $"{nums[0].Key}={v0}{nums[0].Unit}");
            if (nums.Count >= 2 && values.TryGetValue(nums[1].Key, out var v1))
                DrawVDim(c, x0 + w + 24, y0, y0 + h, $"{nums[1].Key}={v1}{nums[1].Unit}");
        }

        private static void AddBox(Canvas c, double x, double y, double w, double h, Brush? fill = null)
        {
            var r = new Rectangle { Width = Math.Max(2, w), Height = Math.Max(2, h), Fill = fill ?? PartFill, Stroke = PartStroke, StrokeThickness = 1.4 };
            Canvas.SetLeft(r, x);
            Canvas.SetTop(r, y);
            c.Children.Add(r);
        }

        private static void AddCircle(Canvas c, double cx, double cy, double r, Brush fill, Brush stroke, double thickness)
        {
            var el = new Ellipse { Width = r * 2, Height = r * 2, Fill = fill, Stroke = stroke, StrokeThickness = thickness };
            Canvas.SetLeft(el, cx - r);
            Canvas.SetTop(el, cy - r);
            c.Children.Add(el);
        }

        private static void DrawHDim(Canvas c, double x1, double x2, double y, string label)
        {
            c.Children.Add(new Line { X1 = x1, Y1 = y, X2 = x2, Y2 = y, Stroke = DimBrush, StrokeThickness = 1.1 });
            c.Children.Add(new Line { X1 = x1, Y1 = y - 5, X2 = x1, Y2 = y + 5, Stroke = DimBrush, StrokeThickness = 1 });
            c.Children.Add(new Line { X1 = x2, Y1 = y - 5, X2 = x2, Y2 = y + 5, Stroke = DimBrush, StrokeThickness = 1 });
            DrawText(c, (x1 + x2) * 0.5, y - 15, label, DimBrush);
        }

        private static void DrawVDim(Canvas c, double x, double y1, double y2, string label, bool textOnLeft = false)
        {
            c.Children.Add(new Line { X1 = x, Y1 = y1, X2 = x, Y2 = y2, Stroke = DimBrush, StrokeThickness = 1.1 });
            c.Children.Add(new Line { X1 = x - 5, Y1 = y1, X2 = x + 5, Y2 = y1, Stroke = DimBrush, StrokeThickness = 1 });
            c.Children.Add(new Line { X1 = x - 5, Y1 = y2, X2 = x + 5, Y2 = y2, Stroke = DimBrush, StrokeThickness = 1 });
            if (textOnLeft)
            {
                var tb = new TextBlock { Text = EnglishPresentation.Display(label), Foreground = DimBrush, FontSize = 10.5, FontWeight = FontWeights.SemiBold };
                tb.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                Canvas.SetLeft(tb, Math.Max(4, x - 5 - tb.DesiredSize.Width));
                Canvas.SetTop(tb, (y1 + y2) * 0.5 - 8);
                c.Children.Add(tb);
            }
            else
            {
                DrawText(c, x + 5, (y1 + y2) * 0.5 - 8, label, DimBrush, centered: false);
            }
        }

        private static void DrawLeaderDim(Canvas c, double x1, double y1, double x2, double y2, string label)
        {
            c.Children.Add(new Line { X1 = x1, Y1 = y1, X2 = x2, Y2 = y2, Stroke = DimBrush, StrokeThickness = 1 });
            DrawText(c, x2 + 3, y2 - 8, label, DimBrush, centered: false);
        }

        private static void DrawText(Canvas c, double x, double y, string text, Brush brush, bool centered = true)
        {
            var tb = new TextBlock { Text = EnglishPresentation.Display(text), Foreground = brush, FontSize = 10.5, FontWeight = FontWeights.SemiBold };
            tb.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Canvas.SetLeft(tb, centered ? x - tb.DesiredSize.Width * 0.5 : x);
            Canvas.SetTop(tb, y);
            c.Children.Add(tb);
        }
    }
}
