using System.Reflection;
using System.Runtime.CompilerServices;
using RimWorld;
using TorannMagic;
using TorannMagic.Diagnostics;
using Verse;

namespace RWoM.RegressionTests;

internal static class BenchWorkerDiagnosticsTests
{
    public static IEnumerable<TestCase> Cases()
    {
        yield return new("BenchWorkerDiagnostics.CoreApi.RegistryAndIsolation", CoreApiRegistryAndIsolation);
        yield return new("BenchWorkerDiagnostics.Inspector.DiscoveryCoversAddonsAndCore", InspectorDiscoveryCoversAddonsAndCore);
        yield return new("BenchWorkerDiagnostics.Inspector.EvaluatePawnReadOnly", InspectorEvaluatePawnReadOnly);
        yield return new("BenchWorkerDiagnostics.Inspector.PerRecipeBreakdownAndRestrictions", InspectorPerRecipeBreakdownAndRestrictions);
        yield return new("BenchWorkerDiagnostics.Integrations.HookReporterReportsHarmonyOwners", IntegrationHookReporterReportsHarmonyOwners);
    }

    public class DynamicInterfaceProxy : DispatchProxy
    {
        public Func<MethodInfo, object?[]?, object?>? Handler;
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
            => Handler != null && targetMethod != null ? Handler(targetMethod, args) : null;
    }

    private static object CreateProxy(Type iface, Func<MethodInfo, object?[]?, object?> handler)
    {
        var create = typeof(DispatchProxy).GetMethod(nameof(DispatchProxy.Create), [typeof(Type), typeof(Type)])!;
        var proxy = create.Invoke(null, [iface, typeof(DynamicInterfaceProxy)])!;
        ((DynamicInterfaceProxy)proxy).Handler = handler;
        return proxy;
    }

    private static Type CoreDiagnosticsType()
        => Assembly.Load("TorannMagic.Core").GetType("TorannMagic.Core.BenchWorkerDiagnostics", throwOnError: true)!;

    private static Type CoreCheckInterface()
        => Assembly.Load("TorannMagic.Core").GetType("TorannMagic.Core.IBenchWorkerCheck", throwOnError: true)!;

    private static Type CoreHookInterface()
        => Assembly.Load("TorannMagic.Core").GetType("TorannMagic.Core.IBenchHookReporter", throwOnError: true)!;

    private static ThingDef MakeDef(string defName, Type? thingClass = null, string? packageId = null)
    {
        var td = (ThingDef)RuntimeHelpers.GetUninitializedObject(typeof(ThingDef));
        td.defName = defName;
        td.label = defName;
        td.thingClass = thingClass ?? typeof(Building_WorkTable);
        td.comps = new List<CompProperties>();
        td.building = new BuildingProperties();
        if (packageId != null)
        {
            var pack = (ModContentPack)RuntimeHelpers.GetUninitializedObject(typeof(ModContentPack));
            typeof(ModContentPack).GetField("packageIdInt", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(pack, packageId.ToLowerInvariant());
            td.modContentPack = pack;
        }
        return td;
    }

    private static Building_WorkTable MakeBench(ThingDef def)
    {
        var b = (Building_WorkTable)RuntimeHelpers.GetUninitializedObject(typeof(Building_WorkTable));
        b.def = def;
        b.billStack = new BillStack(b);
        return b;
    }

    private static void CoreApiRegistryAndIsolation(RuntimeFixture f)
    {
        var api = CoreDiagnosticsType();
        var regBench = api.GetMethod("RegisterBench")!;
        var unregBench = api.GetMethod("UnregisterBench")!;
        var isRegStr = api.GetMethod("IsRegisteredBench", [typeof(string)])!;
        var isRegDef = api.GetMethod("IsRegisteredBench", [typeof(ThingDef)])!;
        var regVerProp = api.GetProperty("RegistryVersion")!;
        var regCheck = api.GetMethod("RegisterCheck")!;
        var unregCheck = api.GetMethod("UnregisterCheck")!;
        var runChecks = api.GetMethod("RunChecks")!;
        var regHook = api.GetMethod("RegisterHookReporter")!;
        var unregHook = api.GetMethod("UnregisterHookReporter")!;
        var collectHooks = api.GetMethod("CollectHooks")!;
        var regOpener = api.GetMethod("RegisterDialogOpener")!;
        var openDialog = api.GetMethod("OpenDialog")!;

        string benchName = "TestAddonBench_" + Guid.NewGuid().ToString("N");
        var benchDef = MakeDef(benchName);
        var bench = MakeBench(benchDef);
        var pawn = (Pawn)RuntimeHelpers.GetUninitializedObject(typeof(Pawn));

        int v0 = (int)regVerProp.GetValue(null)!;
        Check.Equal(false, (bool)isRegStr.Invoke(null, [benchName])!, "unregistered bench returns false");
        Check.Equal(true, (bool)regBench.Invoke(null, [benchName])!, "register succeeds");
        Check.Equal(false, (bool)regBench.Invoke(null, [benchName])!, "duplicate register returns false");
        Check.Equal(true, (int)regVerProp.GetValue(null)! > v0, "RegistryVersion increments on register");
        Check.Equal(true, (bool)isRegDef.Invoke(null, [benchDef])!, "ThingDef overload recognizes registered bench");

        Check.Equal(true, (bool)unregBench.Invoke(null, [benchName])!, "unregister succeeds");
        Check.Equal(false, (bool)isRegStr.Invoke(null, [benchName])!, "unregistered bench no longer listed");

        string badId = "test.bad." + Guid.NewGuid().ToString("N");
        string goodId = "test.good." + Guid.NewGuid().ToString("N");
        object badCheck = CreateProxy(CoreCheckInterface(), (m, a) =>
        {
            if (m.Name == "get_Id") return badId;
            if (m.Name == "AppliesTo") return true;
            if (m.Name == "Evaluate") throw new InvalidOperationException("boom");
            return null;
        });
        object goodCheck = CreateProxy(CoreCheckInterface(), (m, a) =>
        {
            if (m.Name == "get_Id") return goodId;
            if (m.Name == "AppliesTo") return ReferenceEquals(a?[0], bench);
            if (m.Name == "Evaluate")
            {
                ((List<string>)a![3]!).Add("custom-reason");
                return null;
            }
            return null;
        });

        string hookId = "test.hook." + Guid.NewGuid().ToString("N");
        object hook = CreateProxy(CoreHookInterface(), (m, a) =>
        {
            if (m.Name == "get_Id") return hookId;
            if (m.Name == "CollectHooks")
            {
                ((List<string>)a![1]!).Add("custom-hook-line");
                return null;
            }
            return null;
        });

        var openerField = api.GetField("dialogOpener", BindingFlags.Static | BindingFlags.NonPublic)!;
        var prevOpener = openerField.GetValue(null);
        try
        {
            Check.Equal(true, (bool)regCheck.Invoke(null, [badCheck])!, "register throwing check");
            Check.Equal(true, (bool)regCheck.Invoke(null, [goodCheck])!, "register healthy check");
            var reasons = new List<string>();
            runChecks.Invoke(null, [bench, pawn, null, reasons]);
            // Clear expected Log.ErrorOnce emitted by the throwing check isolation test.
            RuntimeLog.Clear();
            Check.Equal(true, reasons.Contains("custom-reason"), "healthy check still ran after throwing check");

            Check.Equal(true, (bool)regHook.Invoke(null, [hook])!, "register hook reporter");
            var hooks = new List<string>();
            collectHooks.Invoke(null, [bench, hooks]);
            Check.Equal(true, hooks.Contains("custom-hook-line"), "hook reporter populated output");

            Thing? opened = null;
            regOpener.Invoke(null, [(Action<Thing>)(t => opened = t)]);
            Check.Equal(false, (bool)openDialog.Invoke(null, [null])!, "OpenDialog rejects null bench");
            Check.Equal(true, (bool)openDialog.Invoke(null, [bench])!, "OpenDialog returns true with registered opener");
            Check.Same(bench, opened, "OpenDialog forwarded the bench instance");
        }
        finally
        {
            unregCheck.Invoke(null, [badId, badCheck]);
            unregCheck.Invoke(null, [goodId, goodCheck]);
            unregHook.Invoke(null, [hookId, hook]);
            openerField.SetValue(null, prevOpener);
        }
    }

    private static void InspectorDiscoveryCoversAddonsAndCore(RuntimeFixture f)
    {
        var api = CoreDiagnosticsType();
        var regBench = api.GetMethod("RegisterBench")!;
        var unregBench = api.GetMethod("UnregisterBench")!;

        var oldWg = DefDatabase<WorkGiverDef>.AllDefsListForReading.ToArray();
        var oldThings = DefDatabase<ThingDef>.AllDefsListForReading.ToArray();
        var oldGame = Current.Game;
        var coreBenchDef = MakeDef("ThirdPartyMagicBench", typeof(Building_WorkTable), "someone.other");
        try
        {
            var fakeGame = (Game)RuntimeHelpers.GetUninitializedObject(typeof(Game));
            var world = (RimWorld.Planet.World)RuntimeHelpers.GetUninitializedObject(typeof(RimWorld.Planet.World));
            var fm = new FactionManager();
            var playerFaction = (Faction)RuntimeHelpers.GetUninitializedObject(typeof(Faction));
            typeof(FactionManager).GetField("ofPlayer", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(fm, playerFaction);
            world.factionManager = fm;
            typeof(Game).GetField("worldInt", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(fakeGame, world);
            Current.Game = fakeGame;
            var forgeDef = MakeDef("TableArcaneForge", typeof(Building_TMArcaneForge), "torann.arimworldofmagic");
            var rwomBenchDef = MakeDef("TM_AlchemyTable", typeof(Building_WorkTable), "torann.arimworldofmagic");
            var addonBenchDef = MakeDef("TM_AetherCrucible", typeof(Building_WorkTable), "huginn.rwom.aetherappliance");
            var magicCapBenchDef = MakeDef("CustomMagicCapBench", typeof(Building_WorkTable), "third.party");
            var vanillaBenchDef = MakeDef("TableSculpting", typeof(Building_WorkTable), "ludeon.rimworld");

            var magicWorkType = new WorkTypeDef { defName = "TM_Magic", labelShort = "magic" };
            var magicCap = new PawnCapacityDef { defName = "MagicManipulation", label = "magic manipulation" };
            var magicWg = new WorkGiverDef
            {
                defName = "DoBillsMagicCap",
                giverClass = typeof(WorkGiver_DoBill),
                workType = magicWorkType,
                requiredCapacities = new List<PawnCapacityDef> { magicCap },
                fixedBillGiverDefs = new List<ThingDef> { magicCapBenchDef }
            };
            var vanillaWg = new WorkGiverDef
            {
                defName = "DoBillsSculpt",
                giverClass = typeof(WorkGiver_DoBill),
                workType = new WorkTypeDef { defName = "Art", labelShort = "art" },
                fixedBillGiverDefs = new List<ThingDef> { vanillaBenchDef }
            };

            DefDatabase<ThingDef>.Clear();
            foreach (var td in new[] { forgeDef, rwomBenchDef, addonBenchDef, magicCapBenchDef, coreBenchDef, vanillaBenchDef })
                DefDatabase<ThingDef>.Add(td);
            DefDatabase<WorkGiverDef>.Clear();
            DefDatabase<WorkGiverDef>.Add(magicWg);
            DefDatabase<WorkGiverDef>.Add(vanillaWg);

            var forge = (Building_TMArcaneForge)RuntimeHelpers.GetUninitializedObject(typeof(Building_TMArcaneForge));
            forge.def = forgeDef;
            Check.Equal(true, BenchWorkerInspector.ShouldShowGizmo(forge), "Arcane Forge shows gizmo");
            Check.Equal(true, BenchWorkerInspector.ShouldShowGizmo(MakeBench(rwomBenchDef)), "RWoM bench shows gizmo");
            Check.Equal(true, BenchWorkerInspector.ShouldShowGizmo(MakeBench(addonBenchDef)), "huginn.rwom.* addon bench shows gizmo with zero addon edits");
            Check.Equal(true, BenchWorkerInspector.ShouldShowGizmo(MakeBench(magicCapBenchDef)), "bench using MagicManipulation/TM_Magic workgiver shows gizmo");
            Check.Equal(false, BenchWorkerInspector.ShouldShowGizmo(MakeBench(vanillaBenchDef)), "unrelated vanilla bench stays hidden");
            Check.Equal(false, BenchWorkerInspector.ShouldShowGizmo(MakeBench(coreBenchDef)), "unregistered third-party bench stays hidden");

            Check.Equal(true, (bool)regBench.Invoke(null, [coreBenchDef.defName])!, "Core RegisterBench succeeds");
            Check.Equal(true, BenchWorkerInspector.ShouldShowGizmo(MakeBench(coreBenchDef)), "Core-registered bench shows gizmo");

            var enemyFaction = (Faction)RuntimeHelpers.GetUninitializedObject(typeof(Faction));
            var enemyBench = MakeBench(rwomBenchDef);
            typeof(Thing).GetField("factionInt", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(enemyBench, enemyFaction);
            Check.Equal(false, BenchWorkerInspector.ShouldShowGizmo(enemyBench), "non-player faction bench hides gizmo");
        }
        finally
        {
            unregBench.Invoke(null, [coreBenchDef.defName]);
            DefDatabase<WorkGiverDef>.Clear();
            foreach (var wg in oldWg) DefDatabase<WorkGiverDef>.Add(wg);
            DefDatabase<ThingDef>.Clear();
            foreach (var td in oldThings) DefDatabase<ThingDef>.Add(td);
            Current.Game = oldGame;
        }
    }

    private static Pawn MakePawn(string name)
    {
        var p = (Pawn)RuntimeHelpers.GetUninitializedObject(typeof(Pawn));
        var pd = (ThingDef)RuntimeHelpers.GetUninitializedObject(typeof(ThingDef));
        pd.defName = "Human";
        pd.label = "human";
        pd.race = new RaceProperties { intelligence = Intelligence.Humanlike };
        p.def = pd;
        p.Name = new NameSingle(name);
        p.health = new Pawn_HealthTracker(p) { hediffSet = new HediffSet(p) };
        typeof(ThingWithComps).GetField("comps", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(p, new List<ThingComp>());
        return p;
    }

    public static bool ReturnTrueForbid(ref bool __result)
    {
        __result = true;
        return false;
    }

    private static void InspectorEvaluatePawnReadOnly(RuntimeFixture f)
    {
        var api = CoreDiagnosticsType();
        var regCheck = api.GetMethod("RegisterCheck")!;
        var unregCheck = api.GetMethod("UnregisterCheck")!;
        RuntimeLog.EnsureHeadlessDefOfInitialized(typeof(BillRepeatModeDefOf));
        RuntimeLog.EnsureHeadlessDefOfInitialized(typeof(BillStoreModeDefOf));
        var oldGame = Current.Game;
        var oldRepeat = BillRepeatModeDefOf.Forever;

        string checkId = "test.inspector.check." + Guid.NewGuid().ToString("N");
        object customCheck = CreateProxy(CoreCheckInterface(), (m, a) =>
        {
            if (m.Name == "get_Id") return checkId;
            if (m.Name == "AppliesTo") return true;
            if (m.Name == "Evaluate")
            {
                ((List<string>)a![3]!).Add("AddonBlocked");
                return null;
            }
            return null;
        });

        try
        {
            var fakeGame = (Game)RuntimeHelpers.GetUninitializedObject(typeof(Game));
            fakeGame.tickManager = (TickManager)RuntimeHelpers.GetUninitializedObject(typeof(TickManager));
            fakeGame.uniqueIDsManager = new UniqueIDsManager();
            fakeGame.questManager = new QuestManager();
            Current.Game = fakeGame;
            BillRepeatModeDefOf.Forever ??= new BillRepeatModeDef { defName = "Forever" };

            var forgeDef = MakeDef("TableArcaneForge", typeof(Building_TMArcaneForge), "torann.arimworldofmagic");
            var forge = (Building_TMArcaneForge)RuntimeHelpers.GetUninitializedObject(typeof(Building_TMArcaneForge));
            forge.def = forgeDef;
            forge.billStack = new BillStack(forge);

            var magicWt = new WorkTypeDef { defName = "TM_Magic", labelShort = "magic" };
            var otherWt = new WorkTypeDef { defName = "Crafting", labelShort = "crafting" };
            var wgDef = new WorkGiverDef
            {
                defName = "DoBillsArcaneForge",
                giverClass = typeof(WorkGiver_DoMagicBill),
                workType = magicWt,
                fixedBillGiverDefs = new List<ThingDef> { forgeDef }
            };

            // 1. Clean pawn passes with zero reasons
            var cleanPawn = MakePawn("Aria");
            var cleanEntry = BenchWorkerInspector.EvaluatePawn(forge, forge, cleanPawn, wgDef);
            Check.Equal(true, cleanEntry.CanWork, "clean pawn can work");
            Check.Equal(0, cleanEntry.Reasons.Count, "clean pawn has no blocking reasons");

            // 2. Dead pawn blocked immediately
            var deadPawn = MakePawn("DeadMage");
            typeof(Pawn_HealthTracker).GetField("healthState", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(deadPawn.health, PawnHealthState.Dead);
            var deadEntry = BenchWorkerInspector.EvaluatePawn(forge, forge, deadPawn, wgDef);
            Check.Equal(false, deadEntry.CanWork, "dead pawn cannot work");
            Check.Equal(true, deadEntry.Reasons.Count > 0, "dead pawn reports reason");

            // 3. Drafted pawn blocked
            var draftedPawn = MakePawn("DraftedMage");
            draftedPawn.drafter = new Pawn_DraftController(draftedPawn);
            typeof(Pawn_DraftController).GetField("draftedInt", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(draftedPawn.drafter, true);
            var draftedEntry = BenchWorkerInspector.EvaluatePawn(forge, forge, draftedPawn, wgDef);
            Check.Equal(false, draftedEntry.CanWork, "drafted pawn cannot work");

            // 4. Low mana pawn blocked on Arcane Forge
            var lowManaPawn = MakePawn("DryMage");
            var compMagic = (CompAbilityUserMagic)RuntimeHelpers.GetUninitializedObject(typeof(CompAbilityUserMagic));
            compMagic.parent = lowManaPawn;
            var mana = (Need_Mana)RuntimeHelpers.GetUninitializedObject(typeof(Need_Mana));
            mana.def = TorannMagicDefOf.TM_Mana ?? new NeedDef { defName = "TM_Mana", needClass = typeof(Need_Mana) };
            typeof(Need_Mana).GetField("curLevelInt", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(mana, 0.25f);
            typeof(Need).GetField("pawn", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(mana, lowManaPawn);
            lowManaPawn.needs = new Pawn_NeedsTracker(lowManaPawn);
            typeof(Pawn_NeedsTracker).GetField("needs", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(lowManaPawn.needs, new List<Need> { mana });
            lowManaPawn.AllComps.Add(compMagic);
            var lowManaEntry = BenchWorkerInspector.EvaluatePawn(forge, forge, lowManaPawn, wgDef);
            Check.Equal(false, lowManaEntry.CanWork, "low mana pawn cannot work at Arcane Forge");
            Check.Equal(true, lowManaEntry.Reasons.Any(r => r.Contains("25")),
                $"low mana reason displays current mana (25 / 50); got: {string.Join(" | ", lowManaEntry.Reasons)} (mana={compMagic.Mana?.CurLevel})");

            // 5. Bill requiredGiverWorkType mismatch + JobFailReason preservation
            var mismatchRecipe = new RecipeDef
            {
                defName = "TM_Mismatch",
                label = "mismatch recipe",
                requiredGiverWorkType = otherWt,
                ingredients = new List<IngredientCount>(),
                skillRequirements = new List<SkillRequirement>(),
                defaultIngredientFilter = new ThingFilter(),
                fixedIngredientFilter = new ThingFilter()
            };
            var bill = new Bill_Production(mismatchRecipe) { repeatMode = BillRepeatModeDefOf.Forever, billStack = forge.billStack };
            typeof(BillStack).GetField("bills", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(forge.billStack, new List<Bill> { bill });

            Verse.AI.JobFailReason.Is("PreExistingReason");
            var mismatchEntry = BenchWorkerInspector.EvaluatePawn(forge, forge, cleanPawn, wgDef);
            Check.Equal(false, mismatchEntry.CanWork, "bill work type mismatch blocks pawn");
            Check.Equal(true, mismatchEntry.Reasons.Any(r => r.Contains("Crafting") && r.Contains("TM_Magic")),
                "mismatch reason names both required and bench work types");
            Check.Equal("PreExistingReason", Verse.AI.JobFailReason.Reason, "JobFailReason is preserved after EvaluatePawn");
            Verse.AI.JobFailReason.Clear();

            // 6. Custom Core IBenchWorkerCheck appends reason
            typeof(BillStack).GetField("bills", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(forge.billStack, new List<Bill>());
            Check.Equal(true, (bool)regCheck.Invoke(null, [customCheck])!, "register custom check");
            var customEntry = BenchWorkerInspector.EvaluatePawn(forge, forge, cleanPawn, wgDef);
            Check.Equal(false, customEntry.CanWork, "custom Core check blocks pawn");
            Check.Equal(true, customEntry.Reasons.Contains("AddonBlocked"), "custom Core check reason included");
        }
        finally
        {
            unregCheck.Invoke(null, [checkId, customCheck]);
            Verse.AI.JobFailReason.Clear();
            BillRepeatModeDefOf.Forever = oldRepeat;
            Current.Game = oldGame;
        }
    }

    private static void InspectorPerRecipeBreakdownAndRestrictions(RuntimeFixture f)
    {
        RuntimeLog.EnsureHeadlessDefOfInitialized(typeof(BillRepeatModeDefOf));
        RuntimeLog.EnsureHeadlessDefOfInitialized(typeof(BillStoreModeDefOf));
        var oldGame = Current.Game;
        var oldRepeat = BillRepeatModeDefOf.Forever;
        try
        {
            var fakeGame = (Game)RuntimeHelpers.GetUninitializedObject(typeof(Game));
            fakeGame.tickManager = (TickManager)RuntimeHelpers.GetUninitializedObject(typeof(TickManager));
            fakeGame.uniqueIDsManager = new UniqueIDsManager();
            fakeGame.questManager = new QuestManager();
            Current.Game = fakeGame;
            BillRepeatModeDefOf.Forever ??= new BillRepeatModeDef { defName = "Forever" };

            var forgeDef = MakeDef("TableArcaneForge", typeof(Building_TMArcaneForge), "torann.arimworldofmagic");
            var forge = (Building_TMArcaneForge)RuntimeHelpers.GetUninitializedObject(typeof(Building_TMArcaneForge));
            forge.def = forgeDef;
            forge.billStack = new BillStack(forge);

            var magicWt = new WorkTypeDef { defName = "TM_Magic", labelShort = "magic" };
            var craftingSkill = new SkillDef { defName = "Crafting", label = "crafting" };
            var wgDef = new WorkGiverDef
            {
                defName = "DoBillsArcaneForge",
                giverClass = typeof(WorkGiver_DoMagicBill),
                workType = magicWt,
                fixedBillGiverDefs = new List<ThingDef> { forgeDef }
            };

            var aria = MakePawn("Aria");
            var boris = MakePawn("Boris");

            var recipeOk = new RecipeDef
            {
                defName = "TM_Manaweave",
                label = "manaweave",
                ingredients = new List<IngredientCount>(),
                skillRequirements = new List<SkillRequirement>(),
                defaultIngredientFilter = new ThingFilter(),
                fixedIngredientFilter = new ThingFilter()
            };
            var recipeRestricted = new RecipeDef
            {
                defName = "TM_ArcanePlate",
                label = "arcane plate",
                workSkill = craftingSkill,
                ingredients = new List<IngredientCount>(),
                skillRequirements = new List<SkillRequirement>(),
                defaultIngredientFilter = new ThingFilter(),
                fixedIngredientFilter = new ThingFilter()
            };

            var billOk = new Bill_Production(recipeOk) { repeatMode = BillRepeatModeDefOf.Forever, billStack = forge.billStack };
            var billBorisOnly = new Bill_Production(recipeRestricted) { repeatMode = BillRepeatModeDefOf.Forever, billStack = forge.billStack };
            billBorisOnly.SetPawnRestriction(boris);
            typeof(BillStack).GetField("bills", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(forge.billStack, new List<Bill> { billOk, billBorisOnly });

            // All-active mode: Aria can still work because billOk is runnable,
            // yet per-recipe breakdown flags billBorisOnly specifically.
            var allEntry = BenchWorkerInspector.EvaluatePawn(forge, forge, aria, wgDef);
            Check.Equal(true, allEntry.CanWork, "Aria can work when at least one active recipe is runnable");
            Check.Equal(2, allEntry.BillStatuses.Count, "all-active mode populates status for both active bills");
            Check.Equal(true, allEntry.BillStatuses[0].CanStart, "billOk is runnable for Aria");
            Check.Equal(false, allEntry.BillStatuses[1].CanStart, "billBorisOnly is blocked for Aria");
            Check.Equal(true, allEntry.BillStatuses[1].Reasons.Any(r => r.Contains("Boris")),
                $"billBorisOnly reports pawn restriction owner Boris; got: {string.Join(" | ", allEntry.BillStatuses[1].Reasons)}");

            // Focused single-recipe mode: Aria is blocked for billBorisOnly.
            var focusedEntry = BenchWorkerInspector.EvaluatePawn(forge, forge, aria, wgDef, billBorisOnly);
            Check.Equal(false, focusedEntry.CanWork, "Aria is blocked when inspecting billBorisOnly directly");
            Check.Equal(1, focusedEntry.BillStatuses.Count, "focused mode evaluates only selected bill");
            Check.Equal(true, focusedEntry.Reasons.Any(r => r.Contains("Boris")),
                "focused mode surfaces the pawn restriction reason at top level");

            // Skill range restriction on specific bill.
            var billSkillRange = new Bill_Production(recipeRestricted) { repeatMode = BillRepeatModeDefOf.Forever, billStack = forge.billStack, allowedSkillRange = new IntRange(8, 20) };
            aria.kindDef = new PawnKindDef { defName = "Colonist" };
            aria.story = new Pawn_StoryTracker(aria) { traits = new TraitSet(aria) };
            aria.skills = new Pawn_SkillTracker(aria);
            var rec = new SkillRecord(aria, craftingSkill) { levelInt = 4 };
            aria.skills.skills.Add(rec);
            var skillStatus = BenchWorkerInspector.EvaluateBillForPawn(billSkillRange, aria, wgDef, checkActive: true);
            // Vanilla Bill.PawnAllowedToStartAnew translates "UnderAllowedSkill" which logs in headless without an active language.
            RuntimeLog.Clear();
            Check.Equal(false, skillStatus.CanStart, "skill level below allowedSkillRange blocks bill");
            Check.Equal(true, skillStatus.Reasons.Any(r => r.Contains("8-20") && r.Contains("4")),
                $"allowedSkillRange reason shows level and range; got: {string.Join(" | ", skillStatus.Reasons)}");

            // Inactive (suspended) selected bill reports inactive reason.
            billOk.suspended = true;
            var inactiveStatus = BenchWorkerInspector.EvaluateBillForPawn(billOk, aria, wgDef, checkActive: true);
            Check.Equal(false, inactiveStatus.CanStart, "suspended bill is flagged inactive");
            Check.Equal(true, inactiveStatus.Reasons.Any(r => r.IndexOf("inactive", StringComparison.OrdinalIgnoreCase) >= 0),
                $"suspended bill reports inactive reason; got: {string.Join(" | ", inactiveStatus.Reasons)}");
        }
        finally
        {
            Verse.AI.JobFailReason.Clear();
            BillRepeatModeDefOf.Forever = oldRepeat;
            Current.Game = oldGame;
        }
    }

    private static void IntegrationHookReporterReportsHarmonyOwners(RuntimeFixture f)
    {
        string? integrationsDll = Environment.GetEnvironmentVariable("RWOM_INTEGRATIONS_ASSEMBLY");
        Check.Equal(true, !string.IsNullOrEmpty(integrationsDll) && File.Exists(integrationsDll), "RWOM_INTEGRATIONS_ASSEMBLY is built and available");
        var asm = Assembly.LoadFrom(integrationsDll!);
        var diagType = asm.GetType("TorannMagic.Integrations.BenchDiagnosticsIntegration", throwOnError: true)!;
        diagType.GetMethod("Install", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, null);

        var harmonyAsm = Assembly.Load("0Harmony");
        var harmonyType = harmonyAsm.GetType("HarmonyLib.Harmony")!;
        var hmType = harmonyAsm.GetType("HarmonyLib.HarmonyMethod")!;
        string ownerId = "rwom.regression.hooktest." + Guid.NewGuid().ToString("N");
        var harmony = Activator.CreateInstance(harmonyType, ownerId)!;
        var retTrue = Activator.CreateInstance(hmType, typeof(BenchWorkerDiagnosticsTests).GetMethod(nameof(ReturnTrueForbid))!)!;
        var target = typeof(ForbidUtility).GetMethod(nameof(ForbidUtility.IsForbidden), [typeof(Thing), typeof(Pawn)]);

        try
        {
            harmonyType.GetMethod("Patch")!.Invoke(harmony, [target, retTrue, null, null, null]);
            var lines = new List<string>();
            var bench = MakeBench(MakeDef("TableArcaneForge", typeof(Building_TMArcaneForge)));
            CoreDiagnosticsType().GetMethod("CollectHooks")!.Invoke(null, [bench, lines]);
            Check.Equal(true, lines.Any(l => l.Contains("ForbidUtility.IsForbidden") && l.Contains(ownerId)),
                $"BenchDiagnosticsIntegration reports Harmony patch owner {ownerId}; got: {string.Join(" | ", lines)}");
        }
        finally
        {
            harmonyType.GetMethod("UnpatchAll")!.Invoke(harmony, [ownerId]);
        }
    }
}
