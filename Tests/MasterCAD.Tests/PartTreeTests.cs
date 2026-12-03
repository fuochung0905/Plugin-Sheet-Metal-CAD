using System.Text.Json;
using Cad.Contracts.Common;
using Xunit;

namespace MasterCAD.Tests
{
    public class PartTreeTests
    {
        private static (PartTree<int> Tree, MechanicalPartMeta Frame, MechanicalPartMeta Accessory, MechanicalPartMeta Legacy) BuildSample()
        {
            var frame = new MechanicalPartMeta { PartId = "F", Category = "FrameMember" };
            PartHierarchy.Inherit(frame, null, "FRM-1");
            var accessory = new MechanicalPartMeta { PartId = "A" };
            PartHierarchy.Inherit(accessory, frame);
            var bolt = new MechanicalPartMeta { PartId = "B" };
            PartHierarchy.Inherit(bolt, accessory);
            var legacy = new MechanicalPartMeta { PartId = "L", ParentId = "B" };
            var orphan = new MechanicalPartMeta { PartId = "O", ParentId = "ZZZ" };
            var cycleFirst = new MechanicalPartMeta { PartId = "C1", ParentId = "C2" };
            var cycleSecond = new MechanicalPartMeta { PartId = "C2", ParentId = "C1" };
            var duplicate = new MechanicalPartMeta { PartId = "A" };
            var tree = new PartTree<int>(new[] { (1, frame), (2, accessory), (3, bolt), (4, legacy), (5, orphan), (6, cycleFirst), (7, cycleSecond), (8, duplicate) });
            return (tree, frame, accessory, legacy);
        }

        [Fact]
        public void InheritAssignsAssemblyChain()
        {
            var sample = BuildSample();
            Assert.Equal("FRM-1", sample.Accessory.AssemblyId);
            Assert.Equal("FRM-1", sample.Accessory.RootAssemblyId);
        }

        [Fact]
        public void TreeQueriesAreRobust()
        {
            var sample = BuildSample();
            Assert.Single(sample.Tree.GetDirectChildren("F"));
            Assert.Equal(new[] { "A", "B", "L" }, sample.Tree.GetDescendants("F").Select(node => node.Meta.PartId));
            Assert.Equal("FRM-1", sample.Legacy.RootAssemblyId);
            Assert.Contains(sample.Tree.Orphans, node => node.Meta.PartId == "O");
            Assert.Single(sample.Tree.GetDescendants("C1"));
            Assert.Single(sample.Tree.DuplicatePartIds);
        }

        [Fact]
        public void OldJsonStillReadable()
        {
            var old = JsonSerializer.Deserialize<MechanicalPartMeta>("{\"PartId\":\"x\",\"Category\":\"Shaft\",\"LengthMm\":250}")!;
            Assert.Equal(1, old.Qty);
            Assert.Equal(250, old.EffectiveCutLengthMm);
            Assert.False(old.IsDirty);
            Assert.DoesNotContain("EffectiveCut", JsonSerializer.Serialize(old));
        }

        [Fact]
        public void RemapForCopyKeepsInternalLinksAndDetachesRoot()
        {
            var root = new MechanicalPartMeta { PartId = "R", ParentId = "OUTSIDE" };
            PartHierarchy.Inherit(root, null, "FRM-abc");
            root.ParentId = "OUTSIDE";
            var child = new MechanicalPartMeta { PartId = "C" };
            PartHierarchy.Inherit(child, root);
            var grandChild = new MechanicalPartMeta { PartId = "G" };
            PartHierarchy.Inherit(grandChild, child, "BLT-1");
            grandChild.IsDirty = true;

            var copies = PartHierarchy.RemapForCopy(new[] { root, child, grandChild }, "R");

            Assert.All(copies, copy => Assert.DoesNotContain(copy.PartId, new[] { "R", "C", "G" }));
            Assert.Equal(string.Empty, copies[0].ParentId);
            Assert.Equal(copies[0].PartId, copies[1].ParentId);
            Assert.Equal(copies[1].PartId, copies[2].ParentId);
            Assert.NotEqual("FRM-abc", copies[0].AssemblyId);
            Assert.StartsWith("FRM-", copies[0].AssemblyId);
            Assert.Equal(copies[0].AssemblyId, copies[1].AssemblyId);              // cùng một ánh xạ
            Assert.All(copies, copy => Assert.Equal(copies[0].AssemblyId, copy.RootAssemblyId));
            Assert.False(copies[2].IsDirty);
            Assert.Equal("R", root.PartId);                                          // bản gốc không đổi
        }
    }
}
