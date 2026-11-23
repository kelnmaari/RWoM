using System.Reflection;
using TorannMagic;

namespace RWoM.RegressionTests;

internal static class SelfWritingTomeTests
{
    public static IEnumerable<TestCase> Cases()
    {
        yield return new("SelfWritingTome.CostAndProgressFollowAvailableResearchAndFuel", CostAndProgress);
        yield return new("ArcaneHousehold.ConstructionMaterialsAndFuelFreeOperation", f =>
        {
            var path = Path.Combine(f.Repository, "v1.7/Defs/ThingDefs/TM_ArcaneHousehold.xml");
            Check.Equal(true, File.Exists(path), "both household stations are defined");
            var defs = System.Xml.Linq.XDocument.Load(path).Root!.Elements("ThingDef").ToList();
            foreach (var (id, costs) in new[]
            {
                ("TM_ArcaneStove", new[] { "Steel=75", "RawMagicyte=35" }),
                ("TM_EnchantedBroomStand", new[] { "WoodLog=35", "Cloth=10", "RawMagicyte=20" })
            })
            {
                var thing = defs.Single(e => (string?)e.Element("defName") == id);
                Check.Equal(string.Join(",", costs), string.Join(",", thing.Element("costList")!.Elements().Select(e => $"{e.Name}={e.Value}")),
                    id + " retains its construction costs");
                Check.Equal(false, thing.Descendants("li").Any(e => (string?)e.Attribute("Class") == "CompProperties_Refuelable"),
                    id + " works without any fuel component");
                Check.Equal(true, thing.Descendants("li").Any(e => ((string?)e.Attribute("Class"))?.StartsWith("TorannMagic.Household.") == true),
                    id + " has a work component");
            }
        });
    }

    private static void CostAndProgress(RuntimeFixture fixture)
    {
        var component = typeof(MagicAbility).Assembly.GetType("TorannMagic.Research.CompSelfWritingTome", true)!;
        var calculate = component.GetMethod("CalculatePulse", BindingFlags.NonPublic | BindingFlags.Static)!;
        (float points, float fuel) Pulse(int books, float remaining = 100f, float fuel = 10f, float researchFactor = 1f) =>
            ((float, float))calculate.Invoke(null, [books, remaining, fuel, researchFactor])!;
        var basic = Pulse(0);
        var upgraded = Pulse(5);
        Check.Equal(true, basic.points > 0f && basic.fuel > 0f, "a paid pulse must grant progress");
        Check.Equal(true, Math.Abs(upgraded.points / basic.points - 2f) < .001f, "five books double the speed");
        Check.Equal(upgraded, Pulse(20), "books beyond the cap do not increase speed");
        Check.Equal(basic.fuel, upgraded.fuel, "the library increases output without increasing consumption");
        var last = Pulse(0, remaining: basic.points / 2);
        Check.Equal((basic.points / 2, basic.fuel / 2), last, "completion charges only for remaining research");
        var fractional = Pulse(0, fuel: basic.fuel / 2);
        Check.Equal(last, fractional, "a drained tank buys only its proportional research");
        Check.Equal(default, Pulse(0, remaining: 0f), "finished research takes no fuel");
        Check.Equal(default, Pulse(0, researchFactor: 0f), "disabled research takes no fuel");
        Check.Equal(default, Pulse(0, fuel: float.NaN), "invalid fuel cannot buy progress");
    }
}
