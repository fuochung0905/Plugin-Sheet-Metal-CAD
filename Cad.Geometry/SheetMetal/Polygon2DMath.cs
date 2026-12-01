using System.Collections.Generic;
using Cad.Contracts.Common;

namespace Cad.Geometry.SheetMetal
{
    public static class Polygon2DMath
    {
        public static bool IsPointInPolygon(Point2Data pt, IReadOnlyList<Point2Data> polygon)
        {
            int n = polygon.Count;
            bool inside = false;
            for (int i = 0, j = n - 1; i < n; j = i++)
            {
                var vi = polygon[i];
                var vj = polygon[j];

                if (((vi.Y > pt.Y) != (vj.Y > pt.Y)) &&
                    (pt.X < (vj.X - vi.X) * (pt.Y - vi.Y) / (vj.Y - vi.Y + 1e-12) + vi.X))
                {
                    inside = !inside;
                }
            }
            return inside;
        }
    }
}
