using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using RimWorld;
using TorannMagic;
using Verse;
using Verse.AI;
using AbilityUser;
using TorannMagic.ClassProgression;

namespace RWoM.RegressionTests;

// Player report: the monk's Meditate autocast re-proc'd its activation every
// cooldown even mid-task with nothing to gain. The utility gate must fire only
// when meditation would actually do something (heal, purge, break-risk relief,
// or chi/rest building while idle) and never interrupt real work for a trickle.
internal static class MonkMeditateTests
{
    public static IEnumerable<TestCase> Cases()
    {
        yield return new("MonkMeditate.HealthyIdleBuildsChi", HealthyIdle);
        yield return new("MonkMeditate.WorkingPawnNotInterruptedForTrickle", WorkingTrickle);
        yield return new("MonkMeditate.HighChiSkips", HighChi);
        yield return new("MonkMeditate.FullSessionThreshold", FullSessionThreshold);
        yield return new("MonkMeditate.CultivationThreshold", CultivationThreshold);
        yield return new("MonkMeditate.ActiveMeditationDoesNotRestart", ActiveMeditationDoesNotRestart);
        yield return new("MonkMeditate.TiredBuildsRest", Tired);
        yield return new("MonkMeditate.InjuryAlwaysWorthIt", Injured);
        yield return new("MonkMeditate.NoChiHediffSkipsUntilGrant", NoChi);
        yield return new("MonkMeditate.JobGateHonorsKnowledge", JobGateHonorsKnowledge);
        yield return new("MonkMeditate.JobGateToleratesMissingChi", JobGateToleratesMissingChi);
    }

    // Ф4: the JobGiver decision core reads the knowledge store like the
    // dispatch, and the chi hediff lag (60-tick grant cadence) must skip
    // quietly instead of NRE-ing.
    static void JobGateHonorsKnowledge(RuntimeFixture _)
    {
        var pawn = Pawn(working: false);
        SetChi(pawn, 10f);
        var power = new MightPower(new List<AbilityUser.AbilityDef> { MeditateDef() }) { learned = true, autocast = true };
        var ability = new PawnAbility { Def = MeditateDef() };

        // No knowledge comp: legacy flags decide — on.
        Check.Equal(true, TM_Calc.MonkMeditateJobGate(pawn, power, ability, FindChi(pawn)), "legacy-only path stays on");

        // The store says OFF while legacy says ON.
        var knowledge = new AbilityKnowledgeComp { parent = pawn };
        pawn.AllComps.Add(knowledge);
        var entry = knowledge.GetOrCreate(TorannMagic.SpellIds.Of(power.abilityDef), 0);
        entry.learned = true;
        entry.autocast = false;
        Check.Equal(false, TM_Calc.MonkMeditateJobGate(pawn, power, ability, FindChi(pawn)), "knowledge autocast=false gates the job giver");

        // The store says ON while legacy says OFF.
        power.autocast = false;
        entry.autocast = true;
        Check.Equal(true, TM_Calc.MonkMeditateJobGate(pawn, power, ability, FindChi(pawn)), "knowledge autocast=true enables the job giver");
    }

    static void JobGateToleratesMissingChi(RuntimeFixture _)
    {
        var pawn = Pawn(working: false); // no chi hediff added
        var power = new MightPower(new List<AbilityUser.AbilityDef> { MeditateDef() }) { learned = true, autocast = true };
        var ability = new PawnAbility { Def = MeditateDef() };
        Check.Equal(false, TM_Calc.MonkMeditateJobGate(pawn, power, ability, null), "missing chi hediff skips without throwing");
        Check.Equal(false, TM_Calc.MonkMeditateJobGate(pawn, power, null, null), "missing runtime ability skips without throwing");
    }

    // The real AbilityDef ctor loads shaders (BaseContent) — bypass only that.
    static TMAbilityDef MeditateDef()
    {
        var def = (TMAbilityDef)RuntimeHelpers.GetUninitializedObject(typeof(TMAbilityDef));
        def.defName = "TM_Meditate";
        def.label = "TM_Meditate";
        return def;
    }

    static Hediff FindChi(Pawn pawn)
        => pawn.health.hediffSet.hediffs.FirstOrDefault(h => h.def == ChiDef);

    static Pawn Pawn(bool working, float rest = 1f)
    {
        var def = (ThingDef)RuntimeHelpers.GetUninitializedObject(typeof(ThingDef));
        def.defName = "MonkMeditatePawn"; def.category = ThingCategory.Pawn;
        def.race = new RaceProperties { intelligence = Intelligence.Humanlike };
        var pawn = new Pawn { def = def };
        pawn.health = new Pawn_HealthTracker(pawn);
        pawn.needs = new Pawn_NeedsTracker(pawn);
        pawn.needs.rest = new Need_Rest(pawn) { def = new NeedDef { defName = "MonkMeditateRest" } };
        pawn.needs.rest.CurLevel = rest;
        pawn.jobs = new Pawn_JobTracker(pawn);
        // Comps must be a real per-pawn list: the AllComps getter returns the
        // SHARED EmptyCompsList when the field is null, and Add would pollute it.
        // The field is declared on ThingWithComps, not Pawn.
        for (Type type = pawn.GetType(); type != null; type = type.BaseType)
        {
            var compsField = type.GetField("comps", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
            if (compsField == null) continue;
            compsField.SetValue(pawn, new List<ThingComp>());
            break;
        }
        if (working)
        {
            // Any work-giver job registers as "busy with real work".
            var job = new Job { def = new JobDef { defName = "MonkMeditateFakeWork" } };
            job.workGiverDef = new WorkGiverDef { defName = "MonkMeditateFakeWg" };
            FleshStatTests.Set(pawn.jobs, "curJob", job);
        }
        return pawn;
    }

    private static readonly HediffDef ChiDef = new HediffDef { defName = "TM_ChiHD" };

    static void SetChi(Pawn pawn, float severity)
    {
        var chi = new Hediff { def = ChiDef, pawn = pawn };
        typeof(Hediff).GetField("severityInt", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(chi, severity);
        pawn.health.hediffSet.hediffs.Add(chi);
    }

    static bool Worth(Pawn pawn)
    {
        HediffDef old = TorannMagicDefOf.TM_ChiHD;
        TorannMagicDefOf.TM_ChiHD = ChiDef;
        try { return TM_Calc.MonkMeditateWorthAutocast(pawn); }
        finally { TorannMagicDefOf.TM_ChiHD = old; }
    }

    static void HealthyIdle(RuntimeFixture _)
    {
        var pawn = Pawn(working: false);
        SetChi(pawn, 10f);
        Check.Equal(true, Worth(pawn), "an idle healthy monk may build chi");
    }

    static void WorkingTrickle(RuntimeFixture _)
    {
        var pawn = Pawn(working: true);
        SetChi(pawn, 10f);
        Check.Equal(false, Worth(pawn), "a working pawn is never interrupted for a chi trickle");
    }

    static void HighChi(RuntimeFixture _)
    {
        var pawn = Pawn(working: false);
        SetChi(pawn, 99f);
        Check.Equal(false, Worth(pawn), "high chi skips the cast even when idle");
    }

    static void CheckAutocast(Pawn pawn, float chi, bool expected, string reason)
    {
        FindChi(pawn).Severity = chi;
        var power = new MightPower(new List<AbilityUser.AbilityDef> { MeditateDef() }) { learned = true, autocast = true };
        var ability = new PawnAbility { Def = power.abilityDef };
        Check.Equal(expected, Worth(pawn), reason + " (ability)");
        Check.Equal(expected, TM_Calc.MonkMeditateJobGate(pawn, power, ability, FindChi(pawn)), reason + " (scheduled job)");
    }

    static void FullSessionThreshold(RuntimeFixture _)
    {
        var pawn = Pawn(working: false);
        SetChi(pawn, 99f);
        var might = new CompAbilityUserMight { parent = pawn };
        var data = new MightData(might);
        GrimoireProgressionTests.Set(might, "mightData", data);
        pawn.AllComps.Add(might);
        var deepMeditation = data.MightPowerSkill_Meditate.Single(s => s.label == "TM_Meditate_eff");

        float untrainedBoundary = 100f - 134 * .3f;
        CheckAutocast(pawn, untrainedBoundary, false, "a deficit equal to one session waits");
        CheckAutocast(pawn, 59f, true, "a deficit greater than one session allows meditation");
        deepMeditation.level = 3;
        CheckAutocast(pawn, 59f, false, "Deep Meditation raises the recovery threshold");
        CheckAutocast(pawn, 47f, true, "trained recovery fits the available capacity");
    }

    static void CultivationThreshold(RuntimeFixture _)
    {
        var pawn = Pawn(working: false);
        var state = new ClassProgressionState(Vocation.Warrior);
        state.TryAddFoundation("rwom.monk", DisciplineDomain.Might);
        var path = state.Find("rwom.monk")!;
        GrimoireProgressionTests.Set(path, "MartialAlternate", true);
        var progression = new CompClassProgression { parent = pawn };
        pawn.AllComps.Add(progression);
        GrimoireProgressionTests.Set(progression, "state", state);
        SetChi(pawn, 99f);

        bool oldEnabled = ClassProgressionFeature.Enabled;
        try
        {
            ClassProgressionFeature.Enabled = true;
            CheckAutocast(pawn, 99f, false, "one missing chi does not start cultivation");
            CheckAutocast(pawn, 94f, false, "six missing chi equals the first rank's recovery");
            CheckAutocast(pawn, 93f, true, "the first rank can recover six of seven missing chi");
            var api = typeof(MightAbility).Assembly.GetType("TorannMagic.ClassProgression.MonkMartialPath", true)!;
            var data = api.GetMethod("Writable", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, [path])!;
            GrimoireProgressionTests.Set(data, "SealUpgrades", 2);
            CheckAutocast(pawn, 93f, false, "the third rank recovers ten chi");
            CheckAutocast(pawn, 89f, true, "the third rank's recovery fits with eleven missing chi");
        }
        finally { ClassProgressionFeature.Enabled = oldEnabled; }
    }

    static void ActiveMeditationDoesNotRestart(RuntimeFixture _)
    {
        var pawn = Pawn(working: false);
        SetChi(pawn, 10f);
        var oldJob = TorannMagicDefOf.JobDriver_TM_Meditate;
        var meditateJob = new JobDef { defName = "JobDriver_TM_Meditate" };
        TorannMagicDefOf.JobDriver_TM_Meditate = meditateJob;
        try
        {
            FleshStatTests.Set(pawn.jobs, "curJob", new Job { def = meditateJob });
            CheckAutocast(pawn, 10f, false, "an in-progress meditation is allowed to finish");
        }
        finally { TorannMagicDefOf.JobDriver_TM_Meditate = oldJob; }
    }

    static void Tired(RuntimeFixture _)
    {
        var pawn = Pawn(working: true, rest: .2f);
        SetChi(pawn, 10f);
        Check.Equal(true, Worth(pawn), "a tired working monk still benefits from the rest trickle");
    }

    static void NoChi(RuntimeFixture _)
    {
        // Freshly created monk: the chi hediff is granted by the might comp a tick
        // later; until then the autocast must not start a job it cannot track.
        var pawn = Pawn(working: false);
        Check.Equal(false, Worth(pawn), "a monk without the chi hediff yet skips meditate");
    }

    static void Injured(RuntimeFixture _)
    {
        var pawn = Pawn(working: true);
        SetChi(pawn, 99f);
        var injury = new Hediff_Injury
        {
            def = new HediffDef { defName = "MonkMeditateScratch", hediffClass = typeof(Hediff_Injury) },
            pawn = pawn, Severity = 5f
        };
        var part = new BodyPartRecord { def = new BodyPartDef { defName = "MonkMeditateTorso" } };
        FleshStatTests.Set(injury, "part", part);
        pawn.health.hediffSet.hediffs.Add(injury);
        Check.Equal(true, Worth(pawn), "wounds always justify the cast, even mid-task");
    }
}
