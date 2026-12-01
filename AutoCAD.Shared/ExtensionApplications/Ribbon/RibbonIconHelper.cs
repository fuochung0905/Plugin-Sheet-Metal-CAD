using System;
using System.Windows;
using System.Windows.Media;

namespace AutoCAD.Shared.Utils
{
    public static class RibbonIconHelper
    {
        private static readonly Brush FillCyan = Freeze(55, 6, 150, 215);
        private static readonly Brush FillCyanStrong = Freeze(95, 56, 189, 248);
        private static readonly Brush FillSlate = Freeze(50, 148, 163, 184);
        private static readonly Brush FillSilver = Freeze(60, 203, 213, 225);
        private static readonly Brush FillViolet = Freeze(65, 124, 93, 250);
        private static readonly Brush FillVioletSoft = Freeze(85, 167, 139, 250);
        private static readonly Brush FillGreen = Freeze(55, 46, 160, 67);
        private static readonly Brush FillAmber = Freeze(58, 229, 159, 60);

        // Crisp strokes
        private static readonly Brush StrokeCyan = Freeze(255, 56, 189, 248);
        private static readonly Brush StrokeCyanLight = Freeze(255, 125, 211, 252);
        private static readonly Brush StrokeSky = Freeze(255, 103, 212, 255);
        private static readonly Brush StrokeSlate = Freeze(255, 148, 163, 184);
        private static readonly Brush StrokeSilver = Freeze(255, 203, 213, 225);
        private static readonly Brush StrokeLight = Freeze(255, 226, 232, 240);
        private static readonly Brush StrokeViolet = Freeze(255, 167, 139, 250);
        private static readonly Brush StrokeVioletSoft = Freeze(255, 196, 181, 253);
        private static readonly Brush StrokeLavender = Freeze(255, 233, 213, 255);
        private static readonly Brush StrokeGreen = Freeze(255, 74, 222, 128);
        private static readonly Brush StrokeAmber = Freeze(255, 245, 158, 11);
        private static readonly Brush StrokeGold = Freeze(255, 251, 191, 36);
        private static readonly Brush StrokeRed = Freeze(255, 248, 113, 113);

        private static Brush Freeze(byte a, byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromArgb(a, r, g, b));
            brush.Freeze();
            return brush;
        }

        private static Pen Pen(Brush brush, double thickness = 1.3, bool dashed = false)
        {
            var pen = new Pen(brush, thickness)
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round,
                LineJoin = PenLineJoin.Round
            };
            if (dashed) pen.DashStyle = new DashStyle(new[] { 2.0, 1.4 }, 0);
            pen.Freeze();
            return pen;
        }

        private static ImageSource Build(double size, Action<DrawingGroup> draw)
        {
            var g = new DrawingGroup();
            g.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, size, size))));
            draw(g);
            var img = new DrawingImage(g);
            img.Freeze();
            return img;
        }

        private static void Path(DrawingGroup g, Brush? fill, Pen? pen, string data)
            => g.Children.Add(new GeometryDrawing(fill, pen, Geometry.Parse(data)));

        private static void Line(DrawingGroup g, Pen pen, double x1, double y1, double x2, double y2)
            => g.Children.Add(new GeometryDrawing(null, pen, new LineGeometry(new Point(x1, y1), new Point(x2, y2))));

        private static void RectShape(DrawingGroup g, Brush? fill, Pen? pen, double x, double y, double w, double h, double r = 0)
            => g.Children.Add(new GeometryDrawing(fill, pen, new RectangleGeometry(new Rect(x, y, w, h), r, r)));

        private static void CircleShape(DrawingGroup g, Brush? fill, Pen? pen, double cx, double cy, double r)
            => g.Children.Add(new GeometryDrawing(fill, pen, new EllipseGeometry(new Point(cx, cy), r, r)));

        // ============================================================
        // 32x32 LARGE ICONS
        // ============================================================
        public static ImageSource IcoLaser32() => Build(32, g =>
        {
            RectShape(g, FillCyan, Pen(StrokeCyan, 1.6), 5, 6, 22, 20, 2);
            Path(g, null, Pen(StrokeGold, 1.6), "M 16 4 V 14 M 12 10 L 16 14 L 20 10");
            CircleShape(g, null, Pen(StrokeCyanLight, 1.5), 16, 20, 3);
        });

        public static ImageSource IcoMech32() => Build(32, g =>
        {
            CircleShape(g, FillCyan, Pen(StrokeCyan, 1.7), 16, 16, 6);
            Path(g, null, Pen(StrokeSilver, 1.7),
                "M 16 4 V 8 M 16 24 V 28 M 4 16 H 8 M 24 16 H 28 M 7.5 7.5 L 10.3 10.3 M 21.7 21.7 L 24.5 24.5 M 24.5 7.5 L 21.7 10.3 M 10.3 21.7 L 7.5 24.5");
        });

        public static ImageSource IcoFrame32() => Build(32, g =>
        {
            Path(g, FillViolet, Pen(StrokeViolet, 1.5), "M 8 9 L 16 5 L 24 9 L 16 13 Z");
            Path(g, null, Pen(StrokeSilver, 1.5), "M 8 9 V 22 L 16 26 L 24 22 V 9 M 16 13 V 26 M 8 15.5 L 16 19.5 L 24 15.5");
        });

        // ============================================================
        // 16x16 STACKED RIBBON ICONS (KHỚP 1:1 HTML SVG SYMBOLS)
        // ============================================================
        public static ImageSource IcoClean16() => Build(16, g =>
        {
            Path(g, FillCyan, Pen(StrokeCyan, 1.3), "M 2.5 11.5 L 9.5 4.5 L 12.5 7.5 L 5.5 14.5 H 2.5 V 11.5 Z");
            Line(g, Pen(StrokeGold, 1.3), 10.5, 3.5, 12.5, 5.5);
        });

        public static ImageSource IcoUnfold16() => Build(16, g =>
        {
            Path(g, null, Pen(StrokeCyan, 1.4), "M 2 5 H 6.5 L 8 11 H 14");
            Line(g, Pen(StrokeAmber, 1.1, dashed: true), 8, 2.5, 8, 13.5);
        });

        public static ImageSource IcoNest16() => Build(16, g =>
        {
            RectShape(g, null, Pen(StrokeSlate, 1.2), 2, 2.5, 12, 11, 1.2);
            RectShape(g, FillCyanStrong, Pen(StrokeCyan, 1.0), 3.8, 4.3, 4, 3.2);
            RectShape(g, FillVioletSoft, Pen(StrokeViolet, 1.0), 8.8, 4.3, 3.4, 6.8);
        });

        public static ImageSource IcoDxf16() => Build(16, g =>
        {
            Path(g, FillGreen, Pen(StrokeGreen, 1.2), "M 3.5 2 H 10 L 13 5 V 14 H 3.5 Z");
            Path(g, null, Pen(StrokeGreen, 1.3), "M 6 10.5 L 10 6.5 M 10 10.5 L 6 6.5");
        });

        public static ImageSource IcoAi16() => Build(16, g =>
        {
            CircleShape(g, FillViolet, Pen(StrokeViolet, 1.3), 8, 8, 5.5);
            Path(g, null, Pen(StrokeLavender, 1.3), "M 8 5.2 V 10.8 M 5.2 8 H 10.8");
        });

        public static ImageSource IcoHole16() => Build(16, g =>
        {
            RectShape(g, null, Pen(StrokeSlate, 1.2), 2.5, 3, 11, 10, 1.2);
            CircleShape(g, FillCyanStrong, Pen(StrokeCyan, 1.2), 8, 8, 3);
            Line(g, Pen(StrokeSky, 0.9, dashed: true), 8, 1.5, 8, 14.5);
        });

        public static ImageSource IcoBolt16() => Build(16, g =>
        {
            Path(g, FillSlate, Pen(StrokeSilver, 1.2), "M 8 2 L 13 5 L 13 11 L 8 14 L 3 11 L 3 5 Z");
            CircleShape(g, null, Pen(StrokeCyan, 1.2), 8, 8, 2.3);
        });

        public static ImageSource IcoFlange16() => Build(16, g =>
        {
            CircleShape(g, FillSlate, Pen(StrokeSilver, 1.3), 8, 8, 5.5);
            CircleShape(g, null, Pen(StrokeCyan, 1.2), 8, 8, 2.3);
            CircleShape(g, StrokeGold, null, 8, 4.2, 0.9);
            CircleShape(g, StrokeGold, null, 8, 11.8, 0.9);
            CircleShape(g, StrokeGold, null, 4.2, 8, 0.9);
            CircleShape(g, StrokeGold, null, 11.8, 8, 0.9);
        });

        public static ImageSource IcoShaft16() => Build(16, g =>
        {
            RectShape(g, FillSilver, Pen(StrokeSilver, 1.1), 2, 5.5, 4, 5);
            RectShape(g, FillCyan, Pen(StrokeCyan, 1.1), 6, 4, 5, 8);
            RectShape(g, FillSilver, Pen(StrokeSilver, 1.1), 11, 6, 3, 4);
            Line(g, Pen(StrokeAmber, 0.9, dashed: true), 1, 8, 15, 8);
        });

        public static ImageSource IcoSteel16() => Build(16, g =>
            Path(g, FillSlate, Pen(StrokeSilver, 1.1), "M 3 3 H 13 V 5.2 H 9.2 V 10.8 H 13 V 13 H 3 V 10.8 H 6.8 V 5.2 H 3 Z"));

        public static ImageSource IcoPlate16() => Build(16, g =>
        {
            RectShape(g, FillSlate, Pen(StrokeSilver, 1.2), 2.5, 3, 11, 10, 1.5);
            CircleShape(g, StrokeCyan, null, 5.2, 5.7, 1.1);
            CircleShape(g, StrokeCyan, null, 10.8, 5.7, 1.1);
            CircleShape(g, StrokeCyan, null, 5.2, 10.3, 1.1);
            CircleShape(g, StrokeCyan, null, 10.8, 10.3, 1.1);
        });

        public static ImageSource IcoPipe16() => Build(16, g =>
        {
            RectShape(g, FillCyan, Pen(StrokeCyan, 1.2), 2, 4.5, 12, 7, 1);
            g.Children.Add(new GeometryDrawing(null, Pen(StrokeCyanLight, 1.1), new EllipseGeometry(new Point(2, 8), 1.2, 3.5)));
            g.Children.Add(new GeometryDrawing(null, Pen(StrokeCyanLight, 1.1), new EllipseGeometry(new Point(14, 8), 1.2, 3.5)));
        });

        public static ImageSource IcoElbow16() => Build(16, g =>
        {
            Path(g, null, Pen(Freeze(90, 56, 189, 248), 3.2), "M 4 13 V 8.5 A 5.5 5.5 0 0 1 9.5 3 H 13");
            Path(g, null, Pen(StrokeCyanLight, 1.3), "M 4 13 V 8.5 A 5.5 5.5 0 0 1 9.5 3 H 13");
        });

        public static ImageSource IcoChart16() => Build(16, g =>
        {
            RectShape(g, null, Pen(StrokeSilver, 1.2), 2.5, 2.5, 11, 11, 1);
            Line(g, Pen(StrokeCyan, 1.1), 2.5, 6.5, 13.5, 6.5);
            Line(g, Pen(StrokeSlate, 1.0), 7, 2.5, 7, 13.5);
        });

        public static ImageSource IcoBalloon16() => Build(16, g =>
        {
            CircleShape(g, FillCyan, Pen(StrokeCyan, 1.2), 9.5, 6.5, 4);
            Line(g, Pen(StrokeGold, 1.3), 6.5, 9.5, 3, 13);
        });

        public static ImageSource IcoWeld16() => Build(16, g =>
        {
            Path(g, null, Pen(StrokeSilver, 1.3), "M 2 12 H 7 L 13 5");
            Path(g, null, Pen(StrokeAmber, 1.2), "M 7.5 12 L 10 8 L 12.5 12");
        });

        public static ImageSource IcoCenter16() => Build(16, g =>
        {
            CircleShape(g, null, Pen(StrokeSlate, 1.2), 8, 8, 4);
            var p = Pen(StrokeAmber, 1.1, dashed: true);
            Line(g, p, 2, 8, 14, 8);
            Line(g, p, 8, 2, 8, 14);
        });

        public static ImageSource IcoDim16() => Build(16, g =>
        {
            Line(g, Pen(StrokeCyan, 1.3), 3, 8, 13, 8);
            Path(g, null, Pen(StrokeCyan, 1.2), "M 5 6 L 3 8 L 5 10 M 11 6 L 13 8 L 11 10");
        });

        public static ImageSource IcoCheck16() => Build(16, g =>
        {
            CircleShape(g, FillGreen, Pen(StrokeGreen, 1.2), 8, 8, 5.5);
            Path(g, null, Pen(StrokeGreen, 1.4), "M 5.5 8.2 L 7.2 10 L 10.8 6.2");
        });

        public static ImageSource IcoPurge16() => Build(16, g =>
            Path(g, null, Pen(StrokeRed, 1.2), "M 3 4.5 H 13 M 6 4.5 V 3 H 10 V 4.5 M 5 4.5 L 5.6 13 H 10.4 L 11 4.5"));

        public static ImageSource IcoBoxSteel16() => Build(16, g =>
        {
            RectShape(g, FillSlate, Pen(StrokeSilver, 1.2), 3, 3, 10, 10, 1);
            RectShape(g, null, Pen(StrokeCyan, 1.0), 5.5, 5.5, 5, 5);
        });

        public static ImageSource IcoAlu16() => Build(16, g =>
        {
            RectShape(g, null, Pen(StrokeLight, 1.2), 2.5, 2.5, 11, 11, 1.2);
            Line(g, Pen(StrokeCyan, 1.0), 8, 2.5, 8, 13.5);
            Line(g, Pen(StrokeCyan, 1.0), 2.5, 8, 13.5, 8);
        });

        public static ImageSource IcoFoot16() => Build(16, g =>
        {
            Line(g, Pen(StrokeSilver, 1.5), 8, 3, 8, 10.5);
            RectShape(g, StrokeCyan, null, 3, 10.5, 10, 2.5, 1);
        });

        public static ImageSource IcoGuard16() => Build(16, g =>
            Path(g, FillAmber, Pen(StrokeGold, 1.2), "M 8 2 L 13.5 4.2 V 8.2 C 13.5 11.4 11.1 13.6 8 14.5 C 4.9 13.6 2.5 11.4 2.5 8.2 V 4.2 Z"));

        public static ImageSource IcoGear16() => Build(16, g =>
        {
            CircleShape(g, null, Pen(StrokeCyan, 1.3), 8, 8, 3);
            Path(g, null, Pen(StrokeSilver, 1.3),
                "M 8 2 V 3.8 M 8 12.2 V 14 M 2 8 H 3.8 M 12.2 8 H 14 M 3.8 3.8 L 5 5 M 11 11 L 12.2 12.2 M 12.2 3.8 L 11 5 M 5 11 L 3.8 12.2");
        });

        public static ImageSource IcoRail16() => Build(16, g =>
        {
            Line(g, Pen(StrokeSlate, 1.6), 2, 12, 14, 12);
            RectShape(g, FillCyanStrong, Pen(StrokeCyan, 1.2), 5, 5, 6, 5.5, 1);
        });

        public static ImageSource IcoPneumatic16() => Build(16, g =>
        {
            RectShape(g, FillCyan, Pen(StrokeCyan, 1.2), 2, 5, 9, 6, 1);
            Line(g, Pen(StrokeLight, 1.5), 11, 8, 14.5, 8);
        });

        public static ImageSource IcoMotor16() => Build(16, g =>
        {
            RectShape(g, FillViolet, Pen(StrokeViolet, 1.2), 4, 3.5, 8, 9, 1.5);
            Line(g, Pen(StrokeLight, 1.4), 8, 12.5, 8, 14.5);
        });

        public static ImageSource IcoBom16() => Build(16, g =>
        {
            RectShape(g, null, Pen(StrokeGreen, 1.2), 2.5, 2.5, 11, 11, 1);
            Path(g, null, Pen(StrokeGreen, 1.0), "M 2.5 6 H 13.5 M 2.5 9.5 H 13.5 M 6.5 2.5 V 13.5");
        });

        public static ImageSource IcoMesh3d16() => Build(16, g =>
        {
            Path(g, FillViolet, Pen(StrokeViolet, 1.2), "M 8 2 L 13.5 5 L 13.5 11 L 8 14 L 2.5 11 L 2.5 5 Z");
            Path(g, null, Pen(StrokeVioletSoft, 0.8), "M 8 2 V 14 M 2.5 5 L 13.5 11 M 13.5 5 L 2.5 11");
        });

        // 16x16 Frame icon for CONVEYOR_ASSY
        public static ImageSource IcoFrame16() => Build(16, g =>
        {
            Path(g, FillViolet, Pen(StrokeViolet, 1.1), "M 4 4.5 L 8 2.5 L 12 4.5 L 8 6.5 Z");
            Path(g, null, Pen(StrokeSilver, 1.1), "M 4 4.5 V 11 L 8 13 L 12 11 V 4.5 M 8 6.5 V 13");
        });

        // ============================================================
        // BACKWARD-COMPATIBLE ALIASES
        // ============================================================
        public static ImageSource CreateCleanupIcon() => IcoClean16();
        public static ImageSource CreateSheetMetalBendIcon() => IcoUnfold16();
        public static ImageSource CreateLaserNestingIcon() => IcoLaser32();
        public static ImageSource CreateAutoNestIcon() => IcoNest16();
        public static ImageSource CreateDxfExportIcon() => IcoDxf16();
        public static ImageSource CreateAiAssistantIcon() => IcoAi16();
        public static ImageSource CreateHoleIcon() => IcoHole16();
        public static ImageSource CreateBoltIcon() => IcoBolt16();
        public static ImageSource CreateFlangeIcon() => IcoFlange16();
        public static ImageSource CreateShaftIcon() => IcoShaft16();
        public static ImageSource CreateSteelBeamIcon() => IcoSteel16();
        public static ImageSource CreateGussetPlateIcon() => IcoPlate16();
        public static ImageSource CreatePipeIcon() => IcoPipe16();
        public static ImageSource CreatePipeElbowIcon() => IcoElbow16();
        public static ImageSource CreateHoleChartIcon() => IcoChart16();
        public static ImageSource CreateBalloonIcon() => IcoBalloon16();
        public static ImageSource CreateWeldSymbolIcon() => IcoWeld16();
        public static ImageSource CreateCenterlineIcon() => IcoCenter16();
        public static ImageSource CreateDimensionIcon() => IcoDim16();
        public static ImageSource CreateDrawingCheckIcon() => IcoCheck16();
        public static ImageSource CreatePurgeIcon() => IcoPurge16();
        public static ImageSource CreateMechSuiteIcon() => IcoMech32();
        public static ImageSource CreateScanToSolidIcon() => IcoMesh3d16();
        public static ImageSource CreateFitPrimitivesIcon() => IcoMesh3d16();
        public static ImageSource CreatePressureVesselIcon() => IcoPipe16();
        public static ImageSource CreateQuickVesselIcon() => IcoPipe16();
        public static ImageSource CreateDesktopShortcutIcon() => IcoDxf16();
    }
}
