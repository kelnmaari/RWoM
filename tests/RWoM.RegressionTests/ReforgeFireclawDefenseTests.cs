using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Xml.Linq;
using RimWorld;
using TorannMagic;
using Verse;

namespace RWoM.RegressionTests;

internal static class ReforgeFireclawDefenseTests
{
    const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    static readonly string[] Owned = ["TM_ReforgeFireclawDamage"];
    static FieldInfo Field(Type t, string name) => t.GetField(name, Flags)!;
    static Dictionary<DamageDef, float> Cache(object o) => (Dictionary<DamageDef, float>)Field(o.GetType(), "cachedDamageFactors").GetValue(o)!;
    static DamageFactor Factor(DamageDef def, float factor) => new() { damageDef = def, factor = factor };
    static float Query(Pawn pawn, DamageDef? def, bool genes) => genes ? pawn.genes.FactorForDamage(new DamageInfo(def, 20)) : pawn.health.hediffSet.FactorForDamage(new DamageInfo(def, 20));

    static float capturedDamage;
    static DamageDef? capturedDef;
    static readonly BodyPartRecord FixturePart = new() { def = new BodyPartDef(), groups = [] };
    static bool HealthBoundary(out bool absorbed) { absorbed = false; return false; }
    static bool ExactPart(ref BodyPartRecord __result) { __result = FixturePart; return false; }
    static bool InjuryBoundary(float totalDamage, DamageInfo dinfo, ref float __result)
    { capturedDamage = totalDamage; capturedDef = dinfo.Def; __result = totalDamage; return false; }
    static readonly List<(float Factor, bool Original)> Observed = [];
    static void Observe(float __result, bool __runOriginal) => Observed.Add((__result, __runOriginal));

    sealed class BoundaryPatches : IDisposable
    {
        readonly Type ht = Assembly.Load("0Harmony").GetType("HarmonyLib.Harmony")!;
        readonly Type hm = Assembly.Load("0Harmony").GetType("HarmonyLib.HarmonyMethod")!;
        readonly object harmony;
        readonly string id = "rwom.fire-defense-boundary." + Guid.NewGuid();
        internal BoundaryPatches() => harmony = Activator.CreateInstance(ht, id)!;
        internal void Patch(MethodBase target, string method, bool postfix = false)
        {
            var patch = Activator.CreateInstance(hm, typeof(ReforgeFireclawDefenseTests).GetMethod(method, Flags)!)!;
            ht.GetMethod("Patch")!.Invoke(harmony, [target, postfix ? null : patch, postfix ? patch : null, null, null]);
        }
        public void Dispose() => ht.GetMethod("UnpatchAll")!.Invoke(harmony, [id]);
    }

    public sealed class FixedIncomingWorker : StatWorker
    { public override float GetValueUnfinalized(StatRequest req, bool applyPostProcess = true) => stat.defaultBaseValue; }

    // Test fixture controls only DLC flags/registered identities. Active, CurStage and both query bodies are native.
    sealed class Scope : IDisposable
    {
        readonly object installed = Field(typeof(ModLister), "biotechInstalled").GetValue(null)!;
        readonly DamageDef[] previous = DefDatabase<DamageDef>.AllDefsListForReading.ToArray();
        readonly DamageDef oldFlame = DamageDefOf.Flame, oldBurn = DamageDefOf.Burn, oldBomb = DamageDefOf.Bomb;
        readonly FleshStatTests.ProductionPatches patches = new();
        internal readonly DamageDef Flame = new() { defName = "Flame" }, Burn = new() { defName = "Burn" }, Bomb = new() { defName = "Bomb" }, Classic = new() { defName = "Firebolt" };
        internal readonly DamageDef[] Damage;
        internal Scope()
        {
            Field(typeof(ModLister), "biotechInstalled").SetValue(null, true);
            DefDatabase<DamageDef>.Clear();
            Damage = Owned.Select(name => new DamageDef { defName = name }).ToArray();
            foreach (var def in Damage.Concat([Flame, Burn, Bomb, Classic])) DefDatabase<DamageDef>.Add(def);
            DamageDefOf.Flame = Flame; DamageDefOf.Burn = Burn; DamageDefOf.Bomb = Bomb;
            foreach (string name in new[] { "FireDefenseGeneQueryPatch", "FireDefenseHediffQueryPatch" })
            {
                var type = typeof(MagicAbility).Assembly.GetType("TorannMagic.Reforge." + name);
                if (type != null) patches.Add(type); // Allows behavioral RED against the original native entrypoints.
            }
        }
        public void Dispose()
        {
            patches.Dispose();
            DefDatabase<DamageDef>.Clear(); foreach (var def in previous) DefDatabase<DamageDef>.Add(def);
            DamageDefOf.Flame = oldFlame; DamageDefOf.Burn = oldBurn; DamageDefOf.Bomb = oldBomb;
            Field(typeof(ModLister), "biotechInstalled").SetValue(null, installed);
        }
        internal Pawn Pawn()
        {
            var def = (ThingDef)RuntimeHelpers.GetUninitializedObject(typeof(ThingDef));
            def.defName = "FireDefenseFixtureHuman"; def.race = new RaceProperties();
            var pawn = new Pawn { def = def };
            pawn.genes = new Pawn_GeneTracker(pawn); pawn.health = new Pawn_HealthTracker(pawn);
            Field(typeof(ThingWithComps), "comps").SetValue(pawn, new List<ThingComp>());
            return pawn;
        }
        internal Gene Gene(Pawn pawn, params DamageFactor[] factors)
        {
            var gene = new Gene { pawn = pawn, def = new GeneDef { damageFactors = factors.ToList() } };
            pawn.genes.Xenogenes.Add(gene);
            Field(typeof(Pawn_GeneTracker), "cachedGenes").SetValue(pawn.genes, null);
            return gene;
        }
        internal Hediff Hediff(Pawn pawn, params DamageFactor[] factors)
        {
            var hediff = new Hediff { pawn = pawn, def = new HediffDef { stages = [new HediffStage { damageFactors = factors.ToList() }] } };
            pawn.health.hediffSet.hediffs.Add(hediff); return hediff;
        }
        internal void Source(Pawn pawn, bool genes, params DamageFactor[] factors) { if (genes) Gene(pawn, factors); else Hediff(pawn, factors); }
    }

    static XElement Installed(string file, string kind, string name) => XDocument.Load(Path.Combine(Path.GetDirectoryName(typeof(Pawn).Assembly.Location)!, "Data", file)).Root!.Elements(kind).Single(e => (string?)e.Element("defName") == name);
    static float Value(XElement e) => float.Parse(e.Value, CultureInfo.InvariantCulture);
    static float GeneFlame(string name) => Value(Installed(name == "FireResistant" ? "Biotech/Defs/GeneDefs/GeneDefs_Misc.xml" : "Biotech/Defs/GeneDefs/GeneDefs_Sanguophage.xml", "GeneDef", name).Element("damageFactors")!.Element("Flame")!);
    static XElement Metalblood() => Installed("Anomaly/Defs/HediffDefs/Hediffs_Global_Misc.xml", "HediffDef", "Metalblood").Element("stages")!.Element("li")!;

    public static IEnumerable<TestCase> Cases()
    {
        foreach (string name in Owned)
            yield return new("ReforgeFireclawDefense.NativeDamageOrdering." + name, _ =>
            {
                using var s = new Scope(); using var hooks = new BoundaryPatches(); var pawn = s.Pawn();
                var damage = s.Damage[Array.IndexOf(Owned, name)];
                var flameXml = XDocument.Load(Path.Combine(Path.GetDirectoryName(typeof(Pawn).Assembly.Location)!, "Data/Core/Defs/DamageDefs/Damages_Environmental.xml")).Root!.Elements("DamageDef").Single(e => (string?)e.Attribute("Name") == "Flame");
                Field(typeof(DamageDef), "externalViolence").SetValue(damage, bool.Parse(flameXml.Element("externalViolence")!.Value));
                RuntimeHelpers.RunClassConstructor(typeof(BodyPartGroupDefOf).TypeHandle);
                if (((List<string>)Field(typeof(RuntimeLog), "Problems").GetValue(null)!).Count > 0) RuntimeLog.AcceptHeadlessDefOfInitialization("BodyPartGroupDefOf");
                var xml = Metalblood(); s.Hediff(pawn, Factor(s.Flame, Value(xml.Element("damageFactors")!.Element("Flame")!)), Factor(s.Burn, Value(xml.Element("damageFactors")!.Element("Burn")!)));
                var previousStat = StatDefOf.IncomingDamageFactor; var previousGame = Current.Game;
                try
                {
                    Current.Game = (Game)RuntimeHelpers.GetUninitializedObject(typeof(Game));
                    Field(typeof(Game), "tickManager").SetValue(Current.Game, new TickManager());
                    Current.Game.Scenario = new Scenario();
                    // Controlled stat fixture supplies the installed Metalblood stat value. The actual GetStatValue call remains native.
                    StatDefOf.IncomingDamageFactor = new StatDef { defName = "FireDefenseIncoming", defaultBaseValue = Value(xml.Element("statFactors")!.Element("IncomingDamageFactor")!), minValue = 0, maxValue = 99, workerClass = typeof(FixedIncomingWorker) };
                    StatDefOf.IncomingDamageFactor.Worker.SetCacheability(false);
                    hooks.Patch(typeof(Pawn_HealthTracker).GetMethod("PreApplyDamage")!, nameof(HealthBoundary));
                    hooks.Patch(typeof(DamageWorker_AddInjury).GetMethod("GetExactPartFromDamageInfo", Flags)!, nameof(ExactPart));
                    hooks.Patch(typeof(DamageWorker_AddInjury).GetMethod("FinalizeAndAddInjury", Flags, null, [typeof(Pawn), typeof(float), typeof(DamageInfo), typeof(DamageWorker.DamageResult)], null)!, nameof(InjuryBoundary));
                    foreach (float geneFactor in new[] { 1f, .25f })
                    {
                        if (geneFactor != 1) s.Gene(pawn, Factor(s.Flame, geneFactor));
                        // Pawn honors the active-DLC gate; supplied gene factor is also checked independently above.
                        var activeField = Field(typeof(ModsConfig), "biotechActive"); var previousActive = activeField.GetValue(null);
                        var packet = new DamageInfo(damage, 20); packet.SetIgnoreArmor(true); packet.SetAllowDamagePropagation(false);
                        try { activeField.SetValue(null, true); pawn.PreApplyDamage(ref packet, out var absorbed); Check.Equal(false, absorbed, "controlled health callback boundary"); }
                        finally { activeField.SetValue(null, previousActive); }
                        Check.Equal(80f * geneFactor, packet.Amount, "real Pawn.PreApplyDamage combines native gene and stage queries once");
                        capturedDamage = -1; capturedDef = null;
                        typeof(DamageWorker_AddInjury).GetMethod("ApplyDamageToPart", Flags)!.Invoke(new DamageWorker_AddInjury(), [packet, pawn, new DamageWorker.DamageResult()]);
                        Check.Equal(40f * geneFactor, capturedDamage, "native injury multiplication applies independent generic .5 after one fire x4");
                        Check.Same(damage, capturedDef, "native boundary retains owned DamageDef"); Check.Same(damage, packet.Def, "caller packet identity preserved");
                    }
                }
                finally { StatDefOf.IncomingDamageFactor = previousStat; Current.Game = previousGame; }
            });
        foreach (string name in Owned)
        foreach (string geneName in new[] { "FireResistant", "FireWeakness" })
            yield return new("ReforgeFireclawDefense.InstalledGene." + name + "." + geneName, _ =>
            {
                using var s = new Scope(); var pawn = s.Pawn(); float factor = GeneFlame(geneName);
                Check.Equal(geneName == "FireResistant" ? .25f : 4f, factor, "installed DLC factor");
                s.Gene(pawn, Factor(s.Flame, factor));
                Check.Equal(factor, Query(pawn, s.Damage[Array.IndexOf(Owned, name)], true), "real native gene entrypoint recognizes owned fire");
            });
        foreach (string name in Owned)
            yield return new("ReforgeFireclawDefense.InstalledMetalblood." + name, _ =>
            {
                using var s = new Scope(); var pawn = s.Pawn(); var xml = Metalblood();
                Check.Equal(.5f, Value(xml.Element("statFactors")!.Element("IncomingDamageFactor")!), "independent installed general resistance");
                var entries = xml.Element("damageFactors")!.Elements().Select(e => Factor(e.Name.LocalName == "Flame" ? s.Flame : s.Burn, Value(e))).ToArray();
                Check.Equal(2, entries.Length, "installed Flame/Burn alternatives"); s.Hediff(pawn, entries);
                Check.Equal(4f, Query(pawn, s.Damage[Array.IndexOf(Owned, name)], false), "Metalblood fire factor once");
            });
    }
}
