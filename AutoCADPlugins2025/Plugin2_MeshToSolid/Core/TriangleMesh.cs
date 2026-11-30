using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;

namespace MeshToSolid.Core
{
    public struct TriangleFace
    {
        public Point3d V1;
        public Point3d V2;
        public Point3d V3;
        public Vector3d Normal;
        public Point3d Centroid;
        public double Area;

        public TriangleFace(Point3d v1, Point3d v2, Point3d v3)
        {
            V1 = v1;
            V2 = v2;
            V3 = v3;
            Centroid = new Point3d((v1.X + v2.X + v3.X) / 3.0, (v1.Y + v2.Y + v3.Y) / 3.0, (v1.Z + v2.Z + v3.Z) / 3.0);

            var edge1 = v2 - v1;
            var edge2 = v3 - v1;
            var cross = edge1.CrossProduct(edge2);
            double length = cross.Length;
            Area = 0.5 * length;

            if (length > 1e-9)
            {
                Normal = cross.GetNormal();
            }
            else
            {
                Normal = Vector3d.ZAxis;
            }
        }
    }

    public class TriangleMesh
    {
        public List<Point3d> Vertices { get; set; } = new();
        public List<TriangleFace> Faces { get; set; } = new();
        public Extents3d BoundingBox { get; set; }

        public static TriangleMesh FromStlFile(string filePath)
        {
            using var stream = File.OpenRead(filePath);
            using var reader = new BinaryReader(stream);

            // Check if ASCII or Binary:
            // Standard STL binary header is 80 bytes + 4 bytes UINT32 triangle count
            if (stream.Length > 84)
            {
                byte[] header = reader.ReadBytes(80);
                string headerStr = Encoding.ASCII.GetString(header);

                // Most ASCII files start with "solid"
                if (headerStr.TrimStart().StartsWith("solid", StringComparison.OrdinalIgnoreCase))
                {
                    stream.Seek(0, SeekOrigin.Begin);
                    using var textReader = new StreamReader(stream);
                    string? firstFewLines = textReader.ReadLine();
                    string? line2 = textReader.ReadLine();
                    if (line2 != null && line2.TrimStart().StartsWith("facet", StringComparison.OrdinalIgnoreCase))
                    {
                        // True ASCII STL
                        stream.Seek(0, SeekOrigin.Begin);
                        return ParseAsciiStl(stream);
                    }
                    // Else treat as binary with "solid" in header
                }

                // Parse Binary STL
                stream.Seek(80, SeekOrigin.Begin);
                uint triangleCount = reader.ReadUInt32();
                return ParseBinaryStl(reader, triangleCount);
            }

            return new TriangleMesh();
        }

        private static TriangleMesh ParseBinaryStl(BinaryReader reader, uint count)
        {
            var mesh = new TriangleMesh();
            var ext = new Extents3d();

            for (uint i = 0; i < count; i++)
            {
                // Normal (3 floats)
                float nx = reader.ReadSingle();
                float ny = reader.ReadSingle();
                float nz = reader.ReadSingle();

                // Vertex 1
                float v1x = reader.ReadSingle();
                float v1y = reader.ReadSingle();
                float v1z = reader.ReadSingle();
                var p1 = new Point3d(v1x, v1y, v1z);

                // Vertex 2
                float v2x = reader.ReadSingle();
                float v2y = reader.ReadSingle();
                float v2z = reader.ReadSingle();
                var p2 = new Point3d(v2x, v2y, v2z);

                // Vertex 3
                float v3x = reader.ReadSingle();
                float v3y = reader.ReadSingle();
                float v3z = reader.ReadSingle();
                var p3 = new Point3d(v3x, v3y, v3z);

                // Attribute byte count (2 bytes)
                reader.ReadUInt16();

                var face = new TriangleFace(p1, p2, p3);
                mesh.Faces.Add(face);

                if (i == 0)
                {
                    ext = new Extents3d(p1, p1);
                }
                ext.AddPoint(p1);
                ext.AddPoint(p2);
                ext.AddPoint(p3);
            }

            mesh.BoundingBox = ext;
            return mesh;
        }

        private static TriangleMesh ParseAsciiStl(Stream stream)
        {
            var mesh = new TriangleMesh();
            using var reader = new StreamReader(stream);
            string? line;
            var currentVertices = new List<Point3d>();
            bool hasExtents = false;
            var ext = new Extents3d();

            while ((line = reader.ReadLine()) != null)
            {
                string trimmed = line.Trim();
                if (trimmed.StartsWith("vertex", StringComparison.OrdinalIgnoreCase))
                {
                    var parts = trimmed.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length >= 4 &&
                        double.TryParse(parts[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double x) &&
                        double.TryParse(parts[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double y) &&
                        double.TryParse(parts[3], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double z))
                    {
                        var pt = new Point3d(x, y, z);
                        currentVertices.Add(pt);

                        if (!hasExtents)
                        {
                            ext = new Extents3d(pt, pt);
                            hasExtents = true;
                        }
                        else
                        {
                            ext.AddPoint(pt);
                        }
                    }
                }
                else if (trimmed.StartsWith("endfacet", StringComparison.OrdinalIgnoreCase))
                {
                    if (currentVertices.Count >= 3)
                    {
                        mesh.Faces.Add(new TriangleFace(currentVertices[0], currentVertices[1], currentVertices[2]));
                    }
                    currentVertices.Clear();
                }
            }

            mesh.BoundingBox = ext;
            return mesh;
        }

        public static TriangleMesh FromSubDMesh(SubDMesh subDMesh)
        {
            var mesh = new TriangleMesh();
            var vertices = subDMesh.Vertices;
            var faceArray = subDMesh.FaceArray;

            int i = 0;
            while (i < faceArray.Count)
            {
                int vertexCount = faceArray[i++];
                if (vertexCount == 3)
                {
                    int idx1 = faceArray[i++];
                    int idx2 = faceArray[i++];
                    int idx3 = faceArray[i++];

                    var face = new TriangleFace(vertices[idx1], vertices[idx2], vertices[idx3]);
                    mesh.Faces.Add(face);
                }
                else if (vertexCount == 4)
                {
                    // Split quad into two triangles
                    int idx1 = faceArray[i++];
                    int idx2 = faceArray[i++];
                    int idx3 = faceArray[i++];
                    int idx4 = faceArray[i++];

                    mesh.Faces.Add(new TriangleFace(vertices[idx1], vertices[idx2], vertices[idx3]));
                    mesh.Faces.Add(new TriangleFace(vertices[idx1], vertices[idx3], vertices[idx4]));
                }
                else
                {
                    // Fan triangulation
                    int firstIdx = faceArray[i++];
                    int prevIdx = faceArray[i++];
                    for (int v = 2; v < vertexCount; v++)
                    {
                        int nextIdx = faceArray[i++];
                        mesh.Faces.Add(new TriangleFace(vertices[firstIdx], vertices[prevIdx], vertices[nextIdx]));
                        prevIdx = nextIdx;
                    }
                }
            }

            mesh.BoundingBox = subDMesh.GeometricExtents;
            return mesh;
        }
    }
}
