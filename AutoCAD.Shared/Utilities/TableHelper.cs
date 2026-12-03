using System;
using System.Collections.Generic;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using AutoCAD.Shared.Extensions;

namespace AutoCAD.Shared.Utils
{
    public static class TableHelper
    {
        public static ObjectId CreateTable(
            Database db,
            Transaction tr,
            Point3d insertPoint,
            string title,
            string[] headers,
            List<string[]> rows,
            double textHeight = 3.5,
            double rowHeight = 8.0,
            double columnWidth = 40.0,
            bool inCurrentSpace = false)
        {
            int numRows = rows.Count + 2; // Title + Header + Data
            int numCols = headers.Length;

            var table = new Table();
            table.SetDatabaseDefaults(db);
            table.TableStyle = db.Tablestyle;
            table.Position = insertPoint;

            table.SetSize(numRows, numCols);
            table.SetRowHeight(rowHeight);
            table.SetColumnWidth(columnWidth);

            // Title
            table.Cells[0, 0].TextString = title;
            table.Cells[0, 0].TextHeight = textHeight * 1.4;
            table.Cells[0, 0].Alignment = CellAlignment.MiddleCenter;

            // Headers
            for (int c = 0; c < numCols; c++)
            {
                var cell = table.Cells[1, c];
                cell.TextString = headers[c];
                cell.TextHeight = textHeight * 1.1;
                cell.Alignment = CellAlignment.MiddleCenter;
            }

            // Data Rows
            for (int r = 0; r < rows.Count; r++)
            {
                var rowData = rows[r];
                for (int c = 0; c < numCols && c < rowData.Length; c++)
                {
                    var cell = table.Cells[r + 2, c];
                    cell.TextString = rowData[c];
                    cell.TextHeight = textHeight;
                    cell.Alignment = (c == 0 || c == 1) ? CellAlignment.MiddleLeft : CellAlignment.MiddleRight;
                }
            }

            table.GenerateLayout();
            return inCurrentSpace ? db.AppendToCurrentSpace(tr, table) : db.AppendToModelSpace(tr, table);
        }
    }
}
