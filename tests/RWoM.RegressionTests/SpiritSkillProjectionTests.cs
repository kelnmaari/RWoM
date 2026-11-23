using System.Reflection;
using System.Runtime.CompilerServices;
using RimWorld;
using TorannMagic;
using TorannMagic.ClassProgression;
using Verse;
using static RWoM.RegressionTests.GrimoireProgressionTests;

namespace RWoM.RegressionTests;

// While a spirit possesses a body, ordinary skill reads resolve to the spirit
// pawn's records, so work speed, passions and XP earned by the body belong to
// the possessor. The projection is pure read time, which is what lets an
// already-possessed legacy save (the hediff container holding the original
// pawn) gain this behavior on load without migration or a new marker.
internal static class SpiritSkillProjectionTests
{
    public static IEnumerable<TestCase> Cases()
    {
        yield return new("SpiritSkillProjection.PossessedHostUsesSpiritSkills", PossessedHost);
        yield return new("SpiritSkillProjection.HostTrackerIsNeverRewritten", HostTrackerIsNeverRewritten);
        yield return new("SpiritSkillProjection.PossessionLiftsGhostSkillRestrictions", GhostRestrictions);
    }

    private static readonly SkillDef Mining = new() { defName = "ProjectionMining", label = "mining" };
    private static readonly SkillDef Cooking = new() { defName = "ProjectionCooking", label = "cooking" };

    private static Pawn Skillful(Pawn pawn, int miningLevel, float miningXp, Passion miningPassion, int cookingLevel)
    {
        // SkillRecord level reads walk CombinedDisabledWorkTags, which needs a kindDef.
        pawn.kindDef = new PawnKindDef { defName = "SkillProjectionPawn" };
        pawn.skills = new Pawn_SkillTracker(pawn);
        var mining = new SkillRecord(pawn, Mining) { passion = miningPassion };
        Set(mining, "levelInt", miningLevel);
        Set(mining, "xpSinceLastLevel", miningXp);
        var cooking = new SkillRecord(pawn, Cooking);
        Set(cooking, "levelInt", cookingLevel);
        pawn.skills.skills = [mining, cooking];
        return pawn;
    }

    private static void WithoutAgeProblems(Pawn pawn)
    {
        // Real Learn rate factors touch the life stage; mirror the proven
        // Apothecary save fixture instead of pretending the tracker is empty.
        pawn.ageTracker = new Pawn_AgeTracker(pawn);
        Set(pawn.ageTracker, "ageBiologicalTicksInt", 25L * GenDate.TicksPerYear);
        Set(pawn.ageTracker, "cachedLifeStageIndex", 0);
        pawn.def.race.lifeStageAges = pawn.def.race.lifeStageAges ?? [];
    }

    private sealed class Possession : IDisposable
    {
        internal readonly HediffWithComps Hediff;
        internal readonly HediffComp_SpiritPossession Comp;
        private readonly Pawn host;
        private readonly List<HediffCompProperties> savedComps;

        internal Possession(Pawn host, Pawn? spirit)
        {
            this.host = host;
            var def = TorannMagicDefOf.TM_SpiritPossessionHD;
            if (def == null)
            {
                def = new HediffDef { defName = "TM_SpiritPossessionHD" };
                TorannMagicDefOf.TM_SpiritPossessionHD = def;
            }
            savedComps = def.comps;
            def.comps = [new HediffCompProperties { compClass = typeof(HediffComp_SpiritPossession) }];
            if (DefDatabase<HediffDef>.GetNamedSilentFail(def.defName) == null) DefDatabase<HediffDef>.Add(def);
            Hediff = new HediffWithComps { pawn = host, def = def };
            Comp = new HediffComp_SpiritPossession { parent = Hediff };
            Hediff.comps = [Comp];
            host.health.hediffSet.hediffs.Add(Hediff);
            if (spirit != null) Comp.SpiritPawn = spirit;
        }

        public void Dispose()
        {
            TorannMagicDefOf.TM_SpiritPossessionHD.comps = savedComps;
            host.health.hediffSet.hediffs.Remove(Hediff);
        }
    }

    private static void PossessedHost(RuntimeFixture f)
    {
        using var game = new GameState();
        using var hooks = new Hooks();
        var spirit = Skillful(PawnWithComps(false, false).pawn, 12, 0f, Passion.Major, 3);
        var host = Skillful(PawnWithComps(false, false).pawn, 2, 0f, Passion.None, 8);
        WithoutAgeProblems(spirit);
        WithoutAgeProblems(host);

        Check.Equal(2, host.skills.GetSkill(Mining).Level, "unpossessed body keeps its own skill level");
        using (var possession = new Possession(host, spirit))
        {
            Check.Equal(12, host.skills.GetSkill(Mining).Level, "possessed body uses the spirit's skill level");
            Check.Equal(Passion.Major, host.skills.GetSkill(Mining).passion, "possessed body uses the spirit's passion");
            Check.Equal(3, host.skills.GetSkill(Cooking).Level, "every ordinary skill projects from the spirit");
            Check.Same(spirit.skills.GetSkill(Mining), host.skills.GetSkill(Mining), "reads return the spirit's own record");

            host.skills.Learn(Mining, 1000f, direct: true);
            Check.Equal(2, host.skills.skills[0].Level, "XP earned by the body never rewrites the host record");
            Check.Equal(0f, (float)typeof(SkillRecord).GetField("xpSinceLastLevel", Flags)!.GetValue(host.skills.skills[0])!,
                "host record XP stays untouched while possessed");
            Check.Equal(true, (float)typeof(SkillRecord).GetField("xpSinceLastLevel", Flags)!.GetValue(spirit.skills.skills[0])! > 0f,
                "XP earned by the possessed body trains the spirit record");

            float spiritXp = (float)typeof(SkillRecord).GetField("xpSinceLastLevel", Flags)!.GetValue(spirit.skills.skills[0])!;
            _ = host.skills.GetSkill(Mining);
            Check.Equal(spiritXp, (float)typeof(SkillRecord).GetField("xpSinceLastLevel", Flags)!.GetValue(spirit.skills.skills[0])!,
                "skill reads never grant or decay XP by themselves");
        }
        Check.Equal(2, host.skills.GetSkill(Mining).Level, "ended possession restores the body's own skill");

        using (new Possession(host, null))
        {
            Check.Equal(2, host.skills.GetSkill(Mining).Level, "an empty possession container degrades to the host tracker");
        }
    }

    private static void HostTrackerIsNeverRewritten(RuntimeFixture f)
    {
        using var game = new GameState();
        using var hooks = new Hooks();
        var spirit = Skillful(PawnWithComps(false, false).pawn, 5, 0f, Passion.None, 0);
        var host = Skillful(PawnWithComps(false, false).pawn, 2, 7f, Passion.None, 0);
        WithoutAgeProblems(spirit);
        WithoutAgeProblems(host);
        using var possession = new Possession(host, spirit);
        for (int i = 0; i < 5; i++) _ = host.skills.GetSkill(Mining);
        var hostRecord = host.skills.skills[0];
        Check.Equal(2, hostRecord.Level, "repeated possessed reads keep the host level");
        Check.Equal(7f, (float)typeof(SkillRecord).GetField("xpSinceLastLevel", Flags)!.GetValue(hostRecord)!,
            "repeated possessed reads keep the host XP");
        Check.Same(hostRecord, host.skills.skills[0], "host record identity survives the possessed period");

        // Legacy saves store the possession in the same hediff container without
        // any feature-specific marker; the projection therefore applies to an
        // already-possessed save on load with no migration step.
        Check.Equal(5, host.skills.GetSkill(Mining).Level, "already-possessed legacy state projects on load");
        spirit.skills.GetSkill(Mining).passion = Passion.Minor;
        Check.Equal(Passion.Minor, host.skills.GetSkill(Mining).passion, "projection always reads live spirit data");
    }

    // A spirit in ghost form carries work restrictions: its skill records cache
    // TotallyDisabled=true (the user-visible "0 (недоступен)" state). While the
    // spirit possesses a body, those ghost-form restrictions must not govern the
    // borrowed body — reads, XP and the tooltip treat the skills as usable. The
    // restriction returns the moment the spirit leaves the container.
    private static void GhostRestrictions(RuntimeFixture f)
    {
        using var game = new GameState();
        using var hooks = new Hooks();
        var spirit = Skillful(PawnWithComps(false, false).pawn, 12, 0f, Passion.Major, 3);
        var host = Skillful(PawnWithComps(false, false).pawn, 2, 0f, Passion.None, 8);
        WithoutAgeProblems(spirit);
        WithoutAgeProblems(host);
        foreach (var record in spirit.skills.skills)
            Set(record, "cachedTotallyDisabled", Verse.BoolUnknown.True);
        Check.Equal(true, spirit.skills.GetSkill(Mining).TotallyDisabled, "fixture precondition: ghost form disables the spirit's skills");
        Check.Equal(0, spirit.skills.GetSkill(Mining).Level, "fixture precondition: disabled skills read as zero in ghost form");

        using var possession = new Possession(host, spirit);
        {
            Check.Equal(false, spirit.skills.GetSkill(Mining).TotallyDisabled, "possession lifts ghost-form skill restrictions");
            Check.Equal(12, host.skills.GetSkill(Mining).Level, "possessed host reads the unrestricted spirit skill level");
            Check.Equal(true, host.skills.skills[0].TotallyDisabled == false, "host's own records keep their native state");
            host.skills.Learn(Mining, 1000f, direct: true);
            Check.Equal(true, (float)typeof(SkillRecord).GetField("xpSinceLastLevel", Flags)!.GetValue(spirit.skills.skills[0])! > 0f,
                "restricted-while-ghost skills still train from body XP while possessing");
            Check.Equal(2, host.skills.skills[0].Level, "host record untouched");
            // Mirror the production exit: the soul leaves the container (RemovePossession drops it), so the ghost-form restrictions return.
            possession.Comp.GetDirectlyHeldThings().Remove(spirit);
            Set(spirit, "holdingOwner", null);
        }
        Check.Equal(true, spirit.skills.GetSkill(Mining).TotallyDisabled, "ended possession restores the ghost-form restrictions");
        Check.Equal(0, spirit.skills.GetSkill(Mining).Level, "freed spirit reads zero again outside a body");
    }

    // The harness never runs the mod constructor, so install the exact production
    // patch class; real startup registration is covered by the classic startup case.
    private sealed class Hooks : IDisposable
    {
        private readonly Type type = Assembly.Load("0Harmony").GetType("HarmonyLib.Harmony")!;
        private readonly object harmony;
        private readonly string id = "rwom.tests.spirit-skill-projection." + Guid.NewGuid();
        internal Hooks()
        {
            harmony = Activator.CreateInstance(type, id)!;
            var patch = typeof(CompClassProgression).Assembly.GetType("TorannMagic.SpiritSkillProjectionPatch");
            Check.NotNull(patch, "production spirit skill projection patch exists");
            var processor = type.GetMethod("CreateClassProcessor")!.Invoke(harmony, new object?[] { patch! })!;
            processor.GetType().GetMethod("Patch")!.Invoke(processor, null);
            var disabledPatch = typeof(CompClassProgression).Assembly.GetType("TorannMagic.SpiritSkillDisabledPatch");
            if (disabledPatch != null)
            {
                var disabledProcessor = type.GetMethod("CreateClassProcessor")!.Invoke(harmony, new object?[] { disabledPatch })!;
                disabledProcessor.GetType().GetMethod("Patch")!.Invoke(disabledProcessor, null);
            }
        }
        public void Dispose() => type.GetMethod("UnpatchAll")!.Invoke(harmony, [id]);
    }

    // SkillRecord level reads walk quest work-disable checks, so the ambient game
    // needs the same minimal state other fixture-owned tests provide.
    internal sealed class GameState : IDisposable
    {
        private readonly Game previous = Current.Game;
        internal GameState()
        {
            var game = (Game)RuntimeHelpers.GetUninitializedObject(typeof(Game));
            Set(game, "tickManager", new TickManager());
            Set(game, "questManager", new QuestManager());
            // Container adds walk Find.Maps to strip designations; the ambient
            // game needs an (empty) map list for that path.
            Set(game, "maps", new List<Map>());
            Current.Game = game;
        }
        public void Dispose() => Current.Game = previous;
    }

    private const BindingFlags Flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
}
