using System.Reflection;
using System.Runtime.CompilerServices;
using System.Xml;
using AbilityUser;
using RimWorld;
using TorannMagic;
using TorannMagic.ClassProgression;
using Verse;
using static RWoM.RegressionTests.GrimoireProgressionTests;

namespace RWoM.RegressionTests;

internal static class BrandEffectTests
{
    public static IEnumerable<TestCase> Cases()
    {
        yield return new("BrandEffect.Fitness.NativeApplicationStartsDormant", StartsDormant);
        yield return new("BrandEffect.Fitness.NativeMaintenanceActivatesRealCapacityStage", Activates);
        yield return new("BrandEffect.Classic.Fitness.NativeMaintenanceActivatesRealCapacityStage", ClassicActivates);
        yield return new("BrandEffect.Classic.Fitness.SuccessfulManualCastReportsSuccess", ClassicReportsSuccess);
        yield return new("BrandEffect.Fitness.NativeMaintenanceUsesBrandingRank", Ranked);
        yield return new("BrandEffect.Fitness.LowManaDormancyAndRecovery", LowMana);
        yield return new("BrandEffect.Fitness.DrainSuppressesRecipientBonus", Drain);
        yield return new("BrandEffect.Fitness.MissingSourceExpires", MissingSource);
        yield return new("BrandEffect.Fitness.DestroyedSourceRemoves", DestroyedSource);
        yield return new("BrandEffect.Fitness.RefreshDoesNotStackEffectOrUpkeep", Refresh);
        yield return new("BrandEffect.Fitness.NativePaymentSeparateFromMaintenance", Payment);
        yield return new("BrandEffect.Fitness.InvalidTargetsReportFailureWithoutEffectOrPayment", InvalidTargets);
        foreach (string name in new[] { "Awareness", "Emotion", "Fitness", "Protection", "Vitality", "Siphon" })
        {
            string brand = name;
            yield return new("BrandEffect.Family.NativeLifecycle." + brand, f => Family(f, brand));
            yield return new("BrandEffect.Family.SuccessfulManualCastReportsSuccess." + brand, f => ReportsSuccess(f, brand));
        }
    }

    // All stages and comps come from the shipped XML, not the synthetic trial markers.
    // The reused fixture owns Current.Game, pawn anatomy, mana and paired-source setup.
    sealed class World : IDisposable
    {
        readonly HediffDef[] oldHediffs = DefDatabase<HediffDef>.AllDefsListForReading.ToArray();
        readonly PawnCapacityDef[] oldCapacities = DefDatabase<PawnCapacityDef>.AllDefsListForReading.ToArray();
        readonly StatDef[] oldStats = DefDatabase<StatDef>.AllDefsListForReading.ToArray();
        readonly List<(FieldInfo field, object? value)> oldFields = new();
        readonly TorannMagic.ModOptions.Settings oldSettings = TorannMagic.ModOptions.Settings.Instance;
        readonly bool oldProgressionFeature = ClassProgressionFeature.Enabled;
        readonly GolemancerTrialTests.Fixture fixture;
        readonly PresentationHooks hooks;
        public Pawn Caster => fixture.Caster;
        public Pawn Target => fixture.Target;
        public CompAbilityUserMagic Magic => fixture.Magic;
        public HediffDef Fitness => TorannMagicDefOf.TM_FitnessBrandHD;
        public World(RuntimeFixture f)
        {
            Rand.PushState(19271110);
            TorannMagic.ModOptions.Settings.Instance = new TorannMagic.ModOptions.Settings { AIHardMode = false, AIAggressiveCasting = false };
            fixture = new GolemancerTrialTests.Fixture(f);
            hooks = new PresentationHooks();
            fixture.Adept();
            DefDatabase<HediffDef>.Clear();
            var xml = new XmlDocument();
            xml.Load(Path.Combine(f.Repository, "v1.7/Defs/HediffDefs/Hediffs_Golemancer.xml"));
            foreach (string capacity in new[] { "Moving", "Manipulation", "Sight", "Talking", "Hearing", "Consciousness" })
                if (DefDatabase<PawnCapacityDef>.GetNamedSilentFail(capacity) == null)
                    DefDatabase<PawnCapacityDef>.Add(new PawnCapacityDef { defName = capacity });
            foreach (string stat in new[] { "ToxicResistance", "ImmunityGainSpeed" })
                if (DefDatabase<StatDef>.GetNamedSilentFail(stat) == null)
                    DefDatabase<StatDef>.Add(new StatDef { defName = stat });
            foreach (XmlNode node in xml.SelectNodes("/Defs/HediffDef")!)
            {
                string? name = node.SelectSingleNode("defName")?.InnerText;
                if (name == null || (!name.EndsWith("BrandHD") && name != "TM_SigilPainHD")) continue;
                var def = DirectXmlToObject.ObjectFromXml<HediffDef>(node, false);
                DefDatabase<HediffDef>.Add(def);
                var field = typeof(TorannMagicDefOf).GetField(name)!;
                oldFields.Add((field, field.GetValue(null)));
                field.SetValue(null, def);
            }
            DirectXmlCrossRefLoader.ResolveAllWantedCrossReferences(FailMode.LogErrors);
            Magic.Mana.CurLevel = .9f;
            Magic.sigilSurging = Magic.sigilDraining = false;
            Magic.MagicData.GetSkill_Power(TorannMagicDefOf.TM_Branding).level = 0;
            // Siphon really requires a magical recipient; keep its real comp and mana.
            var targetMagic = Target.GetCompAbilityUserMagic();
            Set(targetMagic, "initializedIsMagicUser", true);
            Set(targetMagic, "isMagicUser", true);
            Set(targetMagic, "magicData", new MagicData(targetMagic));
            targetMagic.maxMP = 1;
            var mana = (Need_Mana)RuntimeHelpers.GetUninitializedObject(typeof(Need_Mana));
            Set(mana, "pawn", Target); mana.def = new NeedDef { defName = "BrandEffectTargetMana" };
            Target.needs.AllNeeds.Add(mana); mana.CurLevel = .5f;
            TM_Calc.InvalidateCompCache(Target);
        }

        public (HediffWithComps marker, bool result) Cast(string name = "Fitness")
        {
            // Actual verb owns UpdateBrand and BranderPawn assignment. Only graphics
            // and health-state transitions are intercepted by the reused headless hooks.
            Set(Target, "mapIndexOrState", (sbyte)0);
            var ability = fixture.Ability(name + "Brand");
            var type = typeof(Verb_BrandFitness).Assembly.GetType("TorannMagic.Verb_Brand" + name)!;
            var verb = (Verb_UseAbility)Activator.CreateInstance(type)!;
            verb.Ability = ability; Set(verb, "caster", Caster);
            Set(verb, "currentTarget", new LocalTargetInfo(Target));
            bool result;
            try { result = (bool)type.GetMethod("TryCastShot", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(verb, null)!; }
            catch (TargetInvocationException e) { throw e.InnerException!; }
            var def = (HediffDef)typeof(TorannMagicDefOf).GetField("TM_" + name + "BrandHD")!.GetValue(null)!;
            var marker = (HediffWithComps)Check.NotNull(Target.health.hediffSet.GetFirstHediffOfDef(def), "real verb creates " + name + " marker");
            Check.Same(Caster, marker.TryGetComp<HediffComp_BrandingBase>().BranderPawn, "actual brand source assigned");
            Check.Equal(1, Magic.BrandPawns.Zip(Magic.BrandDefs).Count(pair => pair.First == Target && pair.Second == def), "one paired upkeep entry");
            // Comp.Initialize's glow requires a renderer; unspawn only after real
            // target admission. Real PostTick/CompPostTick and timing remain intact.
            Set(Target, "mapIndexOrState", (sbyte)-1);
            return (marker, result);
        }

        public void Tick(int from, int through)
        {
            for (int tick = from; tick <= through; tick++)
            {
                Set(Find.TickManager, "ticksGameInt", tick);
                Target.health.HealthTick();
            }
            RuntimeLog.AssertClean(); // HealthTick catches exceptions: never let removal hide a fixture failure.
        }
        public bool CastAt(LocalTargetInfo target)
        {
            var verb = new Verb_BrandFitness { Ability = fixture.Ability("FitnessBrand"), caster = Caster };
            Set(verb, "currentTarget", target);
            try { return (bool)typeof(Verb_Brand).GetMethod("TryCastShot", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(verb, null)!; }
            catch (TargetInvocationException e) { throw e.InnerException!; }
        }
        public void UseClassicGolemancer()
        {
            // Reuse only the world's anatomy/mana/real XML setup, not its beta
            // identity or pre-seeded role cache. Classic must resolve the trait.
            Set(fixture.Progression, "state", null);
            Caster.AllComps.Remove(fixture.Progression);
            Caster.story.traits.allTraits.Clear();
            Caster.story.traits.allTraits.Add(new Trait(TorannMagicDefOf.TM_Golemancer));
            ClassProgressionFeature.Enabled = false;
            TorannMagic.ModOptions.Settings.Instance.newProgressionBeta = false;
            Magic.customClass = null;
            Magic.customIndex = -1;
            Magic.AdvancedClasses.Clear();
            Set(Magic, "initializedIsMagicUser", false);
            Set(Magic, "isMagicUser", false);
            TM_Calc.InvalidateCompCache(Caster);
            Check.Equal(false, Caster.AllComps.OfType<CompClassProgression>().Any(), "classic has no progression carrier or state");
            Check.Equal(false, ClassIdentity.TryGetState(Caster, out _), "classic cannot use beta identity");
            Check.Equal(true, ClassIdentity.IsGolemancer(Caster), "real Golemancer trait provides classic identity");
            Check.Equal(true, Magic.IsMagicUser, "native legacy role detection recognizes Golemancer after cache reset");
        }
        public void AssertSource(Hediff marker)
        {
            Check.Same(Caster, marker.TryGetComp<HediffComp_BrandingBase>().BranderPawn, "maintenance retains exact source");
            Check.Equal(1, Magic.BrandPawns.Zip(Magic.BrandDefs).Count(pair => pair.First == Target && pair.Second == marker.def), "maintenance retains one exact source pair");
        }
        public void Dispose()
        {
            hooks.Dispose();
            foreach (var entry in oldFields) entry.field.SetValue(null, entry.value);
            fixture.Dispose();
            Restore(oldHediffs); Restore(oldCapacities); Restore(oldStats);
            TorannMagic.ModOptions.Settings.Instance = oldSettings;
            ClassProgressionFeature.Enabled = oldProgressionFeature;
            Rand.PopState();
        }
        static void Restore<T>(T[] defs) where T : Def, new()
        { DefDatabase<T>.Clear(); foreach (var def in defs) DefDatabase<T>.Add(def); }
    }

    static bool SkipPresentation() => false;
    sealed class PresentationHooks : IDisposable
    {
        readonly Type type = Assembly.Load("0Harmony").GetType("HarmonyLib.Harmony")!;
        readonly string id = "rwom.brand-effect." + Guid.NewGuid();
        readonly object harmony;
        public PresentationHooks()
        {
            harmony = Activator.CreateInstance(type, id)!;
            Prefix(typeof(Pawn_HealthTracker).GetMethod("CheckForStateChange")!);
            // Reject feedback is presentation only; admission/effect/result stay real.
            Prefix(typeof(Messages).GetMethods().Single(m => m.Name == "Message" &&
                m.GetParameters().Length == 3 && m.GetParameters()[0].ParameterType == typeof(string) &&
                m.GetParameters()[1].ParameterType == typeof(MessageTypeDef)));
            foreach (var verb in new[] { typeof(Verb_Brand), typeof(Verb_BrandProtection) })
                Prefix(verb.GetMethod("DrawBrand", BindingFlags.Instance | BindingFlags.NonPublic)!);
        }
        void Prefix(MethodInfo method)
        {
            var prefix = Activator.CreateInstance(type.Assembly.GetType("HarmonyLib.HarmonyMethod")!,
                typeof(BrandEffectTests).GetMethod(nameof(SkipPresentation), BindingFlags.Static | BindingFlags.NonPublic)!)!;
            type.GetMethod("Patch")!.Invoke(harmony, [method, prefix, null, null, null]);
        }
        public void Dispose() => type.GetMethod("UnpatchAll")!.Invoke(harmony, [id]);
    }

    static void Dormant(Hediff marker, string reason)
    {
        Check.Equal(.05f, marker.Severity, reason + " dormant severity");
        Check.Equal("dormant", marker.CurStage.label, reason + " actual XML dormant stage");
        Check.Equal(false, marker.Visible, reason + " hidden health entry");
        Check.Equal(0, marker.CapMods?.Count ?? 0, reason + " no capacity bonus");
    }
    static void FitnessActive(Hediff marker, float severity = .125f, float offset = .04f)
    {
        Check.Equal(severity, marker.Severity, "maintenance severity derived from current source rank");
        Check.Equal(true, marker.Visible, "active Fitness visible in health");
        Check.Equal(2, marker.CapMods.Count, "exactly the two shipped capacity modifiers");
        foreach (string name in new[] { "Moving", "Manipulation" })
            Check.Equal(offset, marker.CapMods.Single(m => m.capacity.defName == name).offset, name + " actual active capacity offset");
    }
    static void StartsDormant(RuntimeFixture f)
    {
        using var w = new World(f);
        var (marker, _) = w.Cast();
        Dormant(marker, "immediately after manual effect");
        w.Tick(0, 279);
        Dormant(marker, "before earliest scheduled maintenance");
    }
    static void Activates(RuntimeFixture f)
    {
        using var w = new World(f);
        var (marker, _) = w.Cast();
        w.Tick(0, 421);
        Check.Same(marker, w.Target.health.hediffSet.GetFirstHediffOfDef(w.Fitness), "actual health dispatch retained marker");
        FitnessActive(marker);
        Check.Equal(.9f, w.Magic.Mana.CurLevel, "maintenance does not repeat cast payment");
        w.AssertSource(marker);
    }
    static void ClassicActivates(RuntimeFixture f)
    {
        using var w = new World(f);
        w.UseClassicGolemancer();
        var (marker, _) = w.Cast();
        Dormant(marker, "classic manual application before maintenance");
        w.Tick(0, 421);
        Check.Same(marker, w.Target.health.hediffSet.GetFirstHediffOfDef(w.Fitness), "classic native health dispatch retains marker");
        FitnessActive(marker);
        w.AssertSource(marker);
        Check.Equal(.9f, w.Magic.Mana.CurLevel, "classic maintenance does not settle another cast");
    }
    static void ClassicReportsSuccess(RuntimeFixture f)
    {
        using var w = new World(f);
        w.UseClassicGolemancer();
        var (marker, result) = w.Cast();
        Check.Equal(true, result, "classic successful Fitness application reports success to native caller");
        w.AssertSource(marker);
    }
    static void Ranked(RuntimeFixture f)
    {
        using var w = new World(f);
        w.Magic.MagicData.GetSkill_Power(TorannMagicDefOf.TM_Branding).level = 3;
        var (marker, _) = w.Cast(); w.Tick(0, 421);
        FitnessActive(marker, .275f, .07f);
    }
    static void LowMana(RuntimeFixture f)
    {
        using var w = new World(f);
        w.Magic.Mana.CurLevel = .009f;
        var (marker, _) = w.Cast(); w.Tick(0, 421);
        Dormant(marker, "insufficient maintenance mana");
        w.AssertSource(marker);
        w.Magic.Mana.CurLevel = .01f; w.Tick(422, 842);
        FitnessActive(marker);
        w.AssertSource(marker);
        w.Magic.Mana.CurLevel = 0; w.Tick(843, 1263);
        Check.Equal(.05f, marker.Severity, "active brand returns to dormant on mana loss");
        Check.Equal(0, marker.CapMods?.Count ?? 0, "mana loss removes both active capacity bonuses");
    }
    static void Drain(RuntimeFixture f)
    {
        using var w = new World(f);
        w.Magic.sigilDraining = true;
        var (marker, _) = w.Cast(); w.Tick(0, 421);
        Dormant(marker, "drain deliberately suppresses recipient");
        Check.Equal(true, w.Caster.health.hediffSet.HasHediff(w.Fitness), "drain redirects Fitness to source");
        Check.Equal(true, w.Target.health.hediffSet.HasHediff(TorannMagicDefOf.TM_SigilPainHD), "drain applies actual recipient strain");
        w.Magic.sigilDraining = false; w.Tick(422, 842);
        FitnessActive(marker);
    }
    static void MissingSource(RuntimeFixture f)
    {
        using var w = new World(f);
        var (marker, _) = w.Cast(); marker.TryGetComp<HediffComp_BrandingBase>().BranderPawn = null;
        w.Tick(0, 842);
        Check.Equal(false, w.Target.health.hediffSet.HasHediff(w.Fitness), "source-less mark fades and native health dispatch removes it");
    }
    static void DestroyedSource(RuntimeFixture f)
    {
        using var w = new World(f);
        var (marker, _) = w.Cast(); Set(w.Caster, "mapIndexOrState", (sbyte)-2);
        Check.Equal(true, w.Caster.Destroyed, "control has destroyed source");
        w.Tick(0, 421);
        Check.Equal(false, w.Target.health.hediffSet.HasHediff(w.Fitness), "invalid source cannot leave active capacity effect");
    }
    static void Refresh(RuntimeFixture f)
    {
        using var w = new World(f);
        var (marker, _) = w.Cast(); w.Tick(0, 421); FitnessActive(marker);
        var (refreshed, _) = w.Cast();
        Check.Same(marker, refreshed, "refresh retains same health effect");
        w.Tick(422, 1263); FitnessActive(marker);
        Check.Equal(1, w.Target.health.hediffSet.hediffs.Count(h => h.def == w.Fitness), "refresh cannot duplicate capacity bonus");
        Check.Equal(1, w.Magic.BrandPawns.Count, "refresh cannot duplicate upkeep");
    }
    static void Payment(RuntimeFixture f)
    {
        using var w = new World(f);
        var previous = TorannMagic.ModOptions.Settings.Instance;
        var def = TorannMagicDefOf.TM_FitnessBrand;
        float oldCost = def.manaCost;
        try
        {
            TorannMagic.ModOptions.Settings.Instance = new TorannMagic.ModOptions.Settings { AIAggressiveCasting = false };
            var xml = new XmlDocument(); xml.Load(Path.Combine(f.Repository, "v1.7/Defs/AbilityDefs/Abilities_TMagic_Golemancer.xml"));
            var node = xml.SelectSingleNode("/Defs/TorannMagic.TMAbilityDef[defName='TM_FitnessBrand']")!;
            def.manaCost = float.Parse(node.SelectSingleNode("manaCost")!.InnerText, System.Globalization.CultureInfo.InvariantCulture);
            if (DefDatabase<HediffDef>.GetNamedSilentFail("TM_SyrriumSenseHD") == null)
                DefDatabase<HediffDef>.Add(new HediffDef { defName = "TM_SyrriumSenseHD" });
            // Exercise actual current payment callback separately: PostCastShot is
            // not the payment boundary in installed JecsLite.
            w.Magic.mpCost = 1; w.Magic.coolDown = 1;
            var ability = new MagicAbility(w.Magic); Set(ability, "powerDef", def);
            var (marker, _) = w.Cast();
            Set(w.Caster, "mapIndexOrState", (sbyte)-1);
            Set(w.Caster, "factionInt", null);
            Check.Equal(.9f, w.Magic.Mana.CurLevel, "verb effect does not impersonate job settlement");
            ability.PostAbilityAttempt();
            Check.Equal(true, Math.Abs(.8f - w.Magic.Mana.CurLevel) < .00001f, "native payment charges shipped 0.1 mana once");
            Check.Equal(1, w.Magic.MagicUsed.Count, "one real cast-use record");
            w.Tick(0, 842); FitnessActive(marker);
            Check.Equal(true, Math.Abs(.8f - w.Magic.Mana.CurLevel) < .00001f, "maintenance never charges a second cast");
            Check.Equal(1, w.Magic.MagicUsed.Count, "maintenance does not record a second cast");
            w.AssertSource(marker);
            // A second legitimate paid cast is not a duplicate settlement: it
            // refreshes the same mark and spends exactly one additional cast cost.
            Set(w.Caster, "mapIndexOrState", (sbyte)0);
            var (refresh, _) = w.Cast();
            Check.Same(marker, refresh, "second cast refreshes rather than stacking");
            Set(w.Caster, "mapIndexOrState", (sbyte)-1);
            ability.PostAbilityAttempt();
            Check.Equal(true, Math.Abs(.7f - w.Magic.Mana.CurLevel) < .00001f, "second native attempt pays exactly one further cast");
            w.Tick(843, 1684);
            Check.Equal(true, Math.Abs(.7f - w.Magic.Mana.CurLevel) < .00001f, "repeat upkeep never settles either cast again");
            Check.Equal(2, w.Magic.MagicUsed.Count, "two legitimate casts have exactly two usage records");
            FitnessActive(marker); w.AssertSource(marker);
        }
        finally { def.manaCost = oldCost; TorannMagic.ModOptions.Settings.Instance = previous; }
    }
    static void InvalidTargets(RuntimeFixture f)
    {
        using var w = new World(f);
        using var language = new SpellItemEffectTests.LanguageScope(f.Repository);
        RuntimeLog.EnsureHeadlessDefOfInitialized(typeof(MessageTypeDefOf));
        foreach (var target in new[] { new LocalTargetInfo(w.Caster), LocalTargetInfo.Invalid })
        {
            Check.Equal(false, w.CastAt(target), "self or invalid target rejected by actual brand verb");
            Check.Equal(0, w.Target.health.hediffSet.hediffs.Count, "rejected target gets no effect");
            Check.Equal(0, w.Caster.health.hediffSet.hediffs.Count, "rejected self cast gets no effect");
            Check.Equal(0, w.Magic.BrandPawns.Count, "no rejected cast upkeep target");
            Check.Equal(0, w.Magic.BrandDefs.Count, "no rejected cast upkeep definition");
            Check.Equal(.9f, w.Magic.Mana.CurLevel, "rejected verb does not spend mana");
            Check.Equal(0, w.Magic.MagicUsed.Count, "rejected verb does not record a paid cast");
        }
    }

    static void Family(RuntimeFixture f, string name)
    {
        using var w = new World(f);
        var (marker, _) = w.Cast(name);
        Dormant(marker, name + " new effect");
        w.Tick(0, name == "Protection" ? 1201 : name == "Vitality" ? 721 : 421);
        Check.Equal(.125f, marker.Severity, name + " real family comp reaches active stage");
        Check.Equal(true, marker.Visible, name + " visible after maintenance");
        Check.Equal(false, marker.ShouldRemove, name + " valid source and upkeep pair survive");
        w.AssertSource(marker);
    }
    static void ReportsSuccess(RuntimeFixture f, string name)
    {
        using var w = new World(f);
        var (marker, result) = w.Cast(name);
        Check.Equal(true, result, name + " actual successful manual application must report success to native verb caller");
    }
}
