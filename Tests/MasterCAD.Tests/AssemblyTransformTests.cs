using Cad.Contracts.Common;
using Cad.Geometry.Mechanical;
using Xunit;

namespace MasterCAD.Tests
{
    public class AssemblyTransformTests
    {
        private static void AssertPoint(RoutePoint expected, RoutePoint actual) => Assert.True((expected - actual).Length < 1e-6, $"{expected} ≠ {actual}");

        [Fact]
        public void FaceToFacePutsFacesTogetherWithOppositeNormals()
        {
            // Mặt đáy của khối (z = 0, pháp tuyến từ 3 điểm = +Z) áp lên mặt trên của tấm (z = 10)
            var transform = AssemblyTransforms.FaceToFace(new(0, 0, 0), new(10, 0, 0), new(0, 10, 0),
                                                          new(100, 0, 10), new(110, 0, 10), new(100, 10, 10), offset: 2);
            AssertPoint(new RoutePoint(100, 0, 12), AssemblyTransforms.Apply(transform, new(0, 0, 0)));
            var movedNormal = AssemblyTransforms.ApplyToVector(transform, new(0, 0, 1));
            AssertPoint(new RoutePoint(0, 0, -1), movedNormal);                      // pháp tuyến ngược mặt đích
            Assert.True(PartSyncEvaluator.MatricesEqual(PartSyncEvaluator.Multiply(transform, PartSyncEvaluator.InvertAffine(transform)), AssemblyTransforms.Identity()));
        }

        [Fact]
        public void CoaxialAlignsAxesAndOffset()
        {
            // Trục chi tiết theo X qua gốc → trục đích theo Z qua (50, 50, 0), dời 5 dọc trục
            var transform = AssemblyTransforms.Coaxial(new(0, 0, 0), new(1, 0, 0), new(50, 50, 0), new(50, 50, 20), 5);
            AssertPoint(new RoutePoint(50, 50, 5), AssemblyTransforms.Apply(transform, new(0, 0, 0)));
            AssertPoint(new RoutePoint(50, 50, 15), AssemblyTransforms.Apply(transform, new(10, 0, 0)));
            var reversed = AssemblyTransforms.Coaxial(new(0, 0, 0), new(1, 0, 0), new(0, 0, 0), new(-1, 0, 0));
            AssertPoint(new RoutePoint(1, 0, 0), AssemblyTransforms.Apply(AssemblyTransforms.Coaxial(new(0, 0, 0), new(1, 0, 0), new(0, 0, 0), new(1, 0, 0)), new(1, 0, 0)));
            AssertPoint(new RoutePoint(-1, 0, 0), AssemblyTransforms.Apply(reversed, new(1, 0, 0)));
        }

        [Fact]
        public void MirrorOfBlockKeepsPositiveDeterminant()
        {
            var reflection = AssemblyTransforms.Reflection(new(100, 0, 0), new(1, 0, 0));          // mặt x = 100
            AssertPoint(new RoutePoint(150, 5, 0), AssemblyTransforms.Apply(reflection, new(50, 5, 0)));
            var boltTransform = AssemblyTransforms.RotationAboutAxis(new(0, 0, 0), new(0, 0, 1), 0.3);
            boltTransform[3] = 40; boltTransform[7] = 10; boltTransform[11] = 5;
            var mirrored = AssemblyTransforms.MirrorKeepingHandedness(reflection, boltTransform);
            Assert.True(Determinant3(mirrored) > 0);                                              // vẫn ren phải
            AssertPoint(new RoutePoint(160, 10, 5), AssemblyTransforms.Apply(mirrored, new(0, 0, 0)));   // gốc block đối xứng đúng chỗ
            AssertPoint(AssemblyTransforms.ApplyToVector(PartSyncEvaluator.Multiply(reflection, boltTransform), new(0, 0, 1)),
                        AssemblyTransforms.ApplyToVector(mirrored, new(0, 0, 1)));              // trục bu lông (Z cục bộ) đúng hướng
        }

        [Fact]
        public void ArraysProduceExpectedPositions()
        {
            var polar = AssemblyTransforms.PolarArray(new(0, 0, 0), new(0, 0, 1), 4, 360);
            Assert.Equal(3, polar.Count);
            AssertPoint(new RoutePoint(0, 50, 0), AssemblyTransforms.Apply(polar[0], new(50, 0, 0)));
            AssertPoint(new RoutePoint(-50, 0, 0), AssemblyTransforms.Apply(polar[1], new(50, 0, 0)));
            var partial = AssemblyTransforms.PolarArray(new(0, 0, 0), new(0, 0, 1), 3, 90);
            AssertPoint(new RoutePoint(0, 50, 0), AssemblyTransforms.Apply(partial[1], new(50, 0, 0)));

            var grid = AssemblyTransforms.RectangularArray(new(1, 0, 0), 3, 100, new(0, 1, 0), 2, 50);
            Assert.Equal(5, grid.Count);
            AssertPoint(new RoutePoint(200, 50, 0), AssemblyTransforms.Apply(grid[4], new(0, 0, 0)));
        }

        [Fact]
        public void ArrayCopyKeepsParentAndAssembly()
        {
            var plate = new MechanicalPartMeta { PartId = "P" };
            PartHierarchy.Inherit(plate, null, "FRM-1");
            var hole = new MechanicalPartMeta { PartId = "H" };
            PartHierarchy.Inherit(hole, plate);
            var bolt = new MechanicalPartMeta { PartId = "B" };
            PartHierarchy.Inherit(bolt, hole);
            var copies = PartHierarchy.RemapForCopy(new[] { hole, bolt }, "H", detachFromOutside: false);
            Assert.Equal("P", copies[0].ParentId);                 // lỗ mới vẫn thuộc tấm cũ
            Assert.Equal(copies[0].PartId, copies[1].ParentId);
            Assert.All(copies, copy => Assert.Equal("FRM-1", copy.RootAssemblyId));
        }

        private static double Determinant3(double[] matrix) =>
            matrix[0] * (matrix[5] * matrix[10] - matrix[6] * matrix[9]) - matrix[1] * (matrix[4] * matrix[10] - matrix[6] * matrix[8]) + matrix[2] * (matrix[4] * matrix[9] - matrix[5] * matrix[8]);
    }
}
