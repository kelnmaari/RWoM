using System.Reflection;
using System.Runtime.CompilerServices;
using RimWorld;
using TorannMagic;
using Verse;
using static RWoM.RegressionTests.GrimoireProgressionTests;

namespace RWoM.RegressionTests;

// The possession hediff is the player-facing surface for the borrowed skills:
// vanilla aggregates a comp's CompTipStringExtra into the hediff tooltip, so the
// possession comp lists the soul's ordinary skills with level, passion and a
// disabled marker. Pure read — tooltip text must be stable across calls.
internal static class SpiritSkillHediffTipTests
{
    private static readonly SkillDef Mining = new() { defName = "ProjectionTipMining", label = "mining" };
    private static readonly SkillDef Cooking = new() { defName = "ProjectionTipCooking", label = "cooking" };
    private static readonly SkillDef Social = new() { defName = "ProjectionTipSocial", label = "social" };

    public static IEnumerable<TestCase> Cases()
    {
        yield return new("SpiritSkillHediffTip.PossessionTooltipListsSpiritSkills", PossessionTooltip);
        yield return new("SpiritSkillHediffTip.EmptyContainerShowsNoSkills", EmptyContainer);
    }

    private static Pawn Skillful(Pawn pawn, int miningLevel, Passion miningPassion, int cookingLevel, int socialLevel)
    {
        pawn.kindDef = new PawnKindDef { defName = "SkillProjectionPawn" };
        pawn.skills = new Pawn_SkillTracker(pawn);
        var mining = new SkillRecord(pawn, Mining) { passion = miningPassion };
        Set(mining, "levelInt", miningLevel);
        var cooking = new SkillRecord(pawn, Cooking);
        Set(cooking, "levelInt", cookingLevel);
        var social = new SkillRecord(pawn, Social) { passion = Passion.Minor };
        Set(social, "levelInt", socialLevel);
        pawn.skills.skills = [mining, cooking, social];
        return pawn;
    }

    private static (HediffWithComps Hediff, HediffComp_SpiritPossession Comp) Attached(Pawn host, Pawn? spirit)
    {
        var def = TorannMagicDefOf.TM_SpiritPossessionHD;
        if (def == null)
        {
            def = new HediffDef { defName = "TM_SpiritPossessionHD" };
            TorannMagicDefOf.TM_SpiritPossessionHD = def;
        }
        var hediff = new HediffWithComps { pawn = host, def = def };
        var comp = new HediffComp_SpiritPossession { parent = hediff };
        hediff.comps = [comp];
        host.health.hediffSet.hediffs.Add(hediff);
        if (spirit != null) comp.SpiritPawn = spirit;
        return (hediff, comp);
    }

    private static void PossessionTooltip(RuntimeFixture f)
    {
        // Skill levels walk quest work-disable checks, so the ambient game needs
        // the same minimal state the projection tests provide.
        using var game = new SpiritSkillProjectionTests.GameState();
        var spirit = Skillful(PawnWithComps(false, false).pawn, 12, Passion.Major, 3, 5);
        var host = PawnWithComps(false, false).pawn;
        host.kindDef = new PawnKindDef { defName = "SkillProjectionPawn" };
        host.health = new Pawn_HealthTracker(host);
        // The vanilla tooltip aggregation walks race.IsFlesh → FleshType, whose
        // fallback reads FleshTypeDefOf (uninitialized in the fixture game);
        // assign the private field directly so the race never touches the DefOf.
        Set(host.def.race, "fleshType", new FleshTypeDef { defName = "SpiritTipFlesh", isOrganic = true });
        // The production tip translates its keys; provide a minimal active
        // language so Translate does not log "no active language" warnings.
        var priorLanguage = LanguageDatabase.activeLanguage;
        var priorDefault = LanguageDatabase.defaultLanguage;
        var language = (LoadedLanguage)RuntimeHelpers.GetUninitializedObject(typeof(LoadedLanguage));
        language.folderName = "English";
        Set(language, "dataIsLoaded", true);
        Set(language, "workerInt", new LanguageWorker_English());
        language.keyedReplacements = new[] { "TM_SpiritPossessionSkillsHeader", "TM_SpiritPossessionPassionMajor",
                "TM_SpiritPossessionPassionMinor", "TM_SpiritPossessionSkillDisabled" }
            .ToDictionary(key => key, key => new LoadedLanguage.KeyedReplacement { key = key, value = key });
        LanguageDatabase.activeLanguage = LanguageDatabase.defaultLanguage = language;
        var (hediff, comp) = Attached(host, spirit);
        try
        {
            string tip = comp.CompTipStringExtra;
            Check.NotNull(tip, "possession tooltip lists the soul's skills");
            Check.Equal(true, tip.Contains("12"), "tooltip shows the soul's skill level");
            Check.Equal(true, tip.ToLowerInvariant().Contains("mining"), "tooltip shows the soul's skill label");
            Check.Equal(true, tip.ToLowerInvariant().Contains("cooking"), "tooltip lists every ordinary skill");
            Check.Equal(true, tip.Contains("3"), "tooltip shows the second skill's level");
            Check.Equal(true, tip.ToLowerInvariant().Contains("major"), "tooltip marks the major passion");
            Check.Equal(true, tip.ToLowerInvariant().Contains("minor"), "tooltip marks the minor passion");
            Check.Same(spirit.skills.GetSkill(Mining), spirit.skills.GetSkill(Mining), "sanity: soul records resolve");
            string again = comp.CompTipStringExtra!;
            Check.Equal(true, again == tip, "tooltip text is stable across repeated reads");
            Check.Equal(12, (int)typeof(SkillRecord).GetField("levelInt", Flags)!.GetValue(spirit.skills.GetSkill(Mining))!,
                "tooltip reads never change the soul's levels");
            Check.Equal(true, hediff.TipStringExtra.Contains(tip), "the vanilla hediff tooltip aggregates the comp tip");
        }
        finally
        {
            host.health.hediffSet.hediffs.Remove(hediff);
            LanguageDatabase.activeLanguage = priorLanguage;
            LanguageDatabase.defaultLanguage = priorDefault;
        }
    }

    private static void EmptyContainer(RuntimeFixture f)
    {
        // Container adds walk Find.Maps; provide the ambient game state.
        using var game = new SpiritSkillProjectionTests.GameState();
        var host = PawnWithComps(false, false).pawn;
        host.kindDef = new PawnKindDef { defName = "SkillProjectionPawn" };
        host.health = new Pawn_HealthTracker(host);
        var (_, comp) = Attached(host, null);
        Check.Equal(true, comp.CompTipStringExtra == null, "an empty possession container contributes no skill tip");
        var selfHost = Skillful(PawnWithComps(false, false).pawn, 7, Passion.None, 0, 0);
        var (_, selfComp) = Attached(selfHost, selfHost);
        Check.Equal(true, selfComp.CompTipStringExtra == null, "a soul cannot borrow skills from itself");
    }

    private const BindingFlags Flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
}
