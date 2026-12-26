using System.Runtime.CompilerServices;
using System.Xml.Linq;
using RimWorld;
using TorannMagic;
using TorannMagic.Golems;
using TorannMagic.TMDefs;
using Verse;

namespace RWoM.RegressionTests;

// Golem ability work: the ability is the "how", a golem work type the "when and whether"
internal static class GolemAbilityWorkTests
{
    public static IEnumerable<TestCase> Cases()
    {
        yield return new("GolemAbilityWork.XmlContract", XmlContract);
        yield return new("GolemAbilityWork.WorkTypeGatesAbility", WorkTypeGatesAbility);
        yield return new("GolemAbilityWork.PawnWorkSettingGatesAbilityJob", PawnWorkSettingGatesAbilityJob);
        yield return new("GolemAbilityWork.OldSaveGolemsGetAbilityWorkEnabled", OldSaveGolemsGetAbilityWorkEnabled);
        yield return new("GolemAbilityWork.BothCleaversWorkIndependently", BothCleaversWorkIndependently);
        yield return new("GolemAbilityWork.VanillaGiversDroppedForAbilityWorkTypes", VanillaGiversDropped);
    }

    private static void XmlContract(RuntimeFixture f)
    {
        var givers = XDocument.Load(Path.Combine(f.Repository, "v1.7/Defs/GolemDefs/TM_GolemWorkGivers.xml")).Root!
            .Elements("WorkGiverDef").Where(e => e.Element("defName") != null).ToDictionary(e => e.Element("defName")!.Value);
        void Giver(string name, string workType, string job)
        {
            Check.Equal(true, givers.TryGetValue(name, out var g), name + " exists");
            Check.Equal("TorannMagic.Golems.WorkGiver_GolemAbility", g!.Element("giverClass")?.Value, name + " giver class");
            Check.Equal(workType, g.Element("workType")?.Value, name + " work type");
            Check.Equal(job, g.Element("modExtensions")?.Element("li")?.Element("jobDef")?.Value, name + " ability job");
        }
        Giver("TM_GolemMineWithLaser", "Mining", "JobDriver_MechaMine");
        Giver("TM_GolemHarvestWithCleaver", "Growing", "JobDriver_FleshHarvest");
        Giver("TM_GolemCutWithCleaver", "PlantCutting", "JobDriver_FleshChop");

        var golems = XDocument.Load(Path.Combine(f.Repository, "v1.7/Defs/GolemDefs/TM_GolemDef.xml")).Root!
            .Elements("TorannMagic.TMDefs.TM_GolemDef").Where(e => e.Element("defName") != null).ToDictionary(e => e.Element("defName")!.Value);
        void Entry(string golem, string workType, string upgrade, string skill)
        {
            var li = golems[golem].Element("golemWorkTypes")?.Elements("li").SingleOrDefault(e => e.Element("workTypeDef")?.Value == workType);
            Check.Equal(true, li != null, $"{golem} lists {workType}");
            Check.Equal(upgrade, li!.Element("golemUpgradeDef")?.Value, $"{golem} {workType} upgrade");
            Check.Equal("true", li.Element("requiresUpgrade")?.Value, $"{golem} {workType} requires the upgrade");
            Check.Equal("true", li.Element("abilityWork")?.Value, $"{golem} {workType} is ability work");
            Check.Equal(skill, li.Element("upgradedSkill")?.Value, $"{golem} {workType} skill (shown in the Abilities window)");
        }
        Entry("TM_Golem_Mecha", "Mining", "TM_Golem_MechaMiningLaser", "Mining");
        Entry("TM_Golem_Flesh", "Growing", "TM_Golem_Flesh_LeftArmCleaver", "Plants");
        Entry("TM_Golem_Flesh", "PlantCutting", "TM_Golem_Flesh_RightArmCleaver", "Plants");

        string labor = File.ReadAllText(Path.Combine(f.Repository, "v1.7/Patches/GolemsExtended/TM_GolemLabor.xml"));
        Check.Equal(true, labor.Contains("[defName=\"TM_Golem_Flesh\"]/golemWorkTypes</xpath>"),
            "extra labor appends to the Flesh golem's existing work list instead of adding a second one");

        var ru = XDocument.Load(Path.Combine(f.Repository, "Languages/Russian/DefInjected/WorkGiverDef/TM_GolemWorkGivers.xml")).Root!;
        foreach (string name in givers.Keys)
        foreach (string field in new[] { "label", "verb", "gerund" })
        {
            Check.Equal(true, ru.Element(name + "." + field) != null, $"RU {name}.{field}");
        }
    }

    private static void WorkTypeGatesAbility(RuntimeFixture f)
    {
        var mining = Work("Mining");
        using var w = new World();
        var laser = w.Upgrade("Laser", 20f);
        var entry = new TM_GolemDef.GolemWorkTypes { workTypeDef = mining, priority = 3, golemUpgradeDef = laser.golemUpgradeDef, requiresUpgrade = true, abilityWork = true };
        w.GolemDef.golemWorkTypes = [entry];

        w.Priority(mining, 3);
        Check.Equal(laser, GolemAbilityWork.UsableUpgrade(w.Golem, mining, laser.golemUpgradeDef.ability.jobDef), "enabled work type: the laser mines");
        w.Priority(mining, 0);
        Check.Equal<TM_GolemUpgrade?>(null, GolemAbilityWork.UsableUpgrade(w.Golem, mining, laser.golemUpgradeDef.ability.jobDef), "work type off in the golem's work settings: no laser mining");
        entry.enabled = false;
        w.Priority(mining, 1);
        Check.Equal(laser, GolemAbilityWork.UsableUpgrade(w.Golem, mining, laser.golemUpgradeDef.ability.jobDef), "the golem's own work setting decides, not the shared def flag");
        Check.Equal(1, GolemAbilityWork.WorkPriority(w.Golem, w.GolemDef, mining, laser.golemUpgradeDef), "ability work runs at the golem's work priority");
        entry.enabled = true;
        laser.currentLevel = 0;
        Check.Equal<TM_GolemUpgrade?>(null, GolemAbilityWork.UsableUpgrade(w.Golem, mining, laser.golemUpgradeDef.ability.jobDef), "not installed: no laser mining");
        laser.currentLevel = 1;
        w.Energy(50f);
        Check.Equal<TM_GolemUpgrade?>(null, GolemAbilityWork.UsableUpgrade(w.Golem, mining, laser.golemUpgradeDef.ability.jobDef), "critical energy: no laser mining");
        w.Energy(500f);
        w.GolemDef.golemWorkTypes = [];
        w.Priority(mining, 0);
        Check.Equal(laser, GolemAbilityWork.UsableUpgrade(w.Golem, mining, laser.golemUpgradeDef.ability.jobDef), "golem defs without the work type keep the old always-on behaviour");
        Check.Equal(3, GolemAbilityWork.WorkPriority(w.Golem, w.GolemDef, mining, laser.golemUpgradeDef), "legacy defs run at the default priority");
    }

    // Disabling the work type for this golem stops the ability job at both entry points: the work giver and JobGiver_GolemJobs
    private static void PawnWorkSettingGatesAbilityJob(RuntimeFixture f)
    {
        var mining = Work("Mining");
        using var w = new World();
        var laser = w.Upgrade("Laser", 20f);
        w.GolemDef.golemWorkTypes = [new TM_GolemDef.GolemWorkTypes { workTypeDef = mining, priority = 3, golemUpgradeDef = laser.golemUpgradeDef, requiresUpgrade = true, abilityWork = true }];
        var giver = new WorkGiver_GolemAbility
        {
            def = new WorkGiverDef { defName = "TestLaserGiver", workType = mining, modExtensions = [new GolemAbilityWorkExtension { jobDef = laser.golemUpgradeDef.ability.jobDef }] }
        };
        var giversField = typeof(GolemAbilityWork).GetField("givers", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!;
        var oldGivers = giversField.GetValue(null);
        giversField.SetValue(null, new List<WorkGiver_GolemAbility> { giver });
        try
        {
            var jobGiver = new JobGiver_GolemJobs();
            w.Priority(mining, 3);
            Check.Equal(false, giver.ShouldSkip(w.Golem), "Mining on: the laser giver works");
            Check.Equal(4f, jobGiver.GetPriority(w.Golem), "Mining on: golem ability jobs are offered");
            w.Priority(mining, 0);
            Check.Equal(true, giver.ShouldSkip(w.Golem), "Mining off: the laser giver is skipped");
            Check.Equal(0f, jobGiver.GetPriority(w.Golem), "Mining off: no golem ability job");
        }
        finally
        {
            giversField.SetValue(null, oldGivers);
        }
    }

    private static void OldSaveGolemsGetAbilityWorkEnabled(RuntimeFixture f)
    {
        var mining = Work("Mining");
        var cutting = Work("PlantCutting");
        using var w = new World();
        var laser = w.Upgrade("Laser", 20f);
        var other = new TM_GolemUpgradeDef { defName = "NotInstalled" };
        w.GolemDef.golemWorkTypes =
        [
            new TM_GolemDef.GolemWorkTypes { workTypeDef = mining, priority = 2, golemUpgradeDef = laser.golemUpgradeDef, requiresUpgrade = true, abilityWork = true },
            new TM_GolemDef.GolemWorkTypes { workTypeDef = cutting, priority = 3, golemUpgradeDef = other, requiresUpgrade = true, abilityWork = true },
        ];
        w.Priority(mining, 0);
        w.Priority(cutting, 0);
        var previous = Current.Game;
        var game = Blank<Game>();
        FleshStatTests.Set(game, "questManager", new QuestManager());
        Current.Game = game;
        try
        {
            Check.Equal(true, GolemAbilityWork.EnableListedAbilityWork(w.Golem), "golem is ready for the one-time update");
        }
        finally
        {
            Current.Game = previous;
        }
        Check.Equal(2, w.Golem.workSettings.GetPriority(mining), "saved golem with the laser gets Mining on");
        Check.Equal(0, w.Golem.workSettings.GetPriority(cutting), "work for an upgrade that isn't installed stays off");
    }

    private static void BothCleaversWorkIndependently(RuntimeFixture f)
    {
        var growing = Work("Growing");
        var cutting = Work("PlantCutting");
        using var w = new World();
        var left = w.Upgrade("Left", 15f);
        var right = w.Upgrade("Right", 15f);
        var harvest = new TM_GolemDef.GolemWorkTypes { workTypeDef = growing, priority = 3, golemUpgradeDef = left.golemUpgradeDef, requiresUpgrade = true, abilityWork = true };
        var chop = new TM_GolemDef.GolemWorkTypes { workTypeDef = cutting, priority = 3, golemUpgradeDef = right.golemUpgradeDef, requiresUpgrade = true, abilityWork = true };
        w.GolemDef.golemWorkTypes = [harvest, chop];
        w.Priority(growing, 0);
        w.Priority(cutting, 3);

        Check.Equal<TM_GolemUpgrade?>(null, GolemAbilityWork.UsableUpgrade(w.Golem, growing, left.golemUpgradeDef.ability.jobDef), "harvest off");
        Check.Equal(right, GolemAbilityWork.UsableUpgrade(w.Golem, cutting, right.golemUpgradeDef.ability.jobDef),
            "the second cleaver still cuts plants (not only the first ability's job)");
        w.Priority(growing, 3);
        Check.Equal(left, GolemAbilityWork.UsableUpgrade(w.Golem, growing, left.golemUpgradeDef.ability.jobDef), "harvest on");
        Check.Equal<TM_GolemUpgrade?>(null, GolemAbilityWork.UsableUpgrade(w.Golem, growing, right.golemUpgradeDef.ability.jobDef),
            "the chop job is not done under Growing");
    }

    private static void VanillaGiversDropped(RuntimeFixture f)
    {
        var mining = new WorkTypeDef { defName = "Mining" };
        var hauling = new WorkTypeDef { defName = "Hauling" };
        var golemDef = Blank<TM_GolemDef>();
        golemDef.golemWorkTypes = [new TM_GolemDef.GolemWorkTypes { workTypeDef = mining, priority = 3, abilityWork = true }];
        WorkGiver Giver(WorkGiver g, WorkTypeDef wt) { g.def = new WorkGiverDef { workType = wt }; return g; }
        var laser = Giver(new WorkGiver_GolemAbility(), mining);
        var mine = Giver(new WorkGiver_Miner(), mining);
        var haul = Giver(new WorkGiver_HaulGeneral(), hauling);
        var list = new List<WorkGiver> { mine, laser, haul };

        GolemAbilityWork.RemoveNonAbilityGivers(golemDef, list);
        Check.Equal(true, list.SequenceEqual(new[] { laser, haul }), "hand mining dropped; the laser giver and other work types stay");

        golemDef.golemWorkTypes[0].abilityWork = false;
        list = [mine, laser, haul];
        GolemAbilityWork.RemoveNonAbilityGivers(golemDef, list);
        Check.Equal(3, list.Count, "ordinary golem work types keep their vanilla givers");
    }

    private sealed class World : IDisposable
    {
        public readonly TMPawnGolem Golem;
        public readonly TM_GolemDef GolemDef = Blank<TM_GolemDef>();
        private readonly List<TM_GolemUpgrade> upgrades = [];
        private readonly Need_GolemEnergy need = Blank<Need_GolemEnergy>();
        private readonly NeedDef oldNeed = TorannMagicDefOf.TM_GolemEnergy;
        private readonly DefMap<WorkTypeDef, int> priorities = new();

        public World()
        {
            var needDef = new NeedDef { defName = "TM_GolemEnergy", needClass = typeof(Need_GolemEnergy) };
            TorannMagicDefOf.TM_GolemEnergy = needDef;
            var race = Blank<ThingDef>();
            race.race = new RaceProperties();
            Golem = new TMPawnGolem { def = race };
            Golem.needs = new Pawn_NeedsTracker(Golem);
            Golem.workSettings = new Pawn_WorkSettings(Golem);
            FleshStatTests.Set(Golem.workSettings, "priorities", priorities);
            need.def = needDef;
            need.maxEnergy = 1000f;
            need.energyEfficiency = 1f;
            Energy(500f);
            Golem.needs.AllNeeds.Add(need);
            var comp = new CompGolem { parent = Golem, Golem = new TM_Golem { golemDef = GolemDef, upgrades = upgrades } };
            FleshStatTests.Set(Golem, "comps", new List<ThingComp> { comp });
            FleshStatTests.Set(Golem, "cachedCompGolem", comp);
        }

        public void Priority(WorkTypeDef work, int priority) => priorities[work] = priority;

        public void Energy(float level) => FleshStatTests.Set(need, "curLevelInt", level);

        public TM_GolemUpgrade Upgrade(string name, float cost)
        {
            var def = new TM_GolemUpgradeDef { defName = name, ability = new TM_GolemAbilityDef { defName = name + "Ability", needCost = cost, jobDef = new JobDef { defName = name + "Job" } } };
            var gu = new TM_GolemUpgrade { golemUpgradeDef = def, currentLevel = 1 };
            upgrades.Add(gu);
            return gu;
        }

        public void Dispose() => TorannMagicDefOf.TM_GolemEnergy = oldNeed;
    }

    // Real work types when the harness loaded them, so the shared work-type table keeps its size
    private static WorkTypeDef Work(string name)
    {
        var def = DefDatabase<WorkTypeDef>.GetNamedSilentFail(name);
        if (def == null) { def = new WorkTypeDef { defName = name }; DefDatabase<WorkTypeDef>.Add(def); }
        return def;
    }

    private static T Blank<T>() => (T)RuntimeHelpers.GetUninitializedObject(typeof(T));
}
