using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Cad.Contracts.Common;
using Cad.Contracts.ScanToCad;

namespace Cad.Geometry.ScanToCad
{
    public static class StlParser
    {
        public static TriangleMeshData ParseStlFile(string filePath)
        {
            using var stream = File.OpenRead(filePath);
            using var reader = new BinaryReader(stream);

            if (stream.Length > 84)
            {
                byte[] header = reader.ReadBytes(80);
                string headerStr = Encoding.ASCII.GetString(header);

                if (headerStr.TrimStart().StartsWith("solid", StringComparison.OrdinalIgnoreCase))
                {
                    stream.Seek(0, SeekOrigin.Begin);
                    using var textReader = new StreamReader(stream, Encoding.ASCII, detectEncodingFromByteOrderMarks: true, bufferSize: 1024, leaveOpen: true);
                    _ = textReader.ReadLine();
                    string? line2 = textReader.ReadLine();
                    if (line2 != null && line2.TrimStart().StartsWith("facet", StringComparison.OrdinalIgnoreCase))
                    {
                        stream.Seek(0, SeekOrigin.Begin);
                        return ParseAsciiStl(stream);
                    }
                }

                stream.Seek(80, SeekOrigin.Begin);
                uint triangleCount = reader.ReadUInt32();
                return ParseBinaryStl(reader, triangleCount);
            }

            return new TriangleMeshData();
        }

        private static TriangleMeshData ParseBinaryStl(BinaryReader reader, uint count)
        {
            var mesh = new TriangleMeshData();
            var ext = new BoundingBox3Data();

            for (uint i = 0; i < count; i++)
            {
                _ = reader.ReadSingle();
                _ = reader.ReadSingle();
                _ = reader.ReadSingle();

                var p1 = new Point3Data(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                var p2 = new Point3Data(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                var p3 = new Point3Data(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());

                reader.ReadUInt16();

                mesh.Faces.Add(new TriangleFaceData(p1, p2, p3));

                ext = i == 0 ? new BoundingBox3Data(p1, p1) : ext;
                ext = ext.Expand(p1).Expand(p2).Expand(p3);
            }

            mesh.BoundingBox = ext;
            return mesh;
        }

        public static TriangleMeshData ParseAsciiStl(Stream stream)
        {
            var mesh = new TriangleMeshData();
            using var reader = new StreamReader(stream);
            string? line;
            var currentVertices = new List<Point3Data>();
            bool hasExtents = false;
            var ext = new BoundingBox3Data();

            while ((line = reader.ReadLine()) != null)
            {
                string trimmed = line.Trim();
                if (trimmed.StartsWith("vertex", StringComparison.OrdinalIgnoreCase))
                {
                    var parts = trimmed.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length >= 4 &&
                        double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double x) &&
                        double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out double y) &&
                        double.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out double z))
                    {
                        var pt = new Point3Data(x, y, z);
                        currentVertices.Add(pt);

                        if (!hasExtents)
                        {
                            ext = new BoundingBox3Data(pt, pt);
                            hasExtents = true;
                        }
                        else
                        {
                            ext = ext.Expand(pt);
                        }
                    }
                }
                else if (trimmed.StartsWith("endfacet", StringComparison.OrdinalIgnoreCase))
                {
                    if (currentVertices.Count >= 3)
                    {
                        mesh.Faces.Add(new TriangleFaceData(currentVertices[0], currentVertices[1], currentVertices[2]));
                    }
                    currentVertices.Clear();
                }
            }

            mesh.BoundingBox = ext;
            return mesh;
        }
    }
}
