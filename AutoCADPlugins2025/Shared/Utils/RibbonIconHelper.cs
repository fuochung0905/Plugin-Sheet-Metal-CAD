using System.Windows.Media;

namespace AutoCAD.Shared.Utils
{
    public static class RibbonIconHelper
    {
        // 1. Icon Bóc tách & Dọn nét (Broom / Boundary Loop / Clean)
        public static ImageSource CreateCleanupIcon()
        {
            var group = new DrawingGroup();
            var rect = new RectangleGeometry(new System.Windows.Rect(5, 5, 22, 22), 3, 3);
            group.Children.Add(new GeometryDrawing(null, new Pen(new SolidColorBrush(Color.FromRgb(0, 200, 100)), 2), rect));

            var innerHole = new EllipseGeometry(new System.Windows.Point(16, 16), 4, 4);
            group.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(40, 40, 50)), new Pen(new SolidColorBrush(Color.FromRgb(0, 200, 100)), 1.5), innerHole));

            var spark = Geometry.Parse("M 24 4 L 25 8 L 29 9 L 25 10 L 24 14 L 23 10 L 19 9 L 23 8 Z");
            group.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(255, 220, 50)), null, spark));
            return new DrawingImage(group);
        }

        // 2. Icon Chấn gấp Sheet Metal (Bent Flange with bend radius & angle)
        public static ImageSource CreateSheetMetalBendIcon()
        {
            var group = new DrawingGroup();
            var bendFlange = Geometry.Parse("M 6 8 L 10 8 L 10 20 L 26 20 L 26 24 L 6 24 Z");
            group.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(70, 130, 220)), new Pen(new SolidColorBrush(Color.FromRgb(150, 200, 255)), 1), bendFlange));

            var bendLine = new LineGeometry(new System.Windows.Point(10, 20), new System.Windows.Point(16, 26));
            group.Children.Add(new GeometryDrawing(null, new Pen(new SolidColorBrush(Color.FromRgb(255, 80, 200)), 1.5), bendLine));

            var kText = Geometry.Parse("M 18 6 L 18 14 M 24 6 L 18 10 L 24 14");
            group.Children.Add(new GeometryDrawing(null, new Pen(new SolidColorBrush(Color.FromRgb(255, 200, 50)), 2), kText));
            return new DrawingImage(group);
        }

        // 3. Icon Xếp phôi Nesting & Laser (Tấm tôn khổ lớn và đầu cắt Laser)
        public static ImageSource CreateLaserNestingIcon()
        {
            var group = new DrawingGroup();
            var sheet = new RectangleGeometry(new System.Windows.Rect(3, 8, 26, 18), 1, 1);
            group.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(50, 50, 60)), new Pen(new SolidColorBrush(Color.FromRgb(100, 180, 255)), 1.2), sheet));

            var part1 = new RectangleGeometry(new System.Windows.Rect(5, 10, 8, 14));
            group.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(220, 160, 40)), null, part1));

            var part2 = new RectangleGeometry(new System.Windows.Rect(15, 10, 12, 6));
            group.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(240, 100, 50)), null, part2));

            var beam = new LineGeometry(new System.Windows.Point(14, 2), new System.Windows.Point(14, 10));
            group.Children.Add(new GeometryDrawing(null, new Pen(new SolidColorBrush(Color.FromRgb(255, 50, 50)), 2), beam));
            return new DrawingImage(group);
        }

        // 4. Icon Lỗ Khoan (Hole Generator)
        public static ImageSource CreateHoleIcon()
        {
            var group = new DrawingGroup();
            var plate = new RectangleGeometry(new System.Windows.Rect(4, 4, 24, 24), 2, 2);
            group.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(45, 45, 55)), new Pen(new SolidColorBrush(Color.FromRgb(120, 120, 140)), 1), plate));

            var cboreCircle = new EllipseGeometry(new System.Windows.Point(16, 16), 9, 9);
            group.Children.Add(new GeometryDrawing(null, new Pen(new SolidColorBrush(Color.FromRgb(0, 220, 255)), 1.5), cboreCircle));

            var holeCircle = new EllipseGeometry(new System.Windows.Point(16, 16), 5, 5);
            group.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(20, 20, 25)), new Pen(new SolidColorBrush(Color.FromRgb(0, 220, 255)), 1.5), holeCircle));

            var clH = new LineGeometry(new System.Windows.Point(4, 16), new System.Windows.Point(28, 16));
            var clV = new LineGeometry(new System.Windows.Point(16, 4), new System.Windows.Point(16, 28));
            group.Children.Add(new GeometryDrawing(null, new Pen(new SolidColorBrush(Color.FromRgb(255, 60, 60)), 1), clH));
            group.Children.Add(new GeometryDrawing(null, new Pen(new SolidColorBrush(Color.FromRgb(255, 60, 60)), 1), clV));
            return new DrawingImage(group);
        }

        // 5. Icon Bu Lông (Bolt Generator)
        public static ImageSource CreateBoltIcon()
        {
            var group = new DrawingGroup();
            var head = Geometry.Parse("M 10 4 L 22 4 L 25 10 L 22 16 L 10 16 L 7 10 Z");
            group.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(180, 190, 200)), new Pen(new SolidColorBrush(Color.FromRgb(240, 240, 250)), 1), head));

            var shank = new RectangleGeometry(new System.Windows.Rect(12, 16, 8, 12));
            group.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(140, 150, 160)), null, shank));

            for (int y = 20; y <= 26; y += 2)
            {
                var thread = new LineGeometry(new System.Windows.Point(11, y), new System.Windows.Point(21, y));
                group.Children.Add(new GeometryDrawing(null, new Pen(new SolidColorBrush(Color.FromRgb(80, 90, 100)), 1), thread));
            }
            return new DrawingImage(group);
        }

        // 6. Icon Mặt Bích (Flange Pattern)
        public static ImageSource CreateFlangeIcon()
        {
            var group = new DrawingGroup();
            var outer = new EllipseGeometry(new System.Windows.Point(16, 16), 13, 13);
            group.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(60, 110, 160)), new Pen(new SolidColorBrush(Color.FromRgb(100, 180, 255)), 1.2), outer));

            var inner = new EllipseGeometry(new System.Windows.Point(16, 16), 5, 5);
            group.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(25, 25, 30)), new Pen(new SolidColorBrush(Color.FromRgb(100, 180, 255)), 1), inner));

            double pcdR = 9;
            for (int i = 0; i < 4; i++)
            {
                double a = i * (System.Math.PI * 0.5);
                var hole = new EllipseGeometry(new System.Windows.Point(16 + pcdR * System.Math.Cos(a), 16 + pcdR * System.Math.Sin(a)), 1.8, 1.8);
                group.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(255, 220, 60)), null, hole));
            }
            return new DrawingImage(group);
        }

        // 7. Icon Trục Bậc (Stepped Shaft)
        public static ImageSource CreateShaftIcon()
        {
            var group = new DrawingGroup();
            var seg1 = new RectangleGeometry(new System.Windows.Rect(4, 12, 6, 8));
            var seg2 = new RectangleGeometry(new System.Windows.Rect(10, 9, 8, 14));
            var seg3 = new RectangleGeometry(new System.Windows.Rect(18, 7, 7, 18));
            var seg4 = new RectangleGeometry(new System.Windows.Rect(25, 11, 5, 10));

            group.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(90, 140, 200)), null, seg1));
            group.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(70, 120, 180)), null, seg2));
            group.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(50, 100, 160)), null, seg3));
            group.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(80, 130, 190)), null, seg4));

            var cl = new LineGeometry(new System.Windows.Point(2, 16), new System.Windows.Point(31, 16));
            group.Children.Add(new GeometryDrawing(null, new Pen(new SolidColorBrush(Color.FromRgb(255, 60, 60)), 1.2), cl));
            return new DrawingImage(group);
        }

        // 8. Icon Dầm Thép H / I Beam (Steel Structural)
        public static ImageSource CreateSteelBeamIcon()
        {
            var group = new DrawingGroup();
            var topFlange = new RectangleGeometry(new System.Windows.Rect(5, 5, 22, 5));
            var botFlange = new RectangleGeometry(new System.Windows.Rect(5, 22, 22, 5));
            var web = new RectangleGeometry(new System.Windows.Rect(14, 10, 4, 12));

            group.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(0, 160, 230)), new Pen(new SolidColorBrush(Color.FromRgb(150, 220, 255)), 1), topFlange));
            group.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(0, 160, 230)), new Pen(new SolidColorBrush(Color.FromRgb(150, 220, 255)), 1), botFlange));
            group.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(0, 130, 200)), null, web));
            return new DrawingImage(group);
        }

        // 9. Icon Đường Ống & Co (Piping & Fittings)
        public static ImageSource CreatePipeIcon()
        {
            var group = new DrawingGroup();
            var pipe = new RectangleGeometry(new System.Windows.Rect(4, 10, 24, 12));
            group.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(0, 180, 130)), new Pen(new SolidColorBrush(Color.FromRgb(120, 240, 200)), 1), pipe));

            var flange1 = new RectangleGeometry(new System.Windows.Rect(2, 7, 3, 18));
            var flange2 = new RectangleGeometry(new System.Windows.Rect(27, 7, 3, 18));
            group.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(255, 190, 40)), null, flange1));
            group.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(255, 190, 40)), null, flange2));

            var cl = new LineGeometry(new System.Windows.Point(0, 16), new System.Windows.Point(32, 16));
            group.Children.Add(new GeometryDrawing(null, new Pen(new SolidColorBrush(Color.FromRgb(255, 60, 60)), 1), cl));
            return new DrawingImage(group);
        }

        // 10. Icon Bảng Lỗ Khoan (Hole Chart Table)
        public static ImageSource CreateHoleChartIcon()
        {
            var group = new DrawingGroup();
            var table = new RectangleGeometry(new System.Windows.Rect(4, 4, 24, 24), 2, 2);
            group.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(40, 45, 55)), new Pen(new SolidColorBrush(Color.FromRgb(100, 180, 255)), 1.2), table));

            var header = new RectangleGeometry(new System.Windows.Rect(4, 4, 24, 6));
            group.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(30, 110, 180)), null, header));

            var line1 = new LineGeometry(new System.Windows.Point(4, 16), new System.Windows.Point(28, 16));
            var line2 = new LineGeometry(new System.Windows.Point(4, 22), new System.Windows.Point(28, 22));
            var col1 = new LineGeometry(new System.Windows.Point(12, 4), new System.Windows.Point(12, 28));
            var col2 = new LineGeometry(new System.Windows.Point(20, 4), new System.Windows.Point(20, 28));

            group.Children.Add(new GeometryDrawing(null, new Pen(new SolidColorBrush(Color.FromRgb(80, 120, 160)), 1), line1));
            group.Children.Add(new GeometryDrawing(null, new Pen(new SolidColorBrush(Color.FromRgb(80, 120, 160)), 1), line2));
            group.Children.Add(new GeometryDrawing(null, new Pen(new SolidColorBrush(Color.FromRgb(80, 120, 160)), 1), col1));
            group.Children.Add(new GeometryDrawing(null, new Pen(new SolidColorBrush(Color.FromRgb(80, 120, 160)), 1), col2));
            return new DrawingImage(group);
        }

        // 11. Icon Balloon Đánh Số Chi Tiết (Auto Balloon)
        public static ImageSource CreateBalloonIcon()
        {
            var group = new DrawingGroup();
            var balloon = new EllipseGeometry(new System.Windows.Point(20, 10), 8, 8);
            group.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(255, 220, 60)), new Pen(new SolidColorBrush(Color.FromRgb(200, 150, 0)), 1.5), balloon));

            var leader = new LineGeometry(new System.Windows.Point(6, 26), new System.Windows.Point(14, 16));
            group.Children.Add(new GeometryDrawing(null, new Pen(new SolidColorBrush(Color.FromRgb(255, 255, 255)), 1.5), leader));

            var dot = new EllipseGeometry(new System.Windows.Point(6, 26), 2, 2);
            group.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(255, 60, 60)), null, dot));
            return new DrawingImage(group);
        }

        // 12. Icon Xuất File DXF CNC (DXF Export)
        public static ImageSource CreateDxfExportIcon()
        {
            var group = new DrawingGroup();
            var docGeom = new RectangleGeometry(new System.Windows.Rect(5, 4, 16, 24), 2, 2);
            group.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(40, 45, 60)), new Pen(new SolidColorBrush(Color.FromRgb(120, 180, 255)), 1.2), docGeom));

            // Export arrow (Green)
            var arrow = Geometry.Parse("M 15 16 L 27 16 M 22 11 L 28 16 L 22 21");
            group.Children.Add(new GeometryDrawing(null, new Pen(new SolidColorBrush(Color.FromRgb(50, 230, 100)), 2.5), arrow));
            return new DrawingImage(group);
        }

        // 13. Icon Kiểm Tra Bản Vẽ (Drawing Inspector)
        public static ImageSource CreateDrawingCheckIcon()
        {
            var group = new DrawingGroup();
            var board = new RectangleGeometry(new System.Windows.Rect(5, 4, 18, 24), 2, 2);
            group.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(50, 50, 60)), new Pen(new SolidColorBrush(Color.FromRgb(160, 160, 180)), 1), board));

            var check = Geometry.Parse("M 10 16 L 14 20 L 26 8");
            group.Children.Add(new GeometryDrawing(null, new Pen(new SolidColorBrush(Color.FromRgb(50, 230, 100)), 2.5), check));
            return new DrawingImage(group);
        }

        // 14. Icon Scan-to-CAD (Mesh -> Solid)
        public static ImageSource CreateScanToSolidIcon()
        {
            var group = new DrawingGroup();
            var meshGeom = Geometry.Parse("M 4 22 L 14 26 L 12 12 Z M 12 12 L 14 26 L 20 18 Z");
            group.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromArgb(120, 0, 200, 255)), new Pen(new SolidColorBrush(Color.FromRgb(0, 220, 255)), 1.2), meshGeom));

            var arrowGeom = Geometry.Parse("M 15 14 L 21 14 M 19 11 L 22 14 L 19 17");
            group.Children.Add(new GeometryDrawing(null, new Pen(new SolidColorBrush(Color.FromRgb(255, 200, 0)), 1.8), arrowGeom));

            var topFace = Geometry.Parse("M 22 8 L 27 5 L 30 7 L 25 10 Z");
            var frontFace = Geometry.Parse("M 22 8 L 25 10 L 25 16 L 22 14 Z");
            var rightFace = Geometry.Parse("M 25 10 L 30 7 L 30 13 L 25 16 Z");

            group.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(100, 220, 100)), null, topFace));
            group.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(50, 170, 50)), null, frontFace));
            group.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(30, 130, 30)), null, rightFace));
            return new DrawingImage(group);
        }

        // 15. Icon Bồn Bể Áp Lực & Silo
        public static ImageSource CreatePressureVesselIcon()
        {
            var group = new DrawingGroup();
            var bodyGeom = new RectangleGeometry(new System.Windows.Rect(8, 10, 16, 12));
            group.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(70, 130, 200)), new Pen(new SolidColorBrush(Color.FromRgb(150, 200, 255)), 1), bodyGeom));

            var leftHead = Geometry.Parse("M 8 10 A 6 6 0 0 0 8 22 Z");
            group.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(50, 110, 180)), new Pen(new SolidColorBrush(Color.FromRgb(150, 200, 255)), 1), leftHead));

            var rightHead = Geometry.Parse("M 24 10 A 6 6 0 0 1 24 22 Z");
            group.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(50, 110, 180)), new Pen(new SolidColorBrush(Color.FromRgb(150, 200, 255)), 1), rightHead));

            var nozzleGeom = new RectangleGeometry(new System.Windows.Rect(14, 5, 4, 5));
            var flangeGeom = new RectangleGeometry(new System.Windows.Rect(12, 4, 8, 2));
            group.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(220, 180, 50)), null, nozzleGeom));
            group.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(240, 200, 70)), null, flangeGeom));
            return new DrawingImage(group);
        }

        // 16. Icon Trợ Lý AI
        public static ImageSource CreateAiAssistantIcon()
        {
            var group = new DrawingGroup();
            var circle = new EllipseGeometry(new System.Windows.Point(16, 16), 12, 12);
            group.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(120, 50, 200)), new Pen(new SolidColorBrush(Color.FromRgb(180, 120, 255)), 1.5), circle));

            var sparkleGeom = Geometry.Parse("M 16 6 L 18 13 L 25 15 L 18 17 L 16 24 L 14 17 L 7 15 L 14 13 Z");
            group.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(255, 240, 120)), null, sparkleGeom));
            return new DrawingImage(group);
        }
    }
}
