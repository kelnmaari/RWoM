using System.Reflection;
using System.Xml.Linq;
using RimWorld;
using TorannMagic.Golems;
using TorannMagic.Golems.Extended;
using TorannMagic.ModOptions;
using TorannMagic.TMDefs;
using Verse;

namespace RWoM.RegressionTests;

internal static class GolemToolUpgradesTests
{
    public static IEnumerable<TestCase> Cases()
    {
        yield return new("GolemToolUpgrades.XmlAndSettingsDefaults", XmlAndSettingsDefaults);
        yield return new("GolemToolUpgrades.ToolMaterialMatchingBonusAndScribe", ToolMaterialMatchingBonusAndScribe);
        yield return new("GolemToolUpgrades.UpgradeGroupAndWorkUnlock", UpgradeGroupAndWorkUnlock);
    }

    private static void XmlAndSettingsDefaults(RuntimeFixture f)
    {
        var ext = new ExtendedSettings();
        Check.Equal(false, ext.fleshGolemMining, "fleshGolemMining defaults to false");

        string bonePath = Path.Combine(f.Repository, "v1.7/Defs/GolemsExtended/TM_BoneGolem.xml");
        var boneDoc = XDocument.Load(bonePath);
        var skull = boneDoc.Root!.Elements("TorannMagic.TMDefs.TM_GolemUpgradeDef")
            .Single(e => e.Element("defName")?.Value == "TM_Bone_Skull");
        string skullDesc = skull.Element("description")?.Value ?? string.Empty;
        Check.Equal(false, skullDesc.Contains("adds to its own skills on top", StringComparison.OrdinalIgnoreCase),
            "TM_Bone_Skull description does not claim bone golem tools add a material bonus");

        var boneComp = boneDoc.Root.Elements("ThingDef")
            .Single(e => e.Element("defName")?.Value == "TM_BoneGolem")
            .Element("comps")!.Elements("li")
            .Single(e => e.Attribute("Class")?.Value == "TorannMagic.Golems.Extended.CompProperties_BoneGolem");
        Check.Equal("1", boneComp.Element("skillPerLevel")?.Value, "Bone golem skillPerLevel is 1");
        Check.Equal("3", boneComp.Element("maxSkill")?.Value, "Bone golem maxSkill is 3");

        foreach (string file in new[]
                 {
                     "TM_WoodGolemAxe.xml",
                     "TM_WoodGolemPickaxe.xml",
                     "TM_WoodGolemMultiTool.xml",
                 })
        {
            var doc = XDocument.Load(Path.Combine(f.Repository, "v1.7/Defs/GolemsExtended", file));
            var crysteel = doc.Root!.Elements("RecipeDef")
                .Single(e => e.Element("defName")?.Value?.EndsWith("_Crysteel", StringComparison.Ordinal) == true);
            Check.Equal("huginn.rwom.aethericcrystalloid", crysteel.Attribute("MayRequire")?.Value,
                $"{file} Crysteel recipe gated by MayRequire");
        }

        var shovelDoc = XDocument.Load(Path.Combine(f.Repository, "v1.7/Defs/GolemsExtended/TM_WoodGolemShovel.xml"));
        var shovelRecipes = shovelDoc.Root!.Elements("RecipeDef").Select(e => e.Element("defName")!.Value).ToHashSet();
        Check.Equal(true, shovelRecipes.SetEquals(["TM_WoodGolem_Shovel_Bone", "TM_WoodGolem_Shovel_Stone", "TM_WoodGolem_Shovel"]),
            "Wood golem shovel offers only bone, stone, and steel");
    }

    private static void ToolMaterialMatchingBonusAndScribe(RuntimeFixture f)
    {
        var plantsSkill = new SkillDef { defName = "Plants" };
        var miningSkill = new SkillDef { defName = "Mining" };

        var baseRec = new RecipeDef { defName = "TM_Test_Pickaxe" };
        baseRec.modExtensions = [new GolemToolMaterialExtension { skillBonus = 2 }];

        var plasteelRec = new RecipeDef { defName = "TM_Test_Pickaxe_Plasteel" };
        plasteelRec.modExtensions = [new GolemToolMaterialExtension { baseRecipe = baseRec, skillBonus = 4 }];

        var otherRec = new RecipeDef { defName = "TM_Test_Other" };

        var pickDef = new TM_GolemUpgradeDef
        {
            defName = "TM_Test_Golem_Pickaxe",
            recipe = baseRec,
            maxLevel = 1,
            modExtensions =
            [
                new GolemUpgradeGroupExtension { group = "WoodTool", toolSkills = [miningSkill] }
            ]
        };

        Check.Equal(true, GolemToolMaterial.Matches(pickDef, baseRec), "Base recipe matches upgrade");
        Check.Equal(true, GolemToolMaterial.Matches(pickDef, plasteelRec), "Material variant resolves to base upgrade");
        Check.Equal(false, GolemToolMaterial.Matches(pickDef, otherRec), "Unrelated recipe does not match");

        var up = new TM_GolemUpgrade(pickDef) { currentLevel = 1, materialRecipe = plasteelRec };
        Check.Equal(4, GolemToolMaterial.Bonus([up], miningSkill), "Installed plasteel pickaxe grants +4 Mining");
        Check.Equal(0, GolemToolMaterial.Bonus([up], plantsSkill), "Pickaxe grants +0 to non-tool skill");

        // Legacy save (materialRecipe == null) falls back to base recipe (+2)
        up.materialRecipe = null;
        Check.Equal(2, GolemToolMaterial.Bonus([up], miningSkill), "Null materialRecipe falls back to base recipe (+2)");

        // Inactive upgrade (currentLevel == 0) never grants a stale material bonus
        up.currentLevel = 0;
        up.materialRecipe = plasteelRec;
        Check.Equal(0, GolemToolMaterial.Bonus([up], miningSkill), "Level-0 upgrade grants 0 bonus even if materialRecipe was non-null");
    }

    private static void UpgradeGroupAndWorkUnlock(RuntimeFixture f)
    {
        var miningWork = new WorkTypeDef { defName = "Mining" };
        var growingWork = new WorkTypeDef { defName = "Growing" };
        var axeRec = new RecipeDef { defName = "TM_Test_Axe" };
        var pickRec = new RecipeDef { defName = "TM_Test_Pick" };
        var pickStoneRec = new RecipeDef { defName = "TM_Test_Pick_Stone" };
        pickStoneRec.modExtensions = [new GolemToolMaterialExtension { baseRecipe = pickRec, skillBonus = 0 }];

        var axeDef = new TM_GolemUpgradeDef
        {
            defName = "TM_Test_AxeUp",
            recipe = axeRec,
            maxLevel = 1,
            modExtensions =
            [
                new GolemUpgradeGroupExtension { group = "WoodTool" },
                new GolemWorkUnlockExtension { workTypes = [growingWork] }
            ]
        };
        var pickDef = new TM_GolemUpgradeDef
        {
            defName = "TM_Test_PickUp",
            recipe = pickRec,
            maxLevel = 1,
            modExtensions =
            [
                new GolemUpgradeGroupExtension { group = "WoodTool" },
                new GolemWorkUnlockExtension { workTypes = [miningWork] }
            ]
        };

        var ups = new List<TM_GolemUpgrade>
        {
            new(axeDef) { currentLevel = 1 },
            new(pickDef) { currentLevel = 0 },
        };

        Check.Equal(true, GolemUpgradeGroup.Blocked(ups, pickRec), "Pickaxe blocked while axe is installed");
        Check.Equal(true, GolemUpgradeGroup.Blocked(ups, pickStoneRec), "Pickaxe material variant blocked while axe is installed");
        Check.Equal(false, GolemUpgradeGroup.Blocked(ups, axeRec), "Same installed upgrade is not self-blocked by group check");
    }
}
