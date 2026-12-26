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
        yield return new("GolemToolUpgrades.VanillaWorkCoverage", VanillaWorkCoverage);
        yield return new("GolemToolUpgrades.OdysseyFishingTools", OdysseyFishingTools);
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

        // Two tools unlocking the same work type: either one keeps it on
        var fishingWork = new WorkTypeDef { defName = "Fishing" };
        var rodDef = new TM_GolemUpgradeDef { defName = "TM_Test_Rod", maxLevel = 1, modExtensions = [new GolemWorkUnlockExtension { workTypes = [fishingWork] }] };
        var netDef = new TM_GolemUpgradeDef { defName = "TM_Test_Net", maxLevel = 1, modExtensions = [new GolemWorkUnlockExtension { workTypes = [fishingWork] }] };
        var golemUpgrades = new List<TM_GolemUpgradeDef> { axeDef, pickDef, rodDef, netDef };
        var fishUps = new List<TM_GolemUpgrade> { new(rodDef) { currentLevel = 0 }, new(netDef) { currentLevel = 1 } };
        Check.Equal(true, GolemWorkUnlock.UnlockedByAny(golemUpgrades, fishUps, fishingWork), "Net alone unlocks fishing although the rod is not installed");
        fishUps[1].currentLevel = 0;
        Check.Equal(false, GolemWorkUnlock.UnlockedByAny(golemUpgrades, fishUps, fishingWork), "No fishing tool installed keeps fishing locked");
        Check.Equal(true, GolemWorkUnlock.UnlockedByAny(golemUpgrades, ups, growingWork), "Installed axe unlocks its work type");
        Check.Equal(false, GolemWorkUnlock.UnlockedByAny(golemUpgrades, ups, miningWork), "Uninstalled pickaxe keeps mining locked");
    }

    private static HashSet<string> WorkTypes(XDocument doc, string attr, string value) =>
        doc.Root!.Elements("TorannMagic.TMDefs.TM_GolemDef")
            .Single(e => attr == "defName" ? e.Element("defName")?.Value == value : e.Attribute(attr)?.Value == value)
            .Element("golemWorkTypes")?.Elements("li").Select(li => li.Element("workTypeDef")!.Value).ToHashSet() ?? [];

    private static void VanillaWorkCoverage(RuntimeFixture f)
    {
        var main = XDocument.Load(Path.Combine(f.Repository, "v1.7/Defs/GolemDefs/TM_GolemDef.xml"));
        var bone = XDocument.Load(Path.Combine(f.Repository, "v1.7/Defs/GolemsExtended/TM_BoneGolem.xml"));
        var crab = XDocument.Load(Path.Combine(f.Repository, "v1.7/Defs/GolemsExtended/TM_CrabHauler.xml"));
        var sphere = XDocument.Load(Path.Combine(f.Repository, "v1.7/Defs/GolemsExtended/TM_MagicSphere.xml"));
        var golems = new (string name, HashSet<string> works, bool fire, bool basic)[]
        {
            ("Straw", WorkTypes(main, "defName", "TM_Golem_Straw"), false, true),
            ("Silk", WorkTypes(main, "defName", "TM_Golem_Silk"), false, true),
            ("Wood", WorkTypes(main, "defName", "TM_Golem_Wood"), false, true),
            ("Flesh", WorkTypes(main, "defName", "TM_Golem_Flesh"), true, true),
            ("Stone", WorkTypes(main, "Name", "TM_StoneGolem"), true, true),
            ("Maharal", WorkTypes(main, "defName", "TM_Golem_Maharal"), true, true),
            ("Mecha", WorkTypes(main, "defName", "TM_Golem_Mecha"), true, true),
            ("Hollow", WorkTypes(main, "defName", "TM_Golem_Hollow"), true, false),
            ("Bone", WorkTypes(bone, "defName", "TM_Golem_Bone"), true, true),
            ("Crab", WorkTypes(crab, "defName", "TM_Golem_CrabHauler"), true, true),
            ("Sphere", WorkTypes(sphere, "defName", "TM_Golem_MagicSphere"), true, false),
        };
        foreach (var g in golems)
        {
            Check.Equal(g.fire, g.works.Contains("Firefighter"), $"{g.name} golem firefighting");
            Check.Equal(g.basic, g.works.Contains("BasicWorker"), $"{g.name} golem basic work");
        }
        Check.Equal(true, golems[1].works.Contains("Tailoring"), "Silk golem tailors");
        Check.Equal(1, golems[^1].works.Count, "Sphere golem only firefights");

        var mechaFire = main.Root!.Elements("TorannMagic.TMDefs.TM_GolemDef")
            .Single(e => e.Element("defName")?.Value == "TM_Golem_Mecha")
            .Element("golemWorkTypes")!.Elements("li").Single(li => li.Element("workTypeDef")?.Value == "Firefighter");
        Check.Equal("TM_Golem_MechaExtinguisher", mechaFire.Element("golemUpgradeDef")?.Value, "Mecha firefighting comes from the extinguisher");
        Check.Equal("true", mechaFire.Element("requiresUpgrade")?.Value, "Mecha firefighting requires the extinguisher");

        Check.Equal(true, SphereWork.FirefightAllowed("Ice"), "Ice sphere may firefight");
        Check.Equal(true, SphereWork.FirefightAllowed("ice"), "Element match is case-insensitive");
        foreach (string el in new[] { "Fire", "Lightning", "Earth", "Arcane", "Death", null, "" })
            Check.Equal(false, SphereWork.FirefightAllowed(el), $"{el ?? "null"} sphere does not firefight");
        bool sphereWork = sphere.Root!.Elements("ThinkTreeDef").Single(e => e.Element("defName")?.Value == "TM_SphereMain")
            .Descendants("li").Any(li => li.Attribute("Class")?.Value == "TorannMagic.Golems.JobGiver_Work");
        Check.Equal(true, sphereWork, "TM_SphereMain runs the golem work node");

        string labor = File.ReadAllText(Path.Combine(f.Repository, "v1.7/Patches/GolemsExtended/TM_GolemLabor.xml"));
        Check.Equal(false, labor.Contains("<workTypeDef>BasicWorker</workTypeDef>", StringComparison.Ordinal), "Basic work no longer depends on the extra labor setting");

        var trees = XDocument.Load(Path.Combine(f.Repository, "v1.7/Defs/GolemDefs/Golem_SubTrees.xml"));
        foreach (string tree in new[] { "TM_Golem_MechaBehavior", "TM_Golem_HollowBehavior" })
        {
            bool hasWork = trees.Root!.Elements("ThinkTreeDef").Single(e => e.Element("defName")?.Value == tree)
                .Descendants("li").Any(li => li.Attribute("Class")?.Value == "TorannMagic.Golems.JobGiver_Work");
            Check.Equal(true, hasWork, $"{tree} runs the golem work node");
        }
    }

    private static void OdysseyFishingTools(RuntimeFixture f)
    {
        var defs = XDocument.Load(Path.Combine(f.Repository, "v1.7/Odyssey/Defs/TM_GolemFishing.xml"));
        var expected = new Dictionary<string, string>
        {
            ["TM_Golem_WoodFishingTool"] = "WoodTool",
            ["TM_Bone_FishingTool"] = "BoneTool",
        };
        Check.Equal(expected.Count, defs.Root!.Elements("TorannMagic.TMDefs.TM_GolemUpgradeDef").Count(), "Rod and net are one fishing tool per golem");
        foreach (var kv in expected)
        {
            var up = defs.Root!.Elements("TorannMagic.TMDefs.TM_GolemUpgradeDef").Single(e => e.Element("defName")?.Value == kv.Key);
            var exts = up.Element("modExtensions")!.Elements("li").ToList();
            Check.Equal(kv.Value, exts.Single(e => e.Attribute("Class")?.Value == "TorannMagic.Golems.Extended.GolemUpgradeGroupExtension").Element("group")?.Value,
                $"{kv.Key} shares the one-tool-at-a-time group");
            Check.Equal("Fishing", exts.Single(e => e.Attribute("Class")?.Value == "TorannMagic.Golems.Extended.GolemWorkUnlockExtension").Element("workTypes")?.Element("li")?.Value,
                $"{kv.Key} unlocks fishing");
            string recipe = up.Element("recipe")!.Value;
            Check.Equal(true, defs.Root.Elements("RecipeDef").Any(r => r.Element("defName")?.Value == recipe), $"{kv.Key} recipe exists");
        }

        string patch = File.ReadAllText(Path.Combine(f.Repository, "v1.7/Odyssey/Patches/TM_GolemFishing.xml"));
        foreach (string key in expected.Keys)
            Check.Equal(true, patch.Contains($"<li>{key}</li>", StringComparison.Ordinal), $"{key} wired into its golem's upgrades");
        Check.Equal(false, File.Exists(Path.Combine(f.Repository, "v1.7/Defs/GolemsExtended/TM_GolemFishing.xml")), "Fishing defs load only with Odyssey");
    }
}
