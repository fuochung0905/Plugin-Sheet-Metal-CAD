using Cad.Geometry.Mechanical;
using Xunit;

namespace MasterCAD.Tests
{
    public class VendorCatalogTests
    {
        [Fact]
        public void BuiltInFamiliesFollowVendorCodeRules()
        {
            var items = VendorCatalog.BuiltInItems();
            var cylinder = items.Single(item => item.PartNumber == "SC50X100");
            Assert.Equal("Airtac", cylinder.Vendor);
            Assert.Equal(VendorGeometryKind.PneumaticCylinder, cylinder.Geometry);
            Assert.Equal(100, cylinder.Dimension("Stroke"));
            Assert.Equal(1.19, cylinder.MassKg, 2);
            Assert.Contains(items, item => item.PartNumber == "HGH20CA");
            Assert.Contains(items, item => item.PartNumber == "HGR25R1000" && Math.Abs(item.MassKg - 3.21) < 1e-9);
            Assert.Equal(items.Count, items.Select(item => item.Vendor + item.PartNumber).Distinct().Count());
        }

        [Fact]
        public void CompanyFileOverridesBuiltInAndRoundTrips()
        {
            var sample = VendorCatalog.ParseFile(VendorCatalog.SampleFileJson());
            Assert.Equal(2, sample.Items.Count);
            Assert.Equal(330, sample.Items[0].Dimension("L"));

            var company = new List<VendorItem> { new() { Vendor = "Airtac", PartNumber = "SC50X100", Name = "Giá công ty", Category = "Xi lanh khí", UnitPrice = 1_250_000 } };
            var merged = VendorCatalog.Merge(VendorCatalog.BuiltInItems(), company.Concat(sample.Items));
            var overridden = merged.Single(item => item.PartNumber == "SC50X100");
            Assert.Equal(1_250_000, overridden.UnitPrice);
            Assert.False(overridden.Generated);
            Assert.Contains(merged, item => item.Category == "Động cơ");
        }

        [Fact]
        public void JsonAcceptsCommentsAndEnumNames()
        {
            const string json = "{ // thư viện\n \"Items\": [ { \"Vendor\": \"SMC\", \"PartNumber\": \"CP96SDB32-100\", \"Category\": \"Xi lanh khí\", \"Geometry\": \"PneumaticCylinder\", \"Dimensions\": { \"Square\": 45, \"Body\": 94, \"Stroke\": 100, \"Rod\": 12 }, \"MassKg\": 0.6, }, ] }";
            var file = VendorCatalog.ParseFile(json);
            Assert.Equal(VendorGeometryKind.PneumaticCylinder, file.Items[0].Geometry);
            Assert.Equal(45, file.Items[0].Dimension("Square"));
        }
    }
}
