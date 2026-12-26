using System.Collections;
using System.Reflection;
using RimWorld;
using RimWorld.Planet;
using TorannMagic;
using TorannMagic.Golems;
using TorannMagic.Golems.Extended;
using TorannMagic.ModOptions;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace RWoM.RegressionTests;

internal static partial class GolemBehaviorTests
{
    private static void TransferHandoff(RuntimeFixture fixture, bool portal)
    {
        using var world = new GolemMap();
        using var patches = new NativeBoundaries();
        using var language = GolemLanguage(fixture,
            "TM_GolemCaravanWoke", "TM_GolemPortalWoke", "ColonistsSection", "SlavesSection",
            "PrisonersSection", "CaptureSection", "AnimalsSection", "MechsSection", "EntitiesSection");
        patches.ReplacePlacement();
        patches.Replace(typeof(Messages).GetMethod(nameof(Messages.Message),
            [typeof(string), typeof(MessageTypeDef), typeof(bool)])!, nameof(Skip));
        PatchRestJobs(patches);

        var leftBehind = world.AddDormantGolem(600f).GolemPawn;
        var selected = world.AddDormantGolem(600f).GolemPawn;
        var lowCharge = world.AddDormantGolem(50f).GolemPawn;
        Window dialog;
        if (portal)
        {
            var entry = Blank<Dialog_EnterPortal>();
            var mapPortal = Blank<MapPortal>();
            Set(mapPortal, "mapIndexOrState", (sbyte)world.Map.Index);
            Set(entry, "portal", mapPortal);
            dialog = entry;
            GolemCaravanWake.PortalPostOpen_Prefix(entry);
        }
        else
        {
            var caravan = world.CaravanDialog();
            dialog = caravan;
            GolemCaravanWake.PostOpen_Prefix(caravan);
        }

        void Close()
        {
            if (portal) GolemCaravanWake.PortalPostClose_Postfix(dialog);
            else GolemCaravanWake.PostClose_Postfix();
        }

        JobDef oldGoto = JobDefOf.Goto;
        JobDefOf.Goto = new JobDef { defName = "GolemTestGoto" };
        try
        {
            var transfers = new List<TransferableOneWay>();
            Set(dialog, "transferables", transfers);
            dialog.GetType().GetMethod("AddPawnsToTransferables", Fields)!.Invoke(dialog, null);
            Check.Equal(2, transfers.Count, "native dialog lists the two woken golems, not the dormant one");
            var visible = CachePawnSection(patches, transfers);
            Check.Equal(2, visible.Count, "lazy colonist section retains both golems");
            Check.Equal(true, visible.Any(t => t.AnyThing == leftBehind), "left-behind golem was selectable");
            Check.Equal(true, visible.Any(t => t.AnyThing == selected), "departing golem was selectable");
            Check.Equal(false, visible.Any(t => t.AnyThing == lowCharge), "dormant golem was not selectable");
            Check.Equal(false, selected.IsFreeNonSlaveColonist, "transfer-list classification does not leak outside the widget");

            if (portal) selected.DeSpawn();
            else selected.lord = new Lord();
            Close();
            Check.Equal(true, leftBehind.Golem.shouldDespawn, "unselected golem is sent back to rest");
            Check.Same(JobDefOf.Goto, leftBehind.CurJobDef, "goes back to its workstation");
            Check.Equal(leftBehind.Golem.dormantPosition, leftBehind.CurJob.targetA.Cell, "rest job targets assigned workstation");
            Check.Equal(false, selected.Golem.shouldDespawn, "departing golem is not sent back to rest");
            Check.Equal(false, lowCharge.Golem.shouldDespawn, "never-woken golem is untouched");
            leftBehind.Golem.shouldDespawn = false;
            Close();
            Check.Equal(false, leftBehind.Golem.shouldDespawn, "closing again does not repeat the rest command");
        }
        finally
        {
            Set(leftBehind.drafter, "draftedInt", true);
            Set(selected.drafter, "draftedInt", true);
            Close();
            JobDefOf.Goto = oldGoto;
        }
    }

    private static List<TransferableOneWay> CachePawnSection(NativeBoundaries patches, List<TransferableOneWay> transfers)
    {
        patches.Replace(typeof(Resources).GetMethod(nameof(Resources.Load), [typeof(string), typeof(Type)])!, nameof(LoadIcon));
        var mod = typeof(TorannMagicMod);
        const BindingFlags hooks = BindingFlags.Static | BindingFlags.NonPublic;
        var widget = Blank<TransferableOneWayWidget>();
        var sectionsField = typeof(TransferableOneWayWidget).GetField("sections", Fields)!;
        var sections = (IList)Activator.CreateInstance(sectionsField.FieldType)!;
        sectionsField.SetValue(widget, sections);
        Set(widget, "quickSearchWidget", new QuickSearchWidget());
        var sorter = new TransferableSorterDef { comparerClass = typeof(NeutralTransferOrder) };
        Set(widget, "sorter1", sorter);
        Set(widget, "sorter2", sorter);
        var cache = typeof(TransferableOneWayWidget).GetMethod("CacheTransferables", Fields)!;
        patches.Patch(typeof(CaravanUIUtility).GetMethod(nameof(CaravanUIUtility.AddPawnsSections))!,
            prefix: mod.GetMethod("AddPawnsSections_Enter", hooks), finalizer: mod.GetMethod("AddPawnsSections_Exit", hooks));
        patches.Patch(cache, prefix: mod.GetMethod("CacheTransferables_Enter", hooks),
            finalizer: mod.GetMethod("CacheTransferables_Exit", hooks));
        patches.Patch(typeof(Pawn).GetProperty(nameof(Pawn.IsFreeNonSlaveColonist))!.GetMethod!,
            postfix: mod.GetMethod(nameof(TorannMagicMod.Get_IsFreeNonSlaveColonist_Golem)));
        CaravanUIUtility.AddPawnsSections(widget, transfers);
        cache.Invoke(widget, null);
        object colonists = sections[0]!;
        return (List<TransferableOneWay>)colonists.GetType().GetField("cachedTransferables", Fields)!.GetValue(colonists)!;
    }

    public sealed class NeutralTransferOrder : TransferableComparer
    {
        public override int Compare(Transferable x, Transferable y) => 0;
    }

    private static bool LoadIcon(string __0, Type __1, ref UnityEngine.Object __result)
    {
        if (__1 != typeof(Texture2D) || !__0.EndsWith("/CanGraze", StringComparison.Ordinal)) return true;
        __result = Blank<Texture2D>();
        return false;
    }

    private static void Standby(RuntimeFixture _)
    {
        using var world = new GolemMap();
        using var patches = new NativeBoundaries();
        patches.ReplacePlacement();
        PatchRestJobs(patches);
        var station = world.AddDormantGolem(600f);
        var pawn = (TestGolem)station.GolemPawn;
        var comp = pawn.Golem;
        var master = world.MasterAt(pawn.Position);
        comp.pawnMaster = master;
        comp.followsMaster = comp.followsMasterDrafted = true;
        comp.threatRange = 0f;
        comp.energyPctShouldAwaken = .82f;
        world.Standby.Set(pawn, true, comp);
        Check.Equal(.1f, comp.energyPctShouldAwaken, "standby lowers the wake threshold");

        void Tick(int tick)
        {
            Set(Find.TickManager, "ticksGameInt", tick);
            world.Standby.GameComponentTick();
            RuntimeLog.AssertClean();
        }

        JobDef oldGoto = JobDefOf.Goto;
        JobDefOf.Goto = new JobDef { defName = "GolemTestGoto" };
        try
        {
            Set(master.drafter, "draftedInt", true);
            Tick(60);
            Check.Equal(true, station.activating, "drafted master calls dormant golem awake");
            Check.Same(pawn, station.SpawnGolem(), "workstation wakes the golem");
            Set(master.drafter, "draftedInt", false);
            ExtendedSettings.Get.golemIdleSeconds = 5f;
            Tick(120);
            Tick(360);
            Check.Equal(false, comp.shouldDespawn, "no rest order before configured delay");
            Tick(420);
            Check.Equal(true, comp.shouldDespawn, "rest starts after five idle seconds");
            Check.Same(JobDefOf.Goto, pawn.CurJobDef, "standby starts the walk-home job");
            Set(master.drafter, "draftedInt", true);
            Tick(480);
            Check.Equal(false, comp.shouldDespawn, "redrafting cancels the rest order");
            Check.Equal<Job?>(null, pawn.CurJob, "redrafting interrupts the walk-home job");

            Set(master.drafter, "draftedInt", false);
            Tick(540);
            Tick(840);
            Check.Equal(true, comp.shouldDespawn, "the next idle period can send the golem home again");
            patches.Replace(typeof(MaterialPool).GetMethod(nameof(MaterialPool.MatFrom), [typeof(string)])!, nameof(Skip));
            var caravanJob = Blank<LordJob_FormAndSendCaravan>();
            var caravan = new Lord { lordManager = world.Map.lordManager, faction = Faction.OfPlayer };
            Set(caravan, "curJob", caravanJob);
            Set(caravan, "curLordToil", new TestCaravanToil());
            master.lord = caravan;
            comp.followsMasterDrafted = false;
            Tick(900);
            Check.Equal<Lord?>(null, pawn.GetLord(), "follow without draft-only does not auto-join the caravan");
            comp.followsMasterDrafted = true;
            Tick(960);
            Check.Same(caravan, pawn.GetLord(), "calls a standby golem into its master's forming caravan");
            Check.Same(pawn, caravan.ownedPawns.Single(), "native caravan lord records the late join");
            Check.Equal(false, comp.shouldDespawn, "caravan call cancels the rest order");
            Check.Equal<Job?>(null, pawn.CurJob, "caravan call interrupts the walk-home job");

            world.Standby.Set(pawn, false, comp);
            Check.Equal(.82f, comp.energyPctShouldAwaken, "disabling standby restores the original threshold");
        }
        finally { JobDefOf.Goto = oldGoto; }
    }

    private sealed class TestCaravanToil : LordToil
    {
        public override void UpdateAllDuties() { }
    }

    private static void CombatRoles(RuntimeFixture _)
    {
        using var world = new GolemMap();
        using var patches = new NativeBoundaries();
        patches.Replace(typeof(ReachabilityUtility).GetMethods().Single(m => m.Name == nameof(ReachabilityUtility.CanReach)
            && m.GetParameters().Length == 7 && m.GetParameters()[3].ParameterType == typeof(Danger)), nameof(TrueResult));
        patches.Replace(typeof(GenHostility).GetMethod(nameof(GenHostility.HostileTo), [typeof(Thing), typeof(Thing)])!, nameof(TrueResult));
        patches.Replace(typeof(Pawn_MindState).GetProperty("MeleeThreatStillThreat", Fields)!.GetMethod!, nameof(TrueResult));
        var station = world.AddDormantGolem(600f);
        var pawn = station.GolemPawn;
        station.GetDirectlyHeldThings().Remove(pawn);
        Set(pawn, "mapIndexOrState", (sbyte)world.Map.Index);
        var enemy = world.MasterAt(pawn.Position + IntVec3.East);
        pawn.Golem.pawnMaster = world.MasterAt(pawn.Position);
        pawn.Golem.threatTarget = enemy;
        pawn.mindState.meleeThreat = enemy;
        pawn.playerSettings = null;

        Job? JobFrom(ThinkNode_JobGiver giver) => (Job?)giver.GetType().GetMethod("TryGiveJob", Fields)!.Invoke(giver, [pawn]);
        var engage = new JobGiver_EngageThreatInRange();
        var role = new GolemRoleExtension { peaceful = true, support = true };
        pawn.def.modExtensions = [role];
        JobDef oldAttack = JobDefOf.AttackMelee;
        JobDefOf.AttackMelee = new JobDef { defName = "GolemTestAttackMelee" };
        try
        {
            Check.Equal<Job?>(null, JobFrom(engage), "peaceful crab does not initiate combat");
            Check.Equal<Job?>(null, JobFrom(new JobGiver_GolemDefendMaster()), "peaceful crab does not initiate combat for master");
            var reaction = Check.NotNull(JobFrom(new JobGiver_ReactToCloseMeleeThreat()), "peaceful crab still reacts to a melee threat");
            Check.Same(JobDefOf.AttackMelee, reaction.def, "retaliation uses melee");
            Check.Same(enemy, reaction.targetA.Thing, "retaliation targets the attacker");
            role.peaceful = false;
            pawn.kindDef.canMeleeAttack = false;
            Check.Equal<Job?>(null, JobFrom(engage), "support golem cannot fall back to melee");
            pawn.kindDef.canMeleeAttack = true;
            var normal = Check.NotNull(JobFrom(engage), "combat golem can engage the same threat");
            Check.Same(JobDefOf.AttackMelee, normal.def, "melee-capable golem falls back to melee");
            Check.Same(enemy, normal.targetA.Thing, "normal golem engages the intended target");
        }
        finally { JobDefOf.AttackMelee = oldAttack; }
    }

    private static FleshStatTests.LanguageScope GolemLanguage(RuntimeFixture fixture, params string[] keys)
    {
        var scope = new FleshStatTests.LanguageScope(fixture.Repository);
        foreach (string key in keys)
            LanguageDatabase.activeLanguage.keyedReplacements[key] = new LoadedLanguage.KeyedReplacement { key = key, value = key };
        return scope;
    }

    private static void TrackActive(Map map, Pawn pawn, bool active)
    {
        var all = (List<Pawn>)map.mapPawns.AllPawnsSpawned;
        var faction = map.mapPawns.SpawnedPawnsInFaction(pawn.Faction);
        if (active) { all.Add(pawn); faction.Add(pawn); }
        else { all.Remove(pawn); faction.Remove(pawn); }
    }

    private static void PatchRestJobs(NativeBoundaries patches)
    {
        patches.Replace(typeof(ReachabilityUtility).GetMethods().Single(m => m.Name == nameof(ReachabilityUtility.CanReach)
            && m.GetParameters().Length == 7 && m.GetParameters()[3].ParameterType == typeof(Danger)), nameof(TrueResult));
        patches.Replace(typeof(Pawn_JobTracker).GetMethod(nameof(Pawn_JobTracker.StartJob))!, nameof(StartJob));
        patches.Replace(typeof(Pawn_JobTracker).GetMethod(nameof(Pawn_JobTracker.EndCurrentJob))!, nameof(EndJob));
    }

    private static MethodInfo TestMethod(string name) => typeof(GolemBehaviorTests).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static)!;
    private static bool TrueResult(ref bool __result) { __result = true; return false; }
    private static bool StartJob(Pawn_JobTracker __instance, Job __0) { Set(__instance, "curJob", __0); return false; }
    private static bool EndJob(Pawn_JobTracker __instance) { Set(__instance, "curJob", null!); return false; }
}
