using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Cad.Contracts.Mechanical;

namespace MechanicalToolkit.Core
{
    public static class MotorControlEngine
    {
        private const string MotorLayer = "MECH_MOTOR_CTRL";

        public static ObjectId GenerateMotor(
            Database db, Transaction tr, MotorParams p, Point3d basePt, string groupTag = "")
        {
            if (p.Is3D)
            {
                Solid3d body;
                if (p.Type == MotorType.AcInduction)
                {
                    body = CadSolidPrimitives.MakeCylinder(p.FrameSize * 0.5, p.BodyLength,
                        new Point3d(p.BodyLength * 0.5, 0, p.FrameSize * 0.52), ExtrudeAxis.X);
                    var terminalBox = CadSolidPrimitives.MakeBox(p.BodyLength * 0.35, p.FrameSize * 0.45, p.FrameSize * 0.25,
                        new Point3d(p.BodyLength * 0.45, 0, p.FrameSize * 1.02));
                    var feet = CadSolidPrimitives.MakeBox(p.BodyLength * 0.7, p.FrameSize * 0.9, 14.0,
                        new Point3d(p.BodyLength * 0.5, 0, 7.0));
                    CadSolidPrimitives.Unite(body, terminalBox);
                    CadSolidPrimitives.Unite(body, feet);

                    var shaft = CadSolidPrimitives.MakeCylinder(p.ShaftDiameter * 0.5, p.ShaftLength,
                        new Point3d(p.BodyLength + p.ShaftLength * 0.5, 0, p.FrameSize * 0.52), ExtrudeAxis.X);
                    CadSolidPrimitives.Unite(body, shaft);
                }
                else
                {
                    // NEMA Stepper / Servo square body + flange + shaft
                    body = CadSolidPrimitives.MakeBox(p.BodyLength, p.FrameSize, p.FrameSize,
                        new Point3d(p.BodyLength * 0.5, 0, p.FrameSize * 0.5));
                    var flange = CadSolidPrimitives.MakeBox(8.0, p.FrameSize * 1.08, p.FrameSize * 1.08,
                        new Point3d(p.BodyLength - 4.0, 0, p.FrameSize * 0.5));
                    var pilot = CadSolidPrimitives.MakeCylinder(p.FrameSize * 0.35, 4.0,
                        new Point3d(p.BodyLength + 2.0, 0, p.FrameSize * 0.5), ExtrudeAxis.X);
                    var shaft = CadSolidPrimitives.MakeCylinder(p.ShaftDiameter * 0.5, p.ShaftLength,
                        new Point3d(p.BodyLength + p.ShaftLength * 0.5, 0, p.FrameSize * 0.5), ExtrudeAxis.X);
                    CadSolidPrimitives.Unite(body, flange);
                    CadSolidPrimitives.Unite(body, pilot);
                    CadSolidPrimitives.Unite(body, shaft);
                }

                body.TransformBy(Matrix3d.Displacement(basePt.GetAsVector()));
                return CadSolidPrimitives.SavePart(
                    db, tr, body, MotorLayer, 150,
                    $"Motor_{p.Type}",
                    $"Động cơ {p.SpecName}",
                    p, groupTag);
            }

            var box = CadSolidPrimitives.MakeBox(p.BodyLength, p.FrameSize, 1.0, new Point3d(basePt.X + p.BodyLength * 0.5, basePt.Y, basePt.Z));
            return CadSolidPrimitives.SavePart(db, tr, box, MotorLayer, 150, $"Motor2D_{p.Type}", $"Động cơ 2D {p.SpecName}", p, groupTag);
        }

        public static ObjectId GenerateSensor(
            Database db, Transaction tr, SensorParams p, Point3d basePt, string groupTag = "")
        {
            if (p.Is3D)
            {
                Solid3d sensor;
                if (p.IsLimitSwitch)
                {
                    sensor = CadSolidPrimitives.MakeBox(30.0, 28.0, 56.0, new Point3d(0, 0, 28.0));
                    var arm = CadSolidPrimitives.MakeBox(6.0, 6.0, 32.0, new Point3d(0, 18.0, 62.0));
                    var roller = CadSolidPrimitives.MakeCylinder(8.0, 10.0, new Point3d(0, 18.0, 78.0), ExtrudeAxis.X);
                    CadSolidPrimitives.Unite(sensor, arm);
                    CadSolidPrimitives.Unite(sensor, roller);
                }
                else
                {
                    sensor = CadSolidPrimitives.MakeCylinder(p.Diameter * 0.5, p.Length,
                        new Point3d(0, 0, p.Length * 0.5));
                    if (p.IncludeBracket)
                    {
                        var bracket = CadSolidPrimitives.MakeBox(p.Diameter * 2.2, p.Diameter * 1.8, 4.0,
                            new Point3d(0, 0, p.Length * 0.4));
                        CadSolidPrimitives.Unite(sensor, bracket);
                    }
                }

                sensor.TransformBy(Matrix3d.Displacement(basePt.GetAsVector()));
                return CadSolidPrimitives.SavePart(
                    db, tr, sensor, MotorLayer, 2,
                    p.IsLimitSwitch ? "LimitSwitch" : "ProximitySensor",
                    $"Cảm biến {p.SpecName}",
                    p, groupTag);
            }

            var c = new Circle(basePt, Vector3d.ZAxis, p.Diameter * 0.5);
            return CadSolidPrimitives.SavePart(db, tr, c, MotorLayer, 2, "Sensor2D", $"Cảm biến 2D {p.SpecName}", p, groupTag);
        }

        public static ObjectId GenerateControlModule(
            Database db, Transaction tr, ControlModuleParams p, Point3d basePt, string groupTag = "")
        {
            if (p.Is3D)
            {
                var body = CadSolidPrimitives.MakeBox(p.Width, p.Depth, p.Height,
                    new Point3d(p.Width * 0.5, p.Depth * 0.5, p.Height * 0.5));

                if (p.IsPushButtonBox)
                {
                    int btns = System.Math.Max(1, p.ButtonCount);
                    double step = p.Width / (btns + 1);
                    for (int i = 0; i < btns; i++)
                    {
                        var btn = CadSolidPrimitives.MakeCylinder(11.0, 12.0,
                            new Point3d((i + 1) * step, p.Depth * 0.5, p.Height + 6.0));
                        CadSolidPrimitives.Unite(body, btn);
                    }
                }

                body.TransformBy(Matrix3d.Displacement(basePt.GetAsVector()));
                return CadSolidPrimitives.SavePart(
                    db, tr, body, MotorLayer, 253,
                    p.IsPushButtonBox ? "PushButtonBox" : "PlcModule",
                    p.SpecName,
                    p, groupTag);
            }

            var pl = new Polyline();
            pl.AddVertexAt(0, new Point2d(basePt.X, basePt.Y), 0, 0, 0);
            pl.AddVertexAt(1, new Point2d(basePt.X + p.Width, basePt.Y), 0, 0, 0);
            pl.AddVertexAt(2, new Point2d(basePt.X + p.Width, basePt.Y + p.Depth), 0, 0, 0);
            pl.AddVertexAt(3, new Point2d(basePt.X, basePt.Y + p.Depth), 0, 0, 0);
            pl.Closed = true;
            return CadSolidPrimitives.SavePart(db, tr, pl, MotorLayer, 253, "ControlModule2D", p.SpecName, p, groupTag);
        }
    }
}
