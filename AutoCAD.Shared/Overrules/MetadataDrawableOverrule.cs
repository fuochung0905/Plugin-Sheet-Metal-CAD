using System;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.GraphicsInterface;
using Autodesk.AutoCAD.Runtime;
using AutoCAD.Shared.Persistence;

namespace AutoCAD.Shared.Overrules
{
    /// <summary>
    /// Pure C# DrawableOverrule rendering lightweight visual markers on entities tagged with MASTER_CAD_TAG,
    /// replacing C++ custom entity drawing while keeping standard DWG entities intact.
    /// </summary>
    public sealed class MetadataDrawableOverrule : DrawableOverrule
    {
        private static MetadataDrawableOverrule? _instance;
        private static bool _isEnabled;

        public static bool IsEnabled => _isEnabled;

        public static bool Toggle()
        {
            if (_isEnabled)
                Disable();
            else
                Enable();
            return _isEnabled;
        }

        public static void Enable()
        {
            if (_isEnabled) return;

            _instance ??= new MetadataDrawableOverrule();
            _instance.SetXDataFilter(XRecordMetadataHelper.RegAppName);
            AddOverrule(RXObject.GetClass(typeof(Entity)), _instance, true);
            Overruling = true;
            _isEnabled = true;
        }

        public static void Disable()
        {
            if (!_isEnabled || _instance == null) return;

            RemoveOverrule(RXObject.GetClass(typeof(Entity)), _instance);
            _isEnabled = false;
        }

        public override bool WorldDraw(Drawable drawable, WorldDraw wd)
        {
            bool baseResult = base.WorldDraw(drawable, wd);

            if (drawable is Entity ent && !ent.IsErased)
            {
                try
                {
                    var ext = ent.GeometricExtents;
                    var center = new Point3d(
                        (ext.MinPoint.X + ext.MaxPoint.X) * 0.5,
                        (ext.MinPoint.Y + ext.MaxPoint.Y) * 0.5,
                        (ext.MinPoint.Z + ext.MaxPoint.Z) * 0.5);

                    double markerSize = Math.Max(4.0, Math.Min(ext.MaxPoint.X - ext.MinPoint.X, ext.MaxPoint.Y - ext.MinPoint.Y) * 0.05);
                    wd.SubEntityTraits.Color = 4; // Cyan badge
                    wd.Geometry.Circle(center, markerSize, Vector3d.ZAxis);
                }
                catch (System.Exception swallowedException)
                {
                    AutoCAD.Shared.Utils.ErrorLog.Write("MetadataDrawableOverrule", swallowedException);
                    // Ignore entities without valid GeometricExtents
                }
            }

            return baseResult;
        }
    }
}
