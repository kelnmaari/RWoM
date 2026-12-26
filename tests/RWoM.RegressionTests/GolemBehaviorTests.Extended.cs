using System.Reflection;
using System.Xml.Linq;
using RimWorld;
using TorannMagic;
using TorannMagic.Golems;
using TorannMagic.Golems.Extended;
using TorannMagic.TMDefs;
using UnityEngine;
using Verse;
using Verse.AI;

namespace RWoM.RegressionTests;

internal static partial class GolemBehaviorTests
{
    private static void CarrierDocking(RuntimeFixture _)
    {
        using var world = new GolemMap();
        using var patches = new NativeBoundaries();
        patches.ReplacePlacement();
        SkipLightning(patches);
        var (crab, carrier) = AddCarrier(world, 260f);
        var sphere = world.AddActiveGolem(400f);
        MakeSphere(sphere);
        carrier.Assign(sphere);

        void Tick(int tick)
        {
            Set(Find.TickManager, "ticksGameInt", tick);
            carrier.CompTick();
            RuntimeLog.AssertClean();
        }

        int firstTick = 600;
        Set(Find.TickManager, "ticksGameInt", firstTick);
        while (!crab.IsHashIntervalTick(60) && firstTick < 660)
            Set(Find.TickManager, "ticksGameInt", ++firstTick);
        Tick(firstTick);
        Check.Same(sphere, carrier.GetDirectlyHeldThings().Single(), "calm carrier holds the original sphere");
        Check.Equal(false, sphere.Spawned, "docked sphere leaves the map");
        Check.Same(carrier, CompCrabCarrier.CarrierOf(sphere), "docked sphere still belongs to its carrier");
        Check.Equal(250f, crab.Golem.Energy.CurLevel, "docking recharge respects the carrier reserve");
        Check.Equal(410f, sphere.Golem.Energy.CurLevel, "sphere receives only the power spent by the carrier");

        int combat = firstTick + 60;
        crab.mindState.lastHarmTick = combat;
        Tick(combat);
        Check.Equal(true, sphere.Spawned, "recent damage launches the docked sphere");
        Check.Equal(0, carrier.DockedCount, "launch releases the dock holder");
        Check.Same(crab, CompCrabCarrier.AnchorFor(sphere), "launched sphere guards the same crab");
        Tick(combat + 540);
        Check.Equal(true, sphere.Spawned, "the sphere stays launched during the calm countdown");
        Tick(combat + 600);
        Check.Same(sphere, carrier.GetDirectlyHeldThings().Single(), "the same sphere redocks once calm");
        Check.Equal(410f, sphere.Golem.Energy.CurLevel, "reserve alone cannot charge the sphere");
    }

    private static void CarrierRebuild(RuntimeFixture fixture)
    {
        using var world = new GolemMap();
        using var patches = new NativeBoundaries();
        using var language = GolemLanguage(fixture, "TM_CarrierRebuilt");
        patches.ReplacePlacement();
        SkipLightning(patches);
        SkipDefOfWarning(patches);
        patches.Replace(typeof(Messages).GetMethod(nameof(Messages.Message),
            [typeof(string), typeof(LookTargets), typeof(MessageTypeDef), typeof(bool)])!, nameof(Skip));
        world.Map.designationManager = Blank<DesignationManager>();
        Set(world.Map.designationManager, "thingDesignations", new Dictionary<Thing, List<Designation>>());
        world.Map.reservationManager = new ReservationManager(world.Map);
        world.Map.physicalInteractionReservationManager = new PhysicalInteractionReservationManager();
        var (crab, carrier) = AddCarrier(world, 600f);
        var station = world.AddDormantGolem(150f);
        var sphere = station.GolemPawn;
        MakeSphere(sphere);
        sphere.Golem.Energy.CurLevel = 150f;
        station.GetDirectlyHeldThings().Remove(sphere);
        var wreck = new Corpse { def = CargoDef("GolemTestWreck"), InnerPawn = sphere };
        Set(sphere.health, "healthState", PawnHealthState.Dead);
        crab.inventory = new Pawn_InventoryTracker(crab);
        var inventory = crab.inventory.innerContainer;
        Check.Equal(true, inventory.TryAdd(wreck, false), "fixture stows a sphere wreck");
        Check.Same(sphere, wreck.InnerPawn, "fixture wreck holds the sphere");
        Check.Same(wreck, carrier.CarriedWreck(), "carrier recognizes the stowed sphere wreck");

        ThingDef oldSilver = ThingDefOf.Silver;
        ThingCategoryDef oldStone = ThingCategoryDefOf.StoneBlocks;
        ThingDefOf.Silver = CargoDef("GolemTestSilver");
        ThingCategoryDefOf.StoneBlocks = Blank<ThingCategoryDef>();
        ThingCategoryDefOf.StoneBlocks.defName = "GolemTestStoneBlocks";
        var blocks = CargoDef("GolemTestGranite");
        blocks.thingCategories = [ThingCategoryDefOf.StoneBlocks];
        var resurrect = typeof(ResurrectionUtility).GetMethod(nameof(ResurrectionUtility.TryResurrect))!;
        var rebuild = typeof(CompCrabCarrier).GetMethod("TryRebuild", Fields)!;
        Thing AddStack(ThingDef def, int count)
        {
            var stack = new Thing { def = def, stackCount = count };
            Check.Equal(true, inventory.TryAdd(stack, false), "fixture stows rebuild materials");
            return stack;
        }

        void RebuildWith(string prefix)
        {
            using var callback = new NativeBoundaries();
            callback.Replace(resurrect, prefix);
            rebuild.Invoke(carrier, [crab]);
            RuntimeLog.AssertClean();
        }

        try
        {
            var stoneStack = AddStack(blocks, 24);
            var silverStack = AddStack(ThingDefOf.Silver, 25);
            RebuildWith(nameof(UnexpectedResurrection));
            stoneStack.stackCount++;
            silverStack.stackCount--;
            RebuildWith(nameof(UnexpectedResurrection));
            silverStack.stackCount++;

            RebuildWith(nameof(FailedResurrection));
            Check.Same(wreck, carrier.CarriedWreck(), "failed resurrection keeps the wreck available for a retry");
            Check.Equal(true, sphere.Dead, "failure leaves the sphere dead");
            Check.Equal(25, CompCrabCarrier.CountBlocks(inventory), "failed attempt consumes no blocks");
            Check.Equal(25, inventory.TotalStackCountOfDef(ThingDefOf.Silver), "failed attempt consumes no silver");
            Check.Equal<Pawn_WorkSettings?>(null, sphere.workSettings, "failed attempt restores missing work settings");

            var cargo = AddStack(CargoDef("GolemTestCargo"), 1);
            RebuildWith(nameof(CompleteResurrection));
            Check.Equal(false, sphere.Dead, "rebuilt sphere is alive");
            Check.Same(sphere, carrier.GetDirectlyHeldThings().Single(), "rebuild docks the original sphere");
            Check.Same(carrier, CompCrabCarrier.CarrierOf(sphere), "rebuild assigns the sphere to the wing");
            Check.Equal<Pawn_WorkSettings?>(null, sphere.workSettings, "success also restores missing work settings");
            Check.Equal(500f, sphere.Golem.Energy.CurLevel, "rebuilt sphere starts at half charge");
            Check.Equal(true, stoneStack.Destroyed && silverStack.Destroyed, "rebuild spends both material stacks");
            Check.Same(cargo, inventory.Single(), "rebuild consumes the wreck, blocks and silver but not other cargo");
            RebuildWith(nameof(UnexpectedResurrection));
        }
        finally
        {
            ThingDefOf.Silver = oldSilver;
            ThingCategoryDefOf.StoneBlocks = oldStone;
        }
    }

    private static ThingDef CargoDef(string name)
    {
        var def = Blank<ThingDef>();
        def.defName = name;
        def.category = ThingCategory.Item;
        def.stackLimit = 75;
        def.destroyable = true;
        return def;
    }

    private static (TestGolem, CompCrabCarrier) AddCarrier(GolemMap world, float charge)
    {
        var crab = world.AddActiveGolem(charge);
        var properties = new CompProperties_CrabCarrier();
        crab.Golem.Upgrades.Add(new TM_GolemUpgrade(new TM_GolemUpgradeDef { defName = properties.upgradeDef }) { currentLevel = 1 });
        var carrier = new CompCrabCarrier { parent = crab };
        carrier.Initialize(properties);
        crab.AllComps.Add(carrier);
        return (crab, carrier);
    }

    private static void MakeSphere(Pawn pawn) => pawn.RaceProps.body = new BodyDef { defName = "TM_SphereOrb" };

    private static void SkipLightning(NativeBoundaries patches) =>
        patches.Replace(typeof(FleckMaker).GetMethod(nameof(FleckMaker.ThrowLightningGlow),
            [typeof(Vector3), typeof(Map), typeof(float)])!, nameof(Skip));

    // The tests supply only the DefOf entries used by these paths instead of loading all game defs.
    private static void SkipDefOfWarning(NativeBoundaries patches) =>
        patches.Replace(typeof(DefOfHelper).GetMethod(nameof(DefOfHelper.EnsureInitializedInCtor))!, nameof(Skip));

    private static bool UnexpectedResurrection() => throw new InvalidOperationException("The carrier must not attempt resurrection here.");

    private static bool FailedResurrection(Pawn __0, ref bool __result)
    {
        Check.NotNull(__0.workSettings, "rebuild supplies work settings for native resurrection");
        __result = false;
        return false;
    }

    private static bool CompleteResurrection(Pawn __0, ResurrectionParams __1, ref bool __result)
    {
        Check.Equal(true, __1.dontSpawn, "native resurrection must not spawn before docking");
        var wreck = __0.Corpse;
        wreck.InnerPawn = null;
        wreck.holdingOwner.Remove(wreck);
        Set(__0.health, "healthState", PawnHealthState.Mobile);
        __result = true;
        return false;
    }

    private static void MechaSelfShield(RuntimeFixture fixture)
    {
        using var world = new GolemMap();
        using var patches = new NativeBoundaries();
        patches.ReplacePlacement();
        SkipLightning(patches);
        SkipDefOfWarning(patches);
        patches.Replace(typeof(TM_Action).GetMethod(nameof(TM_Action.DisplayShield))!, nameof(Skip));
        var pawn = world.AddActiveGolem(600f);
        var comp = pawn.Golem;
        Set(pawn.jobs, "curJob", new Job { def = new JobDef { defName = "GolemTestIdle" } });
        var xml = XDocument.Load(Path.Combine(fixture.Repository, "v1.7", "Defs", "GolemDefs", "Abilities_Golem.xml"))
            .Root!.Elements().Single(e => (string?)e.Element("defName") == "TM_Mecha-Golem_ShieldSelf");
        var shieldXml = xml.Element("effects")!.Elements().Single();
        var def = new TM_GolemAbilityDef
        {
            defName = (string)xml.Element("defName")!,
            requiredNeed = comp.Energy.def,
            needCost = (float)xml.Element("needCost")!,
            warmupTicks = (int)xml.Element("warmupTicks")!,
            cooldownTicks = (int)xml.Element("cooldownTicks")!,
            autocasting = new TM_Autocast { type = AutocastType.OnSelf, targetType = "Pawn",
                drafted = true, undrafted = true, includeSelf = true, requiresLoS = false, maxRange = 2f },
            effects = [new CompProperties_GolemAbilityEffect_ShieldPawn { shieldAmount80 = (float)shieldXml.Element("shieldAmount80")!,
                effectLevelModifier = (float)shieldXml.Element("effectLevelModifier")! }]
        };
        var ability = new TM_GolemAbility(def, level: 1);
        Set(comp, "abilityList", new List<TM_GolemAbility> { ability });
        comp.minEnergyPctForAbilities = 0f;
        comp.Energy.energyEfficiency = .5f;
        var injury = new Hediff_Injury { pawn = pawn, def = new HediffDef { defName = "GolemTestInjury", injuryProps = new InjuryProps() } };
        Set(injury, "severityInt", 5f);
        pawn.health.hediffSet.hediffs.Add(injury);

        var oldShield = TorannMagicDefOf.TM_MagicShieldHD;
        var oldBar = EffecterDefOf.ProgressBar;
        var shieldDef = new HediffDef { defName = "GolemTestMagicShield", maxSeverity = 1f };
        TorannMagicDefOf.TM_MagicShieldHD = shieldDef;
        EffecterDefOf.ProgressBar = new EffecterDef { children = [new SubEffecterDef { subEffecterClass = typeof(SubEffecter_ProgressBar) }] };
        patches.Replace(typeof(Effecter).GetMethod(nameof(Effecter.EffectTick))!, nameof(Skip));
        var shield = new Hediff { pawn = pawn, def = shieldDef };
        pawn.health.hediffSet.hediffs.Add(shield);
        try
        {
            Set(Find.TickManager, "ticksGameInt", 1200);
            comp.Energy.CurLevel = 99f;
            comp.TryUseAbilities();
            Check.Equal<TM_GolemAbility?>(null, comp.ActiveAbility, "99 energy cannot pay the 100-energy shield cost");
            Check.Equal(99f, comp.Energy.CurLevel, "failed admission never spends charge");
            comp.Energy.CurLevel = 100f;
            Check.Equal(true, GolemAbilityWorker.CanUseAbility(pawn, def), "exact cost is eligible");
            Check.Equal(100f, comp.Energy.CurLevel, "checking eligibility is read-only");
            comp.Energy.CurLevel = 175f;
            comp.TryUseAbilities();
            Check.Same(ability, comp.ActiveAbility, "eligible self-shield starts");
            Check.Equal(75f, comp.Energy.CurLevel, "starting the cast charges once");
            for (int i = 0; i < def.warmupTicks; i++) comp.UseAbility();
            Check.Equal(0f, shield.Severity, "no shield before warmup is complete");
            comp.UseAbility();
            Check.Equal(.576f, MathF.Round(shield.Severity, 4), "the completed cast applies the shield to the caster");
            Check.Equal<TM_GolemAbility?>(null, comp.ActiveAbility, "single burst ends the cast");
            Check.Equal(75f, comp.Energy.CurLevel, "the actual shield effect does not charge again");
            comp.Energy.CurLevel = 100f;
            Set(Find.TickManager, "ticksGameInt", 1201);
            comp.TryUseAbilities();
            Check.Equal<TM_GolemAbility?>(null, comp.ActiveAbility, "cooldown blocks another cast");
            Check.Equal(100f, comp.Energy.CurLevel, "cooldown rejection spends nothing");
        }
        finally
        {
            TorannMagicDefOf.TM_MagicShieldHD = oldShield;
            EffecterDefOf.ProgressBar = oldBar;
        }
    }

    private static void VanillaMeleeModesParry(RuntimeFixture fixture)
    {
        using var world = new GolemMap();
        using var language = GolemLanguage(fixture, "VMM_MoteText_Parry");
        var pawn = world.AddDormantGolem(600f).GolemPawn;
        var oldAdapter = GolemHooks.Parry;
        var parry = new StatDef { defName = "VMM_MeleeParryChance" };
        var counter = new StatDef { defName = "VMM_MeleeCounterChance" };
        var unrelated = new StatDef { defName = "GolemTestUnrelatedStat" };
        void AddOffsets(params StatModifier[] offsets) => pawn.health.hediffSet.hediffs.Add(new Hediff
        {
            pawn = pawn,
            def = new HediffDef { stages = [new HediffStage { statOffsets = [.. offsets] }] }
        });

        AddOffsets(new StatModifier { stat = parry, value = .25f }, new StatModifier { stat = counter, value = .125f });
        AddOffsets(new StatModifier { stat = unrelated, value = 1f }, new StatModifier { stat = parry, value = .125f });
        try
        {
            GolemHooks.Parry = null;
            Check.Equal(0f, GolemHooks.ParryChanceOffset(pawn), "base game does not borrow vendor offsets without the adapter");
            Check.Equal("base parry", GolemHooks.ParryText(pawn, "base parry"), "base text works without the adapter");
            string path = Environment.GetEnvironmentVariable("RWOM_INTEGRATIONS_ASSEMBLY")
                ?? throw new InvalidOperationException("The regression runner must set RWOM_INTEGRATIONS_ASSEMBLY.");
            var adapter = Assembly.LoadFrom(path).GetType("TorannMagic.Integrations.Golems.VanillaMeleeModes.VmmGolemParryAdapter", true)!;
            GolemHooks.Parry = (IGolemParryAdapter)Activator.CreateInstance(adapter)!;
            Check.Equal(.375f, GolemHooks.ParryChanceOffset(pawn), "matching vendor parry offsets stack across hediffs");
            Check.Equal(.125f, GolemHooks.CounterChanceOffset(pawn), "only vendor counter modifiers affect counter chance");
            Check.Equal("VMM_MoteText_Parry", GolemHooks.ParryText(pawn, "base parry"), "adapter uses available vendor text");
            Check.Equal("base counter", GolemHooks.CounterText(pawn, "base counter"), "missing vendor text falls back to RoM");
        }
        finally { GolemHooks.Parry = oldAdapter; }
    }
}
