using Autodesk.AutoCAD.DatabaseServices;
using AutoCAD.Shared.Extensions;
using Cad.Contracts.ScanToCad;
using Cad.Geometry.ScanToCad;

namespace MeshToSolid.Core
{
    /// <summary>
    /// AutoCAD mesh adapter converting STL files (via Cad.Geometry.StlParser) and SubDMesh entities into TriangleMeshData.
    /// </summary>
    public static class MeshAdapter
    {
        public static TriangleMeshData FromStlFile(string filePath) => StlParser.ParseStlFile(filePath);

        public static TriangleMeshData FromSubDMesh(SubDMesh subDMesh)
        {
            var mesh = new TriangleMeshData();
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
                    mesh.Faces.Add(new TriangleFaceData(vertices[idx1].ToData(), vertices[idx2].ToData(), vertices[idx3].ToData()));
                }
                else if (vertexCount == 4)
                {
                    int idx1 = faceArray[i++];
                    int idx2 = faceArray[i++];
                    int idx3 = faceArray[i++];
                    int idx4 = faceArray[i++];
                    mesh.Faces.Add(new TriangleFaceData(vertices[idx1].ToData(), vertices[idx2].ToData(), vertices[idx3].ToData()));
                    mesh.Faces.Add(new TriangleFaceData(vertices[idx1].ToData(), vertices[idx3].ToData(), vertices[idx4].ToData()));
                }
                else
                {
                    int firstIdx = faceArray[i++];
                    int prevIdx = faceArray[i++];
                    for (int v = 2; v < vertexCount; v++)
                    {
                        int nextIdx = faceArray[i++];
                        mesh.Faces.Add(new TriangleFaceData(vertices[firstIdx].ToData(), vertices[prevIdx].ToData(), vertices[nextIdx].ToData()));
                        prevIdx = nextIdx;
                    }
                }
            }

            mesh.BoundingBox = subDMesh.GeometricExtents.ToData();
            return mesh;
        }
    }
}
