using System.Reflection;
using System.Runtime.CompilerServices;
using System.Xml;
using RimWorld;
using TorannMagic;
using Verse;

namespace RWoM.RegressionTests;

// Future release-policy fixture: only the final release getter is scoped true.
// Loaded definitions, package identity, native body/resource and enrollment remain real.
internal static class ReforgeGameplayFixture
{
    const BindingFlags F = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    static Type T(string n) => Check.NotNull(typeof(MagicAbility).Assembly.GetType("TorannMagic.Reforge." + n), n);
    internal static object? Call(string t, string m, params object?[] args) => T(t).GetMethod(m, F)!.Invoke(null, args);
    internal static object Get(object o, string n) => o.GetType().GetProperty(n, F)!.GetValue(o)!;
    static void Set(object o, string n, object? value) => FleshStatTests.Set(o, n, value!);
    static X Blank<X>() => (X)RuntimeHelpers.GetUninitializedObject(typeof(X));
    static bool FutureRelease(ref bool __result) { __result = true; return false; }
    internal static void Initialize()
    {
        RuntimeHelpers.RunClassConstructor(typeof(BodyDefOf).TypeHandle);
        RuntimeLog.AcceptHeadlessDefOfInitialization("BodyDefOf");
        var types = new[] {typeof(IncidentDefOf),typeof(RaidStrategyDefOf),typeof(PawnsArrivalModeDefOf),typeof(PawnGroupKindDefOf),typeof(IncidentCategoryDefOf),typeof(IncidentTargetTagDefOf)};
        foreach(var type in types)RuntimeHelpers.RunClassConstructor(type.TypeHandle);
        var problems=(List<string>)typeof(RuntimeLog).GetField("Problems",F)!.GetValue(null)!;
        var names=types.Select(t=>t.Name).Where(n=>problems.Any(p=>p.StartsWith("Tried to use an uninitialized DefOf of type "+n+"."))).ToArray();
        if(names.Length>0)RuntimeLog.AcceptHeadlessDefOfInitialization(names);
    }
    sealed class PolicyScope : IDisposable
    {
        readonly Type harmonyType = Assembly.Load("0Harmony").GetType("HarmonyLib.Harmony")!;
        readonly object harmony;
        readonly string id = "future.firemage.policy." + Guid.NewGuid();
        readonly object config, oldRegistry;
        readonly Dictionary<FieldInfo, object?> configFields;
        public PolicyScope(bool futureRelease)
        {
            config = T("ProcessStartup").GetProperty("Configuration")!.GetValue(null)!;
            configFields = config.GetType().GetFields(F).Where(f => !f.IsStatic).ToDictionary(f => f, f => f.GetValue(config));
            oldRegistry = T("FireMageGameplay").GetField("registry", F)!.GetValue(null)!;
            harmony = Activator.CreateInstance(harmonyType, id)!;
            if(futureRelease)
            {
                var hm = Activator.CreateInstance(harmonyType.Assembly.GetType("HarmonyLib.HarmonyMethod")!, typeof(ReforgeGameplayFixture).GetMethod(nameof(FutureRelease), F)!)!;
                harmonyType.GetMethod("Patch")!.Invoke(harmony, [T("FireMageGameplay").GetProperty("ReleaseRoutesComplete", F)!.GetMethod!, hm, null, null, null]);
            }
            Set(config, "<ActiveMode>k__BackingField", "Reforge");
            Set(config, "<MultiplayerPresent>k__BackingField", false);
            Set(config, "<MultiplayerBlocked>k__BackingField", false);
            Set(config, "captured", true);
            T("FireMageGameplay").GetField("registry", F)!.SetValue(null, null);
        }
        public void Dispose()
        {
            harmonyType.GetMethod("UnpatchAll")!.Invoke(harmony, [id]);
            T("FireMageGameplay").GetField("registry", F)!.SetValue(null, oldRegistry);
            foreach (var entry in configFields) entry.Key.SetValue(config, entry.Value);
            var table = T("CampaignBoundary").GetField("campaigns", F)!.GetValue(null)!;
            table.GetType().GetMethod("Remove", [typeof(Game)])!.Invoke(table, [Current.Game]);
        }
    }
    internal sealed class World
    {
        internal readonly ReforgeInnerFireSourceTests.World Native;
        internal Pawn Pawn => Native.Pawn;
        internal Pawn Target => Native.W.Target;
        internal CompAbilityUserMagic Comp => Native.Comp;
        internal Need_Mana Mana => Native.Mana;
        internal object Archive => Call("PawnCareerRepository", "TryGet", Pawn)!;
        internal object Ledger => Get(Archive, "Ledger");
        internal World(ReforgeInnerFireSourceTests.World native) { Native = native; }
        internal bool Enroll()
        {
            object?[] admission = [null];
            Check.Equal(true, (bool)Call("FireMageGameplay", "Available", admission)!, "future-policy availability: " + admission[0]);
            Call("CampaignBoundary", "BeginNewGame", Current.Game);
            Check.Equal("fire-mage-pilot-v1", (string)Call("CampaignBoundary", "PolicyFor", Current.Game)!, "future-policy new game passes actual loaded-definition gate");
            Call("FireMageGameplay", "OfferStartingCareer", Pawn);
            return (bool)Call("FireMageGameplay", "Initialize", Pawn)!;
        }
        internal string Owner => Get(Call("FireMageGameplay", "Owner", Pawn)!, "Owner").ToString()!;
        internal TorannMagic.Enchantment.CompEnchantedItem EquipBonus(float bonus)
        {
            var def = Blank<ThingDef>(); def.defName = "GameplayPowerApparel"; def.apparel = new ApparelProperties();
            var apparel = new Apparel { def = def };
            var comp = new TorannMagic.Enchantment.CompEnchantedItem { parent = apparel, arcaneDmg = bonus };
            Set(comp, "hasEnchantment", true); Set(apparel, "comps", new List<ThingComp> { comp });
            Pawn.apparel.WornApparel.Add(apparel); return comp;
        }
        internal Projectile FinishBolt()
        {
            var driver = Pawn.jobs.curDriver;
            foreach (var toil in (List<Verse.AI.Toil>)typeof(Verse.AI.JobDriver).GetField("toils", F)!.GetValue(driver)!)
            { toil.preTickActions?.Clear(); toil.preTickIntervalActions?.Clear(); }
            int end = Find.TickManager.TicksGame + 60;
            while (Find.TickManager.TicksGame < end) Native.W.Tick(Find.TickManager.TicksGame + 1);
            return (Projectile)Get(Get(Archive, "FireboltPreparation"), "Candidate");
        }
        internal void EarnDays(int days)
        {
            // Existing explicit test-authored receipt helper; never a gameplay enrollment grant.
            for (int day = 0; day < days; day++) typeof(ReforgeTreeTests).GetMethod("CreditDay", F)!.Invoke(null, [Ledger, day, "InnerFire"]);
        }
    }
    internal static void Run(RuntimeFixture f, Action<World> body)
        => Run(f,body,true);
    internal static void RunReleased(RuntimeFixture f,Action<World> body)
        => Run(f,body,false);
    static void Run(RuntimeFixture f,Action<World> body,bool futureRelease)
    {
        ReforgeInnerFireSourceTests.Run(f, native =>
        {
            var traits = DefDatabase<TraitDef>.AllDefsListForReading.ToArray();
            var things = DefDatabase<ThingDef>.AllDefsListForReading.ToArray();
            var damage = DefDatabase<DamageDef>.AllDefsListForReading.ToArray();
            var jobs = DefDatabase<JobDef>.AllDefsListForReading.ToArray();
            var hediffs = DefDatabase<HediffDef>.AllDefsListForReading.ToArray();
            var incidents=DefDatabase<IncidentDef>.AllDefsListForReading.ToArray();
            var strategies=DefDatabase<RaidStrategyDef>.AllDefsListForReading.ToArray();
            var kinds=DefDatabase<PawnKindDef>.AllDefsListForReading.ToArray();
            var oldArrival=PawnsArrivalModeDefOf.EdgeWalkIn;var oldCategory=IncidentCategoryDefOf.ThreatBig;var oldImmediate=RaidStrategyDefOf.ImmediateAttack;
            var oldHomeTag=IncidentTargetTagDefOf.Map_PlayerHome;
            var human = ThingDefOf.Human; var humanBody = BodyDefOf.Human; var market = StatDefOf.MarketValue; var oldSilver = ThingDefOf.Silver;
            var settings = TorannMagic.ModOptions.Settings.Instance;
            using var policy = new PolicyScope(futureRelease);
            try
            {
                TorannMagic.ModOptions.Settings.Instance = new TorannMagic.ModOptions.Settings();
                Set(Current.Game, "questManager", new QuestManager());
                StatDefOf.MarketValue = new StatDef { defName = "MarketValue", workerClass = typeof(StatWorker), defaultBaseValue = 1f, minValue = 0f, maxValue = 1000000f };
                var pack = Blank<ModContentPack>(); Set(pack, "packageIdInt", "torann.arimworldofmagic");
                var core = Blank<ModContentPack>(); Set(core, "packageIdInt", "ludeon.rimworld");
                LoadDefs(f, pack, core);
                var race = Blank<ThingDef>(); race.defName = "Human"; race.category = ThingCategory.Pawn; race.size = new(1, 1);
                BodyDefOf.Human = new BodyDef { defName = "Human" };
                race.race = new RaceProperties { intelligence = Intelligence.Humanlike, body = BodyDefOf.Human };
                race.modContentPack = core; ThingDefOf.Human = race; DefDatabase<ThingDef>.Add(race); native.Pawn.def = race;
                LoadRaidDefs(f,pack,core);
                native.Pawn.story.traits.allTraits.Clear();
                var trait = new TraitDef { defName = "InnerFire", degreeDatas = [new TraitDegreeData { degree = 0 }], modContentPack = pack };
                Register(trait); var actual = new Trait(trait); actual.pawn = native.Pawn; native.Pawn.story.traits.allTraits.Add(actual);
                Set(native.Comp.MagicData, "magicPawn", native.Pawn);
                native.Mana.def.modContentPack = pack; native.Mana.def.needClass = typeof(Need_Mana);
                native.Pawn.Map.fogGrid = new FogGrid(native.Pawn.Map); native.Pawn.Map.roofGrid = new RoofGrid(native.Pawn.Map);
                native.Pawn.Map.coverGrid = new CoverGrid(native.Pawn.Map); native.Pawn.Map.gasGrid = new GasGrid(native.Pawn.Map);
                native.Pawn.Map.weatherManager = Blank<WeatherManager>(); native.Pawn.Map.weatherManager.map = native.Pawn.Map;
                native.Pawn.Map.weatherManager.curWeather = native.Pawn.Map.weatherManager.lastWeather = new WeatherDef {defName="GameplayClear", maxRangeCap=-1f, accuracyMultiplier=1f};
                native.Pawn.Map.mapPawns = new MapPawns(native.Pawn.Map);
                if (typeof(MagicAbility).Assembly.GetType("TorannMagic.Reforge.FireMageCombatMap") is { } combatMap)
                    Set(native.Pawn.Map, "components", new List<MapComponent> { (MapComponent)Activator.CreateInstance(combatMap, [native.Pawn.Map])! });
                // The source fixture starts with a separate, explicitly test-authored career. Exercise
                // the real absence load path to provide this pawn's fresh, unbound production context.
                var node = new XmlDocument(); node.LoadXml("<pawn/>"); var oldParent = Scribe.loader.curXmlParent;
                try { Scribe.loader.curXmlParent = node.DocumentElement; Scribe.mode = LoadSaveMode.LoadingVars; Call("PawnCareerRepository", "Expose", native.Pawn); }
                finally { Scribe.mode = LoadSaveMode.Inactive; Scribe.loader.curXmlParent = oldParent; }
                body(new World(native));
            }
            finally
            {
                ThingDefOf.Human = human; BodyDefOf.Human = humanBody; StatDefOf.MarketValue = market; ThingDefOf.Silver = oldSilver; TorannMagic.ModOptions.Settings.Instance = settings;
                Restore(traits); Restore(things); Restore(damage); Restore(jobs); Restore(hediffs);
                Restore(incidents);Restore(strategies);Restore(kinds);
                PawnsArrivalModeDefOf.EdgeWalkIn=oldArrival;IncidentCategoryDefOf.ThreatBig=oldCategory;RaidStrategyDefOf.ImmediateAttack=oldImmediate;IncidentTargetTagDefOf.Map_PlayerHome=oldHomeTag;
            }
        });
    }
    static void Restore<D>(D[] previous) where D : Def, new()
    { DefDatabase<D>.Clear(); foreach (var d in previous) DefDatabase<D>.Add(d); }
    static void Register<D>(D value) where D : Def, new()
    {
        var kept = DefDatabase<D>.AllDefsListForReading.Where(d => d.defName != value.defName).ToArray();
        DefDatabase<D>.Clear(); foreach (var d in kept) DefDatabase<D>.Add(d); DefDatabase<D>.Add(value);
    }
    static void LoadDefs(RuntimeFixture f, ModContentPack pack, ModContentPack corePack)
    {
        foreach (string dir in new[] { "JobDefs", "DamageDefs", "HediffDefs" })
        foreach (var path in Directory.EnumerateFiles(Path.Combine(f.Repository, "v1.7/Defs", dir), "*Reforge*.xml"))
        {
            var xml = new XmlDocument(); xml.Load(path);
            foreach (XmlNode node in xml.DocumentElement!.ChildNodes)
            {
                if (node.NodeType != XmlNodeType.Element) continue;
                if (dir == "JobDefs" && node["driverClass"] is { } driverClass && typeof(MagicAbility).Assembly.GetType(driverClass.InnerText) == null) continue;
                if (dir == "DamageDefs" && node.Attributes?["ParentName"]?.Value == "Flame")
                {
                    var core = new XmlDocument(); core.Load(Path.Combine(Path.GetDirectoryName(typeof(Pawn).Assembly.Location)!, "Data/Core/Defs/DamageDefs/Damages_Environmental.xml"));
                    XmlInheritance.Clear(); XmlInheritance.TryRegister(core.SelectSingleNode("Defs/DamageDef[@Name='Flame']")!, null);
                    XmlInheritance.TryRegister(node, pack); XmlInheritance.Resolve();
                }
                Def d = dir == "JobDefs" ? DirectXmlToObject.ObjectFromXml<JobDef>(node, false)
                    : dir == "DamageDefs" ? DirectXmlToObject.ObjectFromXml<DamageDef>(node, false)
                    : DirectXmlToObject.ObjectFromXml<HediffDef>(node, false);
                d.modContentPack = pack;
                if (d is JobDef job) Register(job);
                else if (d is DamageDef hit) Register(hit);
                else Register((HediffDef)d);
                if (dir == "DamageDefs") { XmlInheritance.Clear(); DirectXmlCrossRefLoader.Clear(); }
            }
        }
        foreach (var path in Directory.EnumerateFiles(Path.Combine(f.Repository, "v1.7/Defs/ThingDefs"), "TM_Reforge*.xml"))
        {
            var xml = new XmlDocument(); xml.Load(path);
            foreach (XmlNode node in xml.SelectNodes("Defs/ThingDef")!)
            {
                var d = Blank<ThingDef>(); d.defName = node["defName"]!.InnerText; d.modContentPack = pack;
                d.thingClass = typeof(MagicAbility).Assembly.GetType(node["thingClass"]!.InnerText)!; d.size = new(1, 1); d.comps = [];
                if (node["projectile"] is { } projectile)
                {
                    d.category = ThingCategory.Projectile;
                    d.projectile = new ProjectileProperties {
                        speed = float.Parse(projectile["speed"]!.InnerText, System.Globalization.CultureInfo.InvariantCulture),
                        flyOverhead = bool.Parse(projectile["flyOverhead"]!.InnerText),
                        damageDef = DefDatabase<DamageDef>.GetNamed(projectile["damageDef"]!.InnerText)
                    };
                }
                Register(d);
            }
        }
        var silver = Blank<ThingDef>(); silver.defName = "Silver"; silver.modContentPack = corePack; silver.statBases = [new StatModifier { stat = StatDefOf.MarketValue, value = 1f }];
        ThingDefOf.Silver = silver;
        Register(silver);
    }
    static void LoadRaidDefs(RuntimeFixture f,ModContentPack pack,ModContentPack core)
    {
        // Typed descriptor inputs come from the actual authored XML and pinned Core kind.
        // No Loaded/availability/body/provider result is patched by this fixture.
        IncidentCategoryDefOf.ThreatBig ??= new IncidentCategoryDef{defName="ThreatBig",modContentPack=core};
        IncidentTargetTagDefOf.Map_PlayerHome ??= new IncidentTargetTagDef{defName="Map_PlayerHome",modContentPack=core};
        PawnsArrivalModeDefOf.EdgeWalkIn ??= new PawnsArrivalModeDef{defName="EdgeWalkIn",workerClass=typeof(PawnsArrivalModeWorker_EdgeWalkIn),modContentPack=core};
        RaidStrategyDefOf.ImmediateAttack ??= new RaidStrategyDef{defName="ImmediateAttack",workerClass=typeof(RaidStrategyWorker_ImmediateAttack),modContentPack=core};
        var xml=new XmlDocument();xml.Load(Path.Combine(f.Repository,"v1.7/Defs/IncidentDefs/TM_ReforgeFireMageRaid.xml"));
        var incident=xml.SelectSingleNode("Defs/IncidentDef")!;var strategy=xml.SelectSingleNode("Defs/RaidStrategyDef")!;
        Register(new IncidentDef{defName=incident["defName"]!.InnerText,modContentPack=pack,
            workerClass=typeof(MagicAbility).Assembly.GetType(incident["workerClass"]!.InnerText)!,category=IncidentCategoryDefOf.ThreatBig,
            baseChance=float.Parse(incident["baseChance"]!.InnerText,System.Globalization.CultureInfo.InvariantCulture),
            minThreatPoints=float.Parse(incident["minThreatPoints"]!.InnerText,System.Globalization.CultureInfo.InvariantCulture),
            maxThreatPoints=float.Parse(incident["maxThreatPoints"]!.InnerText,System.Globalization.CultureInfo.InvariantCulture),
            pointsScaleable=bool.Parse(incident["pointsScaleable"]!.InnerText),targetTags=[IncidentTargetTagDefOf.Map_PlayerHome]});
        var nativeStrategy=new XmlDocument();nativeStrategy.Load(Path.Combine(Path.GetDirectoryName(typeof(Pawn).Assembly.Location)!,"Data/Core/Defs/Storyteller/RaidStrategies_Basic.xml"));
        Register(new RaidStrategyDef{defName=strategy["defName"]!.InnerText,modContentPack=pack,
            workerClass=typeof(MagicAbility).Assembly.GetType(strategy["workerClass"]!.InnerText)!,arriveModes=[PawnsArrivalModeDefOf.EdgeWalkIn],
            selectionWeightPerPointsCurve=DirectXmlToObject.ObjectFromXml<SimpleCurve>(strategy["selectionWeightPerPointsCurve"]!,false),
            pointsFactorCurve=DirectXmlToObject.ObjectFromXml<SimpleCurve>(nativeStrategy.SelectSingleNode("Defs/RaidStrategyDef[@Name='ImmediateAttack']/pointsFactorCurve")!,false)});
        var tribal=new XmlDocument();tribal.Load(Path.Combine(Path.GetDirectoryName(typeof(Pawn).Assembly.Location)!,"Data/Core/Defs/PawnKindDefs_Humanlikes/PawnKinds_Tribal.xml"));
        var pawn=tribal.SelectSingleNode("Defs/PawnKindDef[defName='Tribal_Warrior']")!;var parent=tribal.SelectSingleNode("Defs/PawnKindDef[@Name='TribalBase']")!;
        var veil=new ThingDef{defName=pawn["apparelRequired"]!["li"]!.InnerText,modContentPack=core,thingClass=typeof(Apparel),apparel=new ApparelProperties()};Register(veil);
        Register(new PawnKindDef{defName=pawn["defName"]!.InnerText,modContentPack=core,race=ThingDefOf.Human,
            combatPower=float.Parse(pawn["combatPower"]!.InnerText,System.Globalization.CultureInfo.InvariantCulture),
            itemQuality=Enum.Parse<QualityCategory>(pawn["itemQuality"]!.InnerText),weaponMoney=FloatRange.FromString(pawn["weaponMoney"]!.InnerText),
            apparelMoney=FloatRange.FromString(pawn["apparelMoney"]!.InnerText),apparelRequired=[veil],
            weaponTags=pawn["weaponTags"]!.ChildNodes.Cast<XmlNode>().Select(n=>n.InnerText).ToList(),
            apparelTags=parent["apparelTags"]!.ChildNodes.Cast<XmlNode>().Select(n=>n.InnerText).ToList()});
    }
}
