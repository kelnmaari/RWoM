using System.Reflection;
using System.Runtime.CompilerServices;
using RimWorld;
using RimWorld.Planet;
using TorannMagic;
using TorannMagic.Golems;
using TorannMagic.Golems.Extended;
using TorannMagic.ModOptions;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace RWoM.RegressionTests;

internal static partial class GolemBehaviorTests
{
    public static IEnumerable<TestCase> Cases()
    {
        yield return new("GolemBehavior.DormantRoundTripPreservesConfiguration", DormantRoundTrip);
        yield return new("GolemBehavior.CaravanWakesEligibleGolems", CaravanWake);
        yield return new("GolemBehavior.CaravanWakeCanBeDisabled", CaravanWakeDisabled);
        yield return new("GolemBehavior.FollowMasterHonorsToggles", FollowMaster);
        yield return new("GolemBehavior.CaravanTransferListAndClose", fixture => TransferHandoff(fixture, portal: false));
        yield return new("GolemBehavior.PortalTransferListAndClose", fixture => TransferHandoff(fixture, portal: true));
        yield return new("GolemBehavior.StandbyWaitsAndCancelsRestWhenCalled", Standby);
        yield return new("GolemBehavior.PeacefulAndSupportCombat", CombatRoles);
        yield return new("GolemBehavior.CarrierDocksLaunchesAndRecharges", CarrierDocking);
        yield return new("GolemBehavior.CarrierRebuildPaysOnlyAfterResurrection", CarrierRebuild);
        yield return new("GolemBehavior.MechaSelfShieldWarmsUpAndPaysOnce", MechaSelfShield);
        yield return new("GolemBehavior.VanillaMeleeModesParryAdapter", VanillaMeleeModesParry);
    }

    private static void DormantRoundTrip(RuntimeFixture _)
    {
        using var world = new GolemMap();
        using var patches = new NativeBoundaries();
        patches.ReplacePlacement();
        patches.Replace(typeof(FleckMaker).GetMethod(nameof(FleckMaker.ThrowSmoke),
            [typeof(UnityEngine.Vector3), typeof(Map), typeof(float)])!, nameof(Skip));
        var station = world.AddDormantGolem(600f);
        var pawn = (TestGolem)station.GolemPawn;
        var comp = pawn.Golem;
        var master = world.MasterAt(pawn.Position);
        comp.pawnMaster = master;
        comp.GolemName = new NameSingle("Basalt");
        comp.followsMaster = true;
        comp.followsMasterDrafted = true;
        comp.remainDormantWhenUpgrading = false;
        comp.useAbilitiesWhenDormant = false;
        comp.threatRange = 23f;
        comp.energyPctShouldRest = .24f;
        comp.minEnergyPctForAbilities = .38f;
        comp.energyPctShouldAwaken = .82f;
        var restCell = station.Position;

        void VerifyConfiguration(CompGolem actual)
        {
            Check.Same(master, actual.pawnMaster, "assigned master survives the transition");
            Check.Equal("Basalt", actual.GolemName.ToString(), "custom name");
            Check.Equal(true, actual.followsMaster, "follow master");
            Check.Equal(true, actual.followsMasterDrafted, "follow only while drafted");
            Check.Equal(false, actual.remainDormantWhenUpgrading, "wake despite pending upgrades");
            Check.Equal(false, actual.useAbilitiesWhenDormant, "dormant abilities stay disabled");
            Check.Equal(23f, actual.threatRange, "threat range");
            Check.Equal(.24f, actual.energyPctShouldRest, "rest threshold");
            Check.Equal(.38f, actual.minEnergyPctForAbilities, "ability threshold");
            Check.Equal(.82f, actual.energyPctShouldAwaken, "wake threshold");
            Check.Same(world.Map, actual.dormantMap, "rest map");
            Check.Equal(restCell, actual.dormantPosition, "rest position");
        }

        Check.Same(pawn, station.SpawnGolem(), "activation releases the original pawn");
        comp.CompTick();
        comp.CompTick();
        Check.Equal(true, pawn.Spawned, "golem is active");
        Check.Same(station, comp.GetDirectlyHeldThings().Single(), "active golem holds its workstation");
        pawn.Golem.Energy.CurLevel = 420f;
        comp.DeSpawnGolem();
        station.TickOnce();
        Check.Equal(false, pawn.Spawned, "golem is now dormant");
        Check.Same(pawn, station.GolemPawn, "dormant workstation holds the same pawn");
        Check.Equal(420f, station.Energy.StoredEnergy, "charge moves to the dormant workstation");
        VerifyConfiguration(station.GolemComp);

        Check.Same(pawn, station.SpawnGolem(), "reactivation releases the same pawn");
        comp.CompTick();
        comp.CompTick();
        Check.Equal(true, pawn.Spawned, "golem is active again");
        Check.Same(station, comp.GetDirectlyHeldThings().Single(), "reactivated golem holds its workstation");
        Check.Equal(420f, comp.Energy.CurLevel, "reactivated golem receives the remaining charge");
        VerifyConfiguration(pawn.Golem);
    }

    private static void CaravanWake(RuntimeFixture fixture)
    {
        using var world = new GolemMap();
        using var patches = new NativeBoundaries();
        patches.ReplacePlacement();
        patches.Replace(typeof(Messages).GetMethod(nameof(Messages.Message),
            [typeof(string), typeof(MessageTypeDef), typeof(bool)])!, nameof(Skip));
        using var language = new FleshStatTests.LanguageScope(fixture.Repository);
        var activeLanguage = LanguageDatabase.activeLanguage;
        activeLanguage.keyedReplacements["TM_GolemCaravanWoke"] = new LoadedLanguage.KeyedReplacement { key = "TM_GolemCaravanWoke", value = "{0} golems woke" };
        var eligible = world.AddDormantGolem(100f);
        var empty = world.AddDormantGolem(99f);
        var switchedOff = world.AddDormantGolem(600f, switchedOn: false);
        var underConstruction = world.AddDormantGolem(600f);
        var unfinished = Blank<UnfinishedNoProductThing>();
        unfinished.def = Blank<ThingDef>();
        unfinished.def.size = new IntVec2(1, 1);
        unfinished.def.category = ThingCategory.Item;
        Set(unfinished, "positionInt", underConstruction.Position);
        world.Map.thingGrid.Register(unfinished);
        var pawn = (TestGolem)eligible.GolemPawn;
        var dialog = world.CaravanDialog();

        try
        {
            GolemCaravanWake.PostOpen_Prefix(dialog);
            Check.Equal(true, pawn.Spawned, "a golem at minimum activation charge is available during caravan formation");
            Check.Same(eligible, pawn.Golem.GetDirectlyHeldThings().Single(), "caravan wake immediately initializes the golem");
            Check.Equal(false, empty.GolemPawn.Spawned, "insufficient charge keeps a golem dormant");
            Check.Equal(false, switchedOff.GolemPawn.Spawned, "switched-off golem stays dormant");
            Check.Equal(false, underConstruction.GolemPawn.Spawned, "construction blocks caravan wake");
            empty.Energy.SetEnergy(600f);
            GolemCaravanWake.PostOpen_Prefix(dialog);
            Check.Equal(false, empty.GolemPawn.Spawned, "reopening the same dialog does not wake another golem");
        }
        finally
        {
            // Leave the woken pawn alone during close so the static tracking list is cleared.
            Set(pawn.drafter, "draftedInt", true);
            GolemCaravanWake.PostClose_Postfix();
        }
    }

    private static void CaravanWakeDisabled(RuntimeFixture _)
    {
        using var world = new GolemMap();
        ExtendedSettings.Get.golemCaravanWake = false;
        var station = world.AddDormantGolem(600f);
        var pawn = station.GolemPawn;
        GolemCaravanWake.PostOpen_Prefix(world.CaravanDialog());
        Check.Equal(false, pawn.Spawned, "disabled setting leaves an eligible golem dormant");
        Check.Same(pawn, station.GolemPawn, "disabled wake leaves the pawn in its workstation");
    }

    private static void FollowMaster(RuntimeFixture _)
    {
        using var world = new GolemMap();
        var station = world.AddDormantGolem(600f);
        var pawn = station.GolemPawn;
        station.GetDirectlyHeldThings().Remove(pawn);
        Set(pawn, "mapIndexOrState", (sbyte)0);
        var master = world.MasterAt(pawn.Position);
        var comp = pawn.Golem;
        comp.pawnMaster = master;
        bool Follows() => ThinkNode_GolemShouldFollowMaster.ShouldFollowMaster(pawn);

        comp.followsMaster = false;
        Check.Equal(false, Follows(), "follow off does not follow an assigned master");
        comp.followsMaster = true;
        Check.Equal(true, Follows(), "follow on follows an undrafted master");
        comp.followsMasterDrafted = true;
        Check.Equal(false, Follows(), "draft-only follow ignores an undrafted master");
        Set(master.drafter, "draftedInt", true);
        Check.Equal(true, Follows(), "draft-only follow follows a drafted master");

        using var patches = new NativeBoundaries();
        patches.Replace(typeof(ReachabilityUtility).GetMethods().Single(m => m.Name == nameof(ReachabilityUtility.CanReach)
            && m.GetParameters().Length == 7 && m.GetParameters()[3].ParameterType == typeof(Danger)), nameof(ReachMaster));
        Set(master, "positionInt", new IntVec3(6, 0, 5));
        Check.Equal(true, Follows(), "a reachable master can be followed at a distance");
        Set(master, "positionInt", new IntVec3(7, 0, 5));
        Check.Equal(false, Follows(), "a blocked path prevents following even while drafted");

        comp.followsMaster = false;
        Set(master, "positionInt", new IntVec3(6, 0, 5));
        Check.Equal(false, Follows(), "follow off overrides draft-only follow");
        comp.followsMaster = true;
        Set(master, "mapIndexOrState", (sbyte)-1);
        Check.Equal(false, Follows(), "a master off the map is not followed");
    }

    private static T Blank<T>() => (T)RuntimeHelpers.GetUninitializedObject(typeof(T));
    private static void Set(object target, string field, object value) => FleshStatTests.Set(target, field, value);
    private const BindingFlags Fields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private static bool Skip() => false;

    private static bool ReachMaster(LocalTargetInfo __1, ref bool __result)
    {
        __result = __1.Cell.x == 6;
        return false;
    }

    // Stand in for native placement/registration, but keep the real ThingOwner transfer.
    private static bool PlaceThing(Thing __0, IntVec3 __1, Map __2, ref bool __result)
    {
        __0.holdingOwner?.Remove(__0);
        Set(__0, "positionInt", __1);
        Set(__0, "mapIndexOrState", (sbyte)__2.Index);
        if (__0 is Pawn pawn) TrackActive(__2, pawn, true);
        __result = true;
        return false;
    }

    private static bool PlaceThingWithResult(Thing __0, IntVec3 __1, Map __2, ref Thing __4, ref bool __result)
    {
        __4 = __0;
        return PlaceThing(__0, __1, __2, ref __result);
    }

    private sealed class TestGolem : TMPawnGolem
    {
        public override UnityEngine.Vector3 DrawPos => Position.ToVector3Shifted();

        public override void DeSpawn(DestroyMode mode = DestroyMode.Vanish)
        {
            if (Spawned) TrackActive(Map, this, false);
            Set(this, "mapIndexOrState", (sbyte)-1);
        }
        public override void PostGolemActivate() { }
    }

    private sealed class TestComp : CompGolem
    {
        protected override void ApplyUpgrades() { }
    }

    private sealed class PlaceholderComp : ThingComp { }

    private sealed class TestStation : Building_TMGolemBase
    {
        public override void DeSpawn(DestroyMode mode = DestroyMode.Vanish) => Set(this, "mapIndexOrState", (sbyte)-1);
        public void TickOnce() => TickInterval(1);
    }

    private sealed class GolemMap : IDisposable
    {
        private static readonly FieldInfo RootField = typeof(Current).GetField("rootInt", BindingFlags.Static | BindingFlags.NonPublic)!;
        private static readonly FieldInfo MainThreadField = typeof(UnityData).GetField("mainThreadId", BindingFlags.Static | BindingFlags.NonPublic)!;
        private readonly object? oldRoot = RootField.GetValue(null);
        private readonly object? oldThread = MainThreadField.GetValue(null);
        private readonly Game oldGame = Current.Game;
        private readonly Settings oldSettings = Settings.Instance;
        private readonly NeedDef oldEnergy = TorannMagicDefOf.TM_GolemEnergy;
        private readonly Faction player = new() { def = new FactionDef { isPlayer = true } };
        private readonly NativeBoundaries patches = new();
        public readonly Map Map = Blank<Map>();
        public readonly GolemStandbyState Standby;
        private int stationCount;

        public GolemMap()
        {
            MainThreadField.SetValue(null, Environment.CurrentManagedThreadId);
            var game = Blank<Game>();
            Standby = new GolemStandbyState(game);
            Set(game, "components", new List<GameComponent> { Standby });
            Map.info = new MapInfo { Size = new IntVec3(24, 1, 24) };
            Set(game, "maps", new List<Map> { Map });
            Set(game, "tickManager", new TickManager());
            Set(game, "uniqueIDsManager", new UniqueIDsManager());
            Set(game, "questManager", new QuestManager());
            var factions = new FactionManager();
            Set(factions, "ofPlayer", player);
            var world = Blank<World>();
            Set(world, "factionManager", factions);
            Set(game, "worldInt", world);
            Current.Game = game;
            Map.cellIndices = new CellIndices(Map);
            Map.thingGrid = new ThingGrid(Map);
            Map.edificeGrid = new EdificeGrid(Map);
            Map.listerBuildings = new ListerBuildings();
            Map.mapPawns = new MapPawns(Map);
            Map.events = new MapEvents(Map);
            Map.lordManager = new LordManager(Map);
            Map.attackTargetsCache = new AttackTargetsCache(Map);
            Map.reachability = new Reachability(Map);
            Map.pathing = Blank<Pathing>();
            var path = new PathingContext(Map, new PathGrid(Map, new PathGridDef { defName = "GolemBehaviorPath" }));
            Set(Map.pathing, "normal", path);
            Set(Map.pathing, "fenceBlocked", path);

            var selector = Blank<Selector>();
            Set(selector, "selected", new List<object>());
            var ui = Blank<UIRoot_Play>();
            ui.mapUI = Blank<MapInterface>();
            ui.mapUI.selector = selector;
            var root = Blank<Root_Play>();
            root.uiRoot = ui;
            RootField.SetValue(null, root);
            Settings.Instance = new Settings { golemScreenShake = false, extended = new ExtendedSettings() };
            TorannMagicDefOf.TM_GolemEnergy = new NeedDef { defName = "TM_GolemEnergy", needClass = typeof(Need_GolemEnergy) };
            // Skip map-wide notifications without replacing holder ownership changes.
            foreach (var name in new[] { "NotifyAdded", "NotifyRemoved" })
                patches.Replace(typeof(ThingOwner).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Instance)!, nameof(Skip));
        }

        public TestStation AddDormantGolem(float charge, bool switchedOn = true)
        {
            var cell = new IntVec3(5 + stationCount++, 0, 5);
            var station = new TestStation { def = Blank<ThingDef>() };
            station.def.defName = "GolemBehaviorStation";
            station.def.size = new IntVec2(1, 1);
            station.def.category = ThingCategory.Building;
            station.def.building = new BuildingProperties();
            station.def.comps = [];
            var energy = new CompGolemEnergyHandler
            {
                parent = station,
                props = new CompProperties_GolemEnergyHandler { storedEnergyMax = 1000f }
            };
            var flick = new CompFlickable { parent = station, props = new CompProperties_Flickable() };
            Set(flick, "switchOnInt", switchedOn);
            Set(station, "comps", new List<ThingComp> { energy, flick });
            Set(station, "initialized", true);
            Set(station, "positionInt", cell);
            Set(station, "mapIndexOrState", (sbyte)0);
            Set(station, "factionInt", player);
            energy.SetEnergy(charge);
            Map.listerBuildings.Add(station);

            var pawn = new TestGolem();
            PreparePawn(pawn, cell);
            pawn.thingIDNumber = 80000 + stationCount;
            pawn.SetFactionDirect(player);
            var comp = new TestComp { parent = pawn, Golem = new TM_Golem(), dormantMap = Map, dormantPosition = cell };
            comp.Initialize(new CompProperties());
            Set(comp, "nextActionTick", int.MaxValue);
            pawn.AllComps.Add(comp);
            var need = Blank<Need_GolemEnergy>();
            need.def = TorannMagicDefOf.TM_GolemEnergy;
            need.maxEnergy = 1000f;
            pawn.needs = new Pawn_NeedsTracker(pawn);
            pawn.needs.AllNeeds.Add(need);
            Check.Equal(true, station.GetDirectlyHeldThings().TryAdd(pawn, false), "fixture holds a dormant pawn");
            return station;
        }

        public Pawn MasterAt(IntVec3 cell)
        {
            var pawn = new Pawn();
            PreparePawn(pawn, cell);
            Set(pawn, "mapIndexOrState", (sbyte)0);
            return pawn;
        }

        public TestGolem AddActiveGolem(float charge)
        {
            var station = AddDormantGolem(charge);
            var pawn = (TestGolem)station.GolemPawn;
            Check.Same(pawn, station.SpawnGolem(), "fixture activates the original golem");
            pawn.Golem.CompTick();
            pawn.Golem.CompTick();
            return pawn;
        }

        private static void PreparePawn(Pawn pawn, IntVec3 cell)
        {
            var race = Blank<ThingDef>();
            race.defName = "GolemBehaviorPawn";
            race.category = ThingCategory.Pawn;
            race.size = new IntVec2(1, 1);
            race.stackLimit = 1;
            race.race = new RaceProperties
            {
                intelligence = pawn is TMPawnGolem ? Intelligence.ToolUser : Intelligence.Humanlike,
                allowedOnCaravan = true
            };
            race.race.lifeStageAges = [new LifeStageAge { def = new LifeStageDef { developmentalStage = DevelopmentalStage.Adult } }];
            pawn.def = race;
            pawn.kindDef = new PawnKindDef { race = race };
            pawn.health = new Pawn_HealthTracker(pawn);
            pawn.ageTracker = new Pawn_AgeTracker(pawn);
            Set(pawn.ageTracker, "cachedLifeStageIndex", 0);
            pawn.drafter = new Pawn_DraftController(pawn);
            pawn.playerSettings = Blank<Pawn_PlayerSettings>();
            pawn.Name = new NameSingle("Basalt");
            pawn.jobs = new Pawn_JobTracker(pawn);
            pawn.stances = new Pawn_StanceTracker(pawn);
            pawn.mindState = new Pawn_MindState(pawn);
            pawn.story = new Pawn_StoryTracker(pawn) { traits = new TraitSet(pawn) };
            Set(pawn, "comps", new List<ThingComp> { new PlaceholderComp { parent = pawn } });
            Set(pawn, "positionInt", cell);
        }

        public Dialog_FormCaravan CaravanDialog()
        {
            var dialog = Blank<Dialog_FormCaravan>();
            Set(dialog, "map", Map);
            return dialog;
        }

        public void Dispose()
        {
            patches.Dispose();
            TorannMagicDefOf.TM_GolemEnergy = oldEnergy;
            Settings.Instance = oldSettings;
            RootField.SetValue(null, oldRoot);
            MainThreadField.SetValue(null, oldThread);
            Current.Game = oldGame;
        }
    }

    private sealed class NativeBoundaries : IDisposable
    {
        private readonly Assembly assembly = Assembly.Load("0Harmony");
        private readonly string id = "rwom.regression.golem-behavior." + Guid.NewGuid();
        private readonly object harmony;

        public NativeBoundaries() => harmony = Activator.CreateInstance(assembly.GetType("HarmonyLib.Harmony")!, id)!;

        public void ReplacePlacement()
        {
            foreach (var method in typeof(GenPlace).GetMethods().Where(m => m.Name == nameof(GenPlace.TryPlaceThing)))
                Replace(method, method.GetParameters().Any(p => p.IsOut) ? nameof(PlaceThingWithResult) : nameof(PlaceThing));
        }

        public void Replace(MethodBase original, string prefix)
        {
            Patch(original, prefix: TestMethod(prefix));
        }

        public void Patch(MethodBase original, MethodInfo? prefix = null, MethodInfo? postfix = null, MethodInfo? finalizer = null)
        {
            object? Hook(MethodInfo? method) => method == null ? null :
                Activator.CreateInstance(assembly.GetType("HarmonyLib.HarmonyMethod")!, method);
            harmony.GetType().GetMethod("Patch")!.Invoke(harmony, [original, Hook(prefix), Hook(postfix), null, Hook(finalizer)]);
        }

        public void Dispose() => harmony.GetType().GetMethod("UnpatchAll")!.Invoke(harmony, [id]);
    }
}
