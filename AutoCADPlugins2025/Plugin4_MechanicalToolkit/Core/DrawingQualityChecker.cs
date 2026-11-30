using System;
using System.Collections.Generic;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using AutoCAD.Shared.Extensions;
using AutoCAD.Shared.Utils;

namespace MechanicalToolkit.Core
{
    public class QualityReport
    {
        public int TotalInspected { get; set; }
        public int DuplicateCount { get; set; }
        public int OpenProfileCount { get; set; }
        public int ZeroLayerCount { get; set; }
        public List<string> Findings { get; set; } = new();
    }

    public static class DrawingQualityChecker
    {
        public static QualityReport InspectDrawing(Database db, Transaction tr, IEnumerable<ObjectId> selectedIds)
        {
            var report = new QualityReport();
            var lines = new List<Line>();
            var plines = new List<Polyline>();

            foreach (var id in selectedIds)
            {
                var ent = tr.GetForRead<Entity>(id);
                if (ent == null) continue;
                report.TotalInspected++;

                if (ent.Layer == "0")
                {
                    report.ZeroLayerCount++;
                }

                if (ent is Line line)
                {
                    lines.Add(line);
                }
                else if (ent is Polyline pline)
                {
                    plines.Add(pline);
                    if (!pline.Closed && pline.StartPoint.DistanceTo(pline.EndPoint) > 0.05)
                    {
                        report.OpenProfileCount++;
                        report.Findings.Add($"[Nét hở / Open Profile] Polyline ID={pline.ObjectId.Handle}: Điểm đầu cách điểm cuối {pline.StartPoint.DistanceTo(pline.EndPoint):F2}mm");
                    }
                }
            }

            // Detect duplicates among lines
            for (int i = 0; i < lines.Count; i++)
            {
                for (int j = i + 1; j < lines.Count; j++)
                {
                    var l1 = lines[i];
                    var l2 = lines[j];

                    if (IsDuplicateLine(l1, l2))
                    {
                        report.DuplicateCount++;
                        report.Findings.Add($"[Trùng lặp / Duplicate] Nét trùng giữa Handle={l1.ObjectId.Handle} và Handle={l2.ObjectId.Handle}");
                    }
                }
            }

            if (report.ZeroLayerCount > 0)
            {
                report.Findings.Add($"[Quy chuẩn Layer] Phát hiện {report.ZeroLayerCount} đối tượng đang vẽ trên Layer '0' mặc định.");
            }

            return report;
        }

        private static bool IsDuplicateLine(Line l1, Line l2, double tol = 0.05)
        {
            bool matchDirect = l1.StartPoint.DistanceTo(l2.StartPoint) <= tol && l1.EndPoint.DistanceTo(l2.EndPoint) <= tol;
            bool matchReverse = l1.StartPoint.DistanceTo(l2.EndPoint) <= tol && l1.EndPoint.DistanceTo(l2.StartPoint) <= tol;
            return matchDirect || matchReverse;
        }
    }
}
