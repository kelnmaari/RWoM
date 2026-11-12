using System.Reflection;
using System.Xml;
using System.Xml.Linq;
using AbilityUser;
using RimWorld;
using TorannMagic;
using Verse;

namespace RWoM.RegressionTests;

internal static partial class AbilityProjectileTests
{
    private static readonly string[] ChefCarriers = ["Projectile_PlatedFood", "Projectile_Coffee", "Projectile_RedPepper"];
    private static readonly (string Ability, string Carrier, string Buff)[] ChefFamilies =
    [
        ("TM_HomeCooking", "Projectile_PlatedFood", "TM_HomeCookingHD"),
        ("TM_MedicinalCooking", "Projectile_PlatedFood", "TM_MedicinalCookingHD"),
        ("TM_HunterRoast", "Projectile_PlatedFood", "TM_HunterRoastHD"),
        ("TM_FreshRoastedCoffee", "Projectile_Coffee", "TM_CaffeinatedHD"),
        ("TM_SichuanSpice", "Projectile_RedPepper", "TM_FiredUpHD")
    ];

    public static IEnumerable<TestCase> ChefCases()
    {
        yield return new("ChefRoof.OptionalPatchGuardAndTarget", f =>
        {
            var patch = ChefPatchType();
            var prepare = patch.GetMethod("Prepare", BindingFlags.NonPublic | BindingFlags.Static)!;
            var target = patch.GetMethod("TargetMethod", BindingFlags.NonPublic | BindingFlags.Static)!;
            var policy = ChefRoofPolicy();
            Check.Same(policy, target.Invoke(null, null)!, "optional patch reflects the internal Content policy, not a duplicated roof dispatcher");
            Check.Equal(false, policy.IsPublic, "Content policy remains internal");
            World(f, (caster, victim, projectile) =>
            {
                projectile.def.defName = ChefCarriers[0];
                foreach (bool active in new[] { false, true })
                {
                    using var mods = new ChefModScope(active);
                    Check.Equal(active, (bool)prepare.Invoke(null, null)!, "Prepare requires the installed Kure package and existing target");
                    using var patches = new Patches(); patches.Add(patch);
                    Check.Equal(active, (bool)policy.Invoke(null, [projectile])!, "real Harmony class processor observes the optional activation guard");
                }
            });
            Check.Equal(false, patch.Assembly.GetReferencedAssemblies().Any(a => a.Name!.Contains("Kure", StringComparison.OrdinalIgnoreCase)),
                "XML-only vendor requires no vendor DLL reference");
        });
        foreach (string carrier in ChefCarriers)
        foreach (string roof in new[] { "None", "Constructed", "ThickRock" })
        {
            string definition = carrier, covering = roof;
            yield return new("ChefRoof.SelectedRecipient." + carrier + "." + roof, f => World(f, (caster, victim, projectile) =>
            {
                using var mods = new ChefModScope(true);
                using var patches = new Patches(); AddChefPatch(patches);
                projectile.def.defName = definition;
                var originalRoof = SetChefRoof(projectile, covering);
                var flags = projectile.HitFlags;
                projectile.Resolve();
                Check.Equal(false, projectile.WasDestroyed, "Chef support carrier reaches its selected recipient indoors");
                Check.Same(victim, projectile.Hit, "selected pawn receives the impact");
                Check.Equal(1, EffectRecipients.Count, "exactly one effect delivery");
                Check.Same(victim, EffectRecipients.Single(), "buff never redirects to caster");
                Check.Equal(true, projectile.def.projectile.flyOverhead, "overhead flight remains enabled");
                Check.Equal(ProjectileHitFlags.None, flags, "overhead flight remains non-intercepting");
                Check.Equal(flags, projectile.HitFlags, "terminal fix cannot change flight hit flags");
                Check.Equal(false, projectile.def.projectile.alwaysFreeIntercept, "free interception remains disabled");
                Check.Same(originalRoof!, projectile.Map.roofGrid.RoofAt(victim.Position)!, "roof is not changed");
            }));
        }
        foreach (string carrier in ChefCarriers)
        foreach (string reason in new[] { "VendorAbsent", "ForeignAbility" })
        {
            string definition = carrier, rejection = reason;
            yield return new("ChefRoof.Blocked." + reason + "." + carrier, f => World(f, (caster, victim, projectile) =>
            {
                using var mods = new ChefModScope(rejection != "VendorAbsent");
                using var patches = new Patches(); AddChefPatch(patches);
                projectile.def.defName = definition;
                if (rejection == "ForeignAbility") projectile.localAbilityDef = Blank<AbilityUser.AbilityDef>();
                SetChefRoof(projectile, "ThickRock"); projectile.Resolve();
                Check.Equal(true, projectile.WasDestroyed, "unrelated framework and absent-vendor carriers retain native thick-roof blocking");
                Check.Equal(0, EffectRecipients.Count, "blocked carrier applies nothing");
            }));
        }
        foreach (string carrier in new[] { "Projectile_Default", "UnknownModCarrier", "Projectile_SlowCooker", "projectile_coffee", "Projectile_Coffee_Extra" })
        {
            string definition = carrier;
            yield return new("ChefRoof.Blocked.ExactAllowlist." + carrier, f => World(f, (caster, victim, projectile) =>
            {
                using var mods = new ChefModScope(true);
                using var patches = new Patches(); AddChefPatch(patches);
                projectile.def.defName = definition;
                SetChefRoof(projectile, "ThickRock"); projectile.Resolve();
                Check.Equal(true, projectile.WasDestroyed, "generic and SlowCooker carriers are not Chef support exceptions");
                Check.Equal(0, EffectRecipients.Count, "rejected carrier applies no effect");
            }));
        }
        foreach (string carrier in ChefCarriers)
        {
            string definition = carrier;
            yield return new("ChefRoof.LostTarget." + carrier, f => World(f, (caster, victim, projectile) =>
            {
                using var mods = new ChefModScope(true);
                using var patches = new Patches(); AddChefPatch(patches);
                projectile.def.defName = definition; SetChefRoof(projectile, "ThickRock");
                Set(victim, "mapIndexOrState", (sbyte)-1); projectile.Resolve();
                Check.Equal(false, projectile.WasDestroyed, "local carrier passes the roof policy");
                Check.Equal(0, EffectRecipients.Count, "lost recipient cannot become a caster buff");
            }));
        }
        yield return new("ChefRoof.ExistingIndoorDecisionPreserved", f => World(f, (caster, victim, projectile) =>
        {
            using var mods = new ChefModScope(true);
            using var patches = new Patches(); AddChefPatch(patches);
            projectile.def.defName = "Buff_AMP";
            Check.Equal(true, (bool)ChefRoofPolicy().Invoke(null, [projectile])!, "postfix never demotes an existing indoor decision");
        }));
        if (ChefInstalledRoot() == null)
        {
            Console.WriteLine("NOT RUN: 41 Chef installed-XML cases require the Kure fork; no passing cases are counted for them.");
            yield break;
        }
        yield return new("ChefRoof.InstalledXml.AllFiveFamiliesAllFourRanks", ChefNativeXml);
        foreach (var family in ChefFamilies)
        foreach (string rank in new[] { "", "_I", "_II", "_III" })
        foreach (string roof in new[] { "None", "ThickRock" })
        {
            var support = family; string suffix = rank, covering = roof;
            yield return new("ChefRoof.InstalledHealth." + family.Ability + rank + "." + roof,
                f => ChefNativeHealth(f, support, suffix, covering));
        }
    }

    private static void AddChefPatch(Patches patches)
    {
        // A missing patch on the baseline must exercise native roof behavior,
        // not fail merely because the new production class does not exist yet.
        var type = Assembly.LoadFrom(Environment.GetEnvironmentVariable("RWOM_INTEGRATIONS_ASSEMBLY")!)
            .GetType("TorannMagic.Compatibility.KureChefRoofPatch");
        if (type != null) patches.Add(type);
    }

    private static Type ChefPatchType() => Assembly.LoadFrom(Environment.GetEnvironmentVariable("RWOM_INTEGRATIONS_ASSEMBLY")!)
        .GetType("TorannMagic.Compatibility.KureChefRoofPatch", true)!;

    private static MethodInfo ChefRoofPolicy() => typeof(TMAbilityDef).Assembly.GetType("TorannMagic.Compatibility.AbilityImpactRoofPolicy", true)!
        .GetMethod("IsIndoorEffect", BindingFlags.Static | BindingFlags.NonPublic)!;

    private static RoofDef? SetChefRoof(RecordingProjectile projectile, string covering)
    {
        var roofs = new RoofDef[400];
        if (covering != "None") roofs[126] = new RoofDef { defName = covering, isThickRoof = covering == "ThickRock", isNatural = covering != "Constructed" };
        Set(projectile.Map.roofGrid, "roofGrid", roofs);
        return roofs[126];
    }

    private sealed class ChefModScope : IDisposable
    {
        private readonly FieldInfo field = typeof(ModsConfig).GetField("activeModsHashSet", BindingFlags.NonPublic | BindingFlags.Static)!;
        private readonly object? previous;
        public ChefModScope(bool active)
        {
            previous = field.GetValue(null);
            field.SetValue(null, active ? new HashSet<string> { "kure.arom" } : new HashSet<string>());
        }
        public void Dispose() => field.SetValue(null, previous);
    }

    private static string? ChefInstalledRoot()
    {
        string game = Path.GetDirectoryName(typeof(Pawn).Assembly.Location)!;
        string[] roots = [Path.Combine(game, "Mods/Kures AROM 1.7 (Unofficial)"), Path.GetFullPath(Path.Combine(game, "../../workshop/content/294100/3823397177"))];
        var root = roots.FirstOrDefault(r => File.Exists(Path.Combine(r, "Common/Defs/CustomClassesRFS/RFSCustomAbilities.xml")));
        return root;
    }

    // Native XML parsing retains the full vendor verb and hediff graph. Only the
    // Kure primary buffs below are instantiated in the headless health cases;
    // unrelated remedial/base-game refs use named lookup fixtures, not invented effects.
    private sealed class ChefDefinitions : IDisposable
    {
        private readonly HediffDef[] oldHediffs = DefDatabase<HediffDef>.AllDefsListForReading.ToArray();
        private readonly StatDef[] oldStats = DefDatabase<StatDef>.AllDefsListForReading.ToArray();
        private readonly PawnCapacityDef[] oldCapacities = DefDatabase<PawnCapacityDef>.AllDefsListForReading.ToArray();
        private readonly DamageDef[] oldDamageDefs = DefDatabase<DamageDef>.AllDefsListForReading.ToArray();
        public readonly Dictionary<string, XElement> Abilities;
        public readonly Dictionary<string, XElement> Carriers;
        public readonly Dictionary<string, HediffDef> Buffs = [];

        public ChefDefinitions(string root)
        {
            var source = XDocument.Load(Path.Combine(root, "Common/Defs/CustomClassesRFS/RFSCustomAbilities.xml")).Root!;
            Abilities = source.Elements("TorannMagic.TMAbilityDef").Where(n => n.Element("defName") != null)
                .ToDictionary(n => n.Element("defName")!.Value);
            Carriers = source.Elements("ThingDef").Where(n => n.Element("defName") != null)
                .ToDictionary(n => n.Element("defName")!.Value);
            var buffs = XDocument.Load(Path.Combine(root, "1.7/Defs/RFSHediffs.xml")).Root!.Elements("HediffDef")
                .Where(n => ChefFamilies.Any(f => f.Buff == (string?)n.Element("defName")) || (string?)n.Element("defName") == "TM_SatiatedHD").ToArray();
            DirectXmlCrossRefLoader.Clear();
            try
            {
                foreach (var buff in buffs)
                {
                    foreach (var name in buff.Descendants("statOffsets").Concat(buff.Descendants("statFactors")).Elements().Select(n => n.Name.LocalName).Distinct())
                        if (DefDatabase<StatDef>.GetNamedSilentFail(name) == null) DefDatabase<StatDef>.Add(new StatDef { defName = name });
                    foreach (var name in buff.Descendants("capacity").Select(n => n.Value).Distinct())
                        if (DefDatabase<PawnCapacityDef>.GetNamedSilentFail(name) == null) DefDatabase<PawnCapacityDef>.Add(new PawnCapacityDef { defName = name });
                    var xml = new XmlDocument(); xml.LoadXml(buff.ToString());
                    var def = DirectXmlToObject.ObjectFromXml<HediffDef>(xml.DocumentElement!, false);
                    Buffs.Add(def.defName, def);
                }
                DefDatabase<HediffDef>.Clear();
                foreach (var def in oldHediffs.Where(h => !Buffs.ContainsKey(h.defName))) DefDatabase<HediffDef>.Add(def);
                foreach (var def in Buffs.Values) DefDatabase<HediffDef>.Add(def);
                foreach (string name in ChefFamilies.SelectMany(f => new[] { "", "_I", "_II", "_III" }.Select(r => f.Ability + r))
                    .SelectMany(n => Abilities[n].Element("MainVerb")!.Element("hediffsToApply")!.Elements("li"))
                    .Select(n => n.Element("hediffDef")!.Value).Distinct())
                    if (DefDatabase<HediffDef>.GetNamedSilentFail(name) == null) DefDatabase<HediffDef>.Add(new HediffDef { defName = name });
                DirectXmlCrossRefLoader.ResolveAllWantedCrossReferences(FailMode.LogErrors);
                RuntimeLog.AssertClean();
            }
            catch { Dispose(); throw; }
        }

        public List<ApplyHediffs> Effects(string ability)
        {
            var xml = new XmlDocument(); xml.LoadXml(Abilities[ability].Element("MainVerb")!.Element("hediffsToApply")!.ToString());
            var effects = DirectXmlToObject.ObjectFromXml<List<ApplyHediffs>>(xml.DocumentElement!, false);
            DirectXmlCrossRefLoader.ResolveAllWantedCrossReferences(FailMode.LogErrors);
            return effects;
        }

        public void Dispose()
        {
            DirectXmlCrossRefLoader.Clear();
            DefDatabase<HediffDef>.Clear(); foreach (var def in oldHediffs) DefDatabase<HediffDef>.Add(def);
            DefDatabase<StatDef>.Clear(); foreach (var def in oldStats) DefDatabase<StatDef>.Add(def);
            DefDatabase<PawnCapacityDef>.Clear(); foreach (var def in oldCapacities) DefDatabase<PawnCapacityDef>.Add(def);
            DefDatabase<DamageDef>.Clear(); foreach (var def in oldDamageDefs) DefDatabase<DamageDef>.Add(def);
        }
    }

    private static void ChefNativeXml(RuntimeFixture fixture)
    {
        string root = ChefInstalledRoot() ?? throw new InvalidOperationException("The Kure XML fixture disappeared after test discovery.");
        using var definitions = new ChefDefinitions(root);
        foreach (string carrier in ChefCarriers)
        {
            var xml = definitions.Carriers[carrier];
            Check.Equal("AbilityUser.ProjectileDef_Ability", (string)xml.Attribute("Class")!, "generic ability projectile definition");
            Check.Equal("AbilityUser.Projectile_AbilityBase", xml.Element("thingClass")!.Value, "no vendor projectile DLL");
            var projectileXml = new XmlDocument(); projectileXml.LoadXml(xml.Element("projectile")!.ToString());
            string damage = xml.Element("projectile")!.Element("damageDef")!.Value;
            if (DefDatabase<DamageDef>.GetNamedSilentFail(damage) == null) DefDatabase<DamageDef>.Add(new DamageDef { defName = damage });
            var projectile = DirectXmlToObject.ObjectFromXml<ProjectileProperties>(projectileXml.DocumentElement!, false);
            DirectXmlCrossRefLoader.ResolveAllWantedCrossReferences(FailMode.LogErrors);
            Check.Equal(true, projectile.flyOverhead, "installed overhead policy retained");
            Check.Equal(false, projectile.alwaysFreeIntercept, "installed carrier does not opt into free interception");
        }
        foreach (var family in ChefFamilies)
        foreach (string suffix in new[] { "", "_I", "_II", "_III" })
        {
            string ability = family.Ability + suffix;
            var verb = definitions.Abilities[ability].Element("MainVerb")!;
            Check.Equal(family.Carrier, verb.Element("defaultProjectile")!.Value, "all support ranks use an audited carrier: " + ability);
            Check.Equal("TorannMagic.Verb_SB", verb.Element("verbClass")!.Value, "actual generic support cast path");
            Check.Equal("TargetThing", verb.Element("AbilityTargetCategory")!.Value, "recipient-targeted support, not a caster fallback");
            var effects = definitions.Effects(ability);
            Check.Equal(1, effects.Count(e => e.hediffDef == definitions.Buffs[family.Buff] && e.applyChance == 1 && e.severity > 0),
                "native effect XML resolves the primary buff exactly once: " + ability);
            if (family.Carrier == "Projectile_PlatedFood")
                Check.Equal(1, effects.Count(e => e.hediffDef == definitions.Buffs["TM_SatiatedHD"] && e.severity > 0), "meals carry real satiety");
        }
        var satiety = definitions.Buffs["TM_SatiatedHD"];
        Check.Equal(typeof(HediffWithComps), satiety.hediffClass, "satiety is a native timed health effect, not a custom food refiller");
        Check.Equal(true, satiety.stages.All(s => s.hungerRateFactorOffset == -.99f), "satiety reduces hunger drain by 99 percent");
        Check.Equal(true, satiety.comps.Single() is HediffCompProperties_SeverityPerDay { severityPerDay: -1.5f }, "satiety expires through native severity decay");
        RuntimeLog.AssertClean();
    }

    private static void ChefNativeHealth(RuntimeFixture fixture, (string Ability, string Carrier, string Buff) family, string suffix, string roof)
    {
        string root = ChefInstalledRoot() ?? throw new InvalidOperationException("The Kure XML fixture disappeared after test discovery.");
        using var definitions = new ChefDefinitions(root);
        using var language = new FleshStatTests.LanguageScope(fixture.Repository);
        LanguageDatabase.activeLanguage.keyedReplacements["AU_CastSuccess"] = new LoadedLanguage.KeyedReplacement { key = "AU_CastSuccess", value = "Success" };
        World(fixture, (caster, victim, projectile) =>
        {
            using var mods = new ChefModScope(true);
            using var patches = new Patches(); AddChefPatch(patches);
            using var health = new ChefHealthScope();
            projectile.def.defName = family.Carrier;
            projectile.localAbilityDef.defName = family.Ability + suffix;
            projectile.localApplyHediffs = definitions.Effects(family.Ability + suffix).Where(e => definitions.Buffs.ContainsKey(e.hediffDef.defName)).ToList();
            foreach (var pawn in new[] { caster, victim })
            {
                pawn.needs = new Pawn_NeedsTracker(pawn);
                var food = Blank<Need_Food>(); food.def = new NeedDef { defName = "ChefFood" };
                Set(food, "pawn", pawn); Set(food, "curLevelInt", .3f);
                Set(pawn.needs, "needs", new List<Need> { food }); pawn.needs.food = food;
            }
            SetChefRoof(projectile, roof); projectile.Resolve();
            Check.Equal(false, projectile.WasDestroyed, "native health delivery survives the roof");
            Check.Same(victim, projectile.Hit, "native health is applied to the selected pawn");
            Check.Equal(1, EffectRecipients.Count, "real effect dispatcher runs once");
            Check.Same(victim, EffectRecipients.Single(), "real effect dispatcher keeps the selected pawn");
            Check.Equal(0, caster.health.hediffSet.hediffs.Count, "caster receives no support effects");
            Check.Equal(projectile.localApplyHediffs.Count, victim.health.hediffSet.hediffs.Count, "exactly one native entry per primary buff, no duplicates");
            foreach (var effect in projectile.localApplyHediffs)
            {
                var actual = victim.health.hediffSet.hediffs.Single(h => h.def == effect.hediffDef);
                Check.Equal(typeof(HediffWithComps), actual.GetType(), "real native Kure health effect instantiated");
                Check.Equal(true, Math.Abs(effect.severity - actual.Severity) < .0001f, "rank-specific severity applied exactly once");
                Check.NotNull(actual.CurStage, "buff stage is active");
            }
            if (family.Carrier == "Projectile_PlatedFood")
                Check.Equal(-.99f, victim.health.hediffSet.hediffs.Single(h => h.def.defName == "TM_SatiatedHD").CurStage.hungerRateFactorOffset,
                    "real applied satiety slows hunger instead of adding food");
            Check.Equal(.3f, victim.needs.food.CurLevel, "Chef support does not invent an instant nutrition refill");
            Check.Equal(.3f, caster.needs.food.CurLevel, "caster nutrition is unchanged");
        });
    }

    private static bool ChefSkipHeadlessSideEffects() => false;
    private static bool ChefObserveRealEffects(Pawn victim) { EffectRecipients.Add(victim); return true; }

    private sealed class ChefHealthScope : IDisposable
    {
        private readonly Assembly assembly = Assembly.Load("0Harmony");
        private readonly object harmony;
        private readonly string id = "rwom.chef-health-test." + Guid.NewGuid();
        public ChefHealthScope()
        {
            var type = assembly.GetType("HarmonyLib.Harmony")!;
            harmony = Activator.CreateInstance(type, id)!;
            // Remove only World's recording-only prefix, not the production
            // recipient/roof patches. Keep real JecsLite and native health code.
            type.GetMethod("Unpatch", [typeof(MethodBase), typeof(MethodInfo)])!.Invoke(harmony,
                [typeof(Projectile_AbilityBase).GetMethod("ApplyHediffsAndMentalStates")!, typeof(AbilityProjectileTests).GetMethod(nameof(RecordEffects), BindingFlags.NonPublic | BindingFlags.Static)!]);
            Prefix(typeof(Projectile_AbilityBase).GetMethod("ApplyHediffsAndMentalStates")!, nameof(ChefObserveRealEffects));
            // Minimal world has no renderer, pawn job AI or full health-cache
            // dependency graph. Do not replace AdjustSeverity, HediffMaker,
            // AddHediff or the actual hediff severity/stage calculation.
            Prefix(typeof(HediffSet).GetMethod("DirtyCache")!, nameof(ChefSkipHeadlessSideEffects));
            Prefix(typeof(Pawn_HealthTracker).GetMethod("CheckForStateChange")!, nameof(ChefSkipHeadlessSideEffects));
            Prefix(typeof(Pawn_DrawTracker).GetMethod("Notify_DebugAffected")!, nameof(ChefSkipHeadlessSideEffects));
            Prefix(typeof(Pawn).GetProperty("DrawPos")!.GetMethod!, nameof(ChefDrawPosition));
            Prefix(typeof(MoteMaker).GetMethod("ThrowText", [typeof(UnityEngine.Vector3), typeof(Map), typeof(string), typeof(float)])!, nameof(ChefSkipHeadlessSideEffects));
        }
        private void Prefix(MethodBase original, string name)
        {
            var method = typeof(AbilityProjectileTests).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static)!;
            var hook = Activator.CreateInstance(assembly.GetType("HarmonyLib.HarmonyMethod")!, method)!;
            harmony.GetType().GetMethod("Patch")!.Invoke(harmony, [original, hook, null, null, null]);
        }
        public void Dispose() => harmony.GetType().GetMethod("UnpatchAll")!.Invoke(harmony, [id]);
    }

    private static bool ChefDrawPosition(ref UnityEngine.Vector3 __result) { __result = new UnityEngine.Vector3(6.5f, 0, 6.5f); return false; }
}
