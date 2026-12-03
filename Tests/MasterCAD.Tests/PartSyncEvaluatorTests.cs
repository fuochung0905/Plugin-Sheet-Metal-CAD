using Cad.Contracts.Common;
using Xunit;

namespace MasterCAD.Tests
{
    public class PartSyncEvaluatorTests
    {
        private static double[] Translation(double x, double y, double z) => new double[] { 1, 0, 0, x, 0, 1, 0, y, 0, 0, 1, z, 0, 0, 0, 1 };
        private static double[] RotationZ(double degrees, double x, double y)
        {
            double radians = degrees * Math.PI / 180, cosine = Math.Cos(radians), sine = Math.Sin(radians);
            return new double[] { cosine, -sine, 0, x, sine, cosine, 0, y, 0, 0, 1, 0, 0, 0, 0, 1 };
        }
        private static readonly double[] Size = { 100, 50, 20 };

        [Fact]
        public void UnchangedParentIsInSync()
        {
            Assert.Null(PartSyncEvaluator.Evaluate(Translation(0, 0, 0), Size, Translation(0, 0, 0), Size, Translation(10, 0, 0), Translation(10, 0, 0)));
        }

        [Fact]
        public void ParentMovedAloneMakesChildDirty()
        {
            Assert.NotNull(PartSyncEvaluator.Evaluate(Translation(200, 0, 0), Size, Translation(0, 0, 0), Size, Translation(10, 0, 0), Translation(10, 0, 0)));
        }

        [Fact]
        public void ParentAndChildMovedTogetherStayInSync()
        {
            Assert.Null(PartSyncEvaluator.Evaluate(Translation(200, 5, 0), Size, Translation(0, 0, 0), Size, Translation(210, 5, 0), Translation(10, 0, 0)));
            // Xoay cả cụm 90° quanh gốc: con tại (10,0) → (0,10)
            Assert.Null(PartSyncEvaluator.Evaluate(RotationZ(90, 0, 0), Size, Translation(0, 0, 0), Size, RotationZ(90, 0, 10), Translation(10, 0, 0)));
        }

        [Fact]
        public void ChildMovedAloneIsIntentional()
        {
            Assert.Null(PartSyncEvaluator.Evaluate(Translation(0, 0, 0), Size, Translation(0, 0, 0), Size, Translation(50, 0, 0), Translation(10, 0, 0)));
        }

        [Fact]
        public void UndoOfParentMoveClearsDirtyAutomatically()
        {
            // Sau UNDO, cha trở lại đúng vị trí lúc đồng bộ → không còn lệch, không cần ghi gì
            var frameAtSync = Translation(0, 0, 0);
            Assert.NotNull(PartSyncEvaluator.Evaluate(Translation(300, 0, 0), Size, frameAtSync, Size, Translation(10, 0, 0), Translation(10, 0, 0)));
            Assert.Null(PartSyncEvaluator.Evaluate(Translation(0, 0, 0), Size, frameAtSync, Size, Translation(10, 0, 0), Translation(10, 0, 0)));
        }

        [Fact]
        public void ParentResizedIsReported()
        {
            Assert.Equal("cấu kiện cha đã đổi kích thước",
                PartSyncEvaluator.Evaluate(Translation(0, 0, 0), new double[] { 120, 50, 20 }, Translation(0, 0, 0), Size, Translation(10, 0, 0), Translation(10, 0, 0)));
        }

        [Fact]
        public void AffineInverseRoundTrips()
        {
            var matrix = PartSyncEvaluator.Multiply(RotationZ(37, 12, -4), Translation(3, 7, 9));
            var identity = PartSyncEvaluator.Multiply(matrix, PartSyncEvaluator.InvertAffine(matrix));
            Assert.True(PartSyncEvaluator.MatricesEqual(identity, Translation(0, 0, 0)));
        }

        [Fact]
        public void LegacyDataWithoutSyncIsIgnored()
        {
            Assert.Null(PartSyncEvaluator.Evaluate(Translation(1, 0, 0), Size, Array.Empty<double>(), Size, Translation(0, 0, 0), Array.Empty<double>()));
        }
    }
}
