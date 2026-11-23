using System.Reflection;
using RimWorld;
using TorannMagic;
using TorannMagic.ClassProgression;
using Verse;
using static RWoM.RegressionTests.SpiritRebirthStateTests;

namespace RWoM.RegressionTests;

// User report (Trello TevY5yDL): after a spirit leaves its body (old save), the
// possession gizmo is gone entirely — AbilityData.Powers was never restored for
// new-system spirits, because the load-time rebuild keys off base mage-class
// traits the spirit progression does not use. The exit must restore the soul's
// runtime abilities from its learned rows, and must keep doing it idempotently.
internal static class SpiritExitAbilityRestoreTests
{
    private const BindingFlags Flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

    public static IEnumerable<TestCase> Cases()
    {
        yield return new("SpiritExitAbilityRestore.RestoreAddsLearnedRuntimeOnce", RestoreAddsLearnedRuntimeOnce);
        yield return new("SpiritExitAbilityRestore.LegacyExitRestoresSoulAbilities", LegacyExitRestoresSoulAbilities);
    }

    private static int LearnedCount(Pawn soul)
    {
        var magic = soul.GetCompAbilityUserMagic();
        var data = magic?.MagicData;
        if (data == null) return 0;
        int count = 0;
        foreach (var power in data.AllMagicPowers)
            if (power?.learned == true && (power.abilityDef as TMAbilityDef)?.shouldInitialize == true &&
                magic.AbilityData.Powers.Any(p => p?.Def == power.abilityDef)) count++;
        return count;
    }

    private static void RestoreAddsLearnedRuntimeOnce(RuntimeFixture f)
    {
        using var fixture = new Fixture(f);
        var state = fixture.Begin();
        var possession = fixture.Hold(fixture.Host, fixture.Original);
        Check.Equal(true, StateInvoke(state, "TryEnterHost", fixture.Original, fixture.Host), "possession state entered");
        // The soul's possession power is learned, but its runtime ability is gone
        // (the user's post-exit state: Grimoire shows learned, gizmo bar shows none).
        var data = fixture.Magic.MagicData;
        var row = Check.NotNull(data.AllMagicPowers.FirstOrDefault(p => p.abilityDef == TorannMagicDefOf.TM_SpiritPossession),
            "spirit possession power row exists");
        row.learned = true;
        // Mirror the shipped def: TM_SpiritPossession has no shouldInitialize
        // override, so the C# default (true) governs in the real game.
        ((TMAbilityDef)row.abilityDef).shouldInitialize = true;
        ((TMAbilityDef)row.abilityDef).abilityClass = typeof(TorannMagic.MagicAbility);
        var runtime = fixture.Magic.AbilityData.Powers.Where(p => p?.Def == TorannMagicDefOf.TM_SpiritPossession).ToList();
        foreach (var ability in runtime) fixture.Magic.RemovePawnAbility(ability.Def);
        Check.Equal(true, !fixture.Magic.AbilityData.Powers.Any(p => p?.Def == TorannMagicDefOf.TM_SpiritPossession),
            "fixture precondition: learned row without runtime ability");

        Invoke(null, "RestoreOwnedAbilities", fixture.Original);
        Check.Equal(true, fixture.Magic.AbilityData.Powers.Any(p => p?.Def == TorannMagicDefOf.TM_SpiritPossession),
            "restore re-adds the learned possession ability [rows=" + data.AllMagicPowers.Count +
            " rowLearned=" + row.learned +
            " powers=" + fixture.Magic.AbilityData.Powers.Count +
            " shouldInit=" + ((TMAbilityDef)row.abilityDef).shouldInitialize +
            " feature=" + ClassProgressionFeature.Enabled + "]");
        Check.Equal(1, LearnedCount(fixture.Original), "restore never duplicates runtime entries");

        Invoke(null, "RestoreOwnedAbilities", fixture.Original);
        Check.Equal(1, LearnedCount(fixture.Original), "repeated restore is idempotent");

        // An unlearned row must never gain a runtime ability.
        var unlearned = data.AllMagicPowers.FirstOrDefault(p => p.abilityDef == TorannMagicDefOf.TM_SpiritDrain);
        if (unlearned != null) unlearned.learned = false;
        Invoke(null, "RestoreOwnedAbilities", fixture.Original);
        Check.Equal(true, !fixture.Magic.AbilityData.Powers.Any(p => p?.Def == TorannMagicDefOf.TM_SpiritDrain) || unlearned == null,
            "unlearned rows are never restored");

        // The restore is gated on the spirit-rebirth marker: ordinary pawns with
        // learned rows are managed by the classic class flows, not the spirit exit.
        var ordinary = GrimoireProgressionTests.PawnWithComps(true, false).pawn;
        var ordinaryRow = Check.NotNull(ordinary.GetCompAbilityUserMagic().MagicData.AllMagicPowers
            .FirstOrDefault(p => p.abilityDef == TorannMagicDefOf.TM_SpiritPossession), "ordinary pawn has the power row");
        ordinaryRow.learned = true;
        Invoke(null, "RestoreOwnedAbilities", ordinary);
        Check.Equal(true, !ordinary.GetCompAbilityUserMagic().AbilityData.Powers.Any(p => p?.Def == TorannMagicDefOf.TM_SpiritPossession),
            "unmarked pawns are managed by the classic flows, not the spirit exit restore");
    }

    private static void LegacyExitRestoresSoulAbilities(RuntimeFixture f)
    {
        using var fixture = new Fixture(f);
        var state = fixture.Begin();
        var possession = fixture.Hold(fixture.Host, fixture.Original);
        Check.Equal(true, StateInvoke(state, "TryEnterHost", fixture.Original, fixture.Host), "possession state entered");
        var data = fixture.Magic.MagicData;
        var row = Check.NotNull(data.AllMagicPowers.FirstOrDefault(p => p.abilityDef == TorannMagicDefOf.TM_SpiritPossession),
            "spirit possession power row exists");
        row.learned = true;
        ((TMAbilityDef)row.abilityDef).shouldInitialize = true;
        ((TMAbilityDef)row.abilityDef).abilityClass = typeof(TorannMagic.MagicAbility);
        foreach (var ability in fixture.Magic.AbilityData.Powers.Where(p => p?.Def == TorannMagicDefOf.TM_SpiritPossession).ToList())
            fixture.Magic.RemovePawnAbility(ability.Def);

        // The reported save runs classic progression ("Классические правила"):
        // the restore must work with the beta gameplay facade disabled.
        var featureWasEnabled = ClassProgressionFeature.Enabled;
        ClassProgressionFeature.Enabled = false;
        try
        {
            Invoke(null, "RestoreOwnedAbilities", fixture.Original);
            Check.Equal(true, fixture.Magic.AbilityData.Powers.Any(p => p?.Def == TorannMagicDefOf.TM_SpiritPossession),
                "classic exit restores the soul's learned runtime abilities");
            Check.Equal(1, LearnedCount(fixture.Original), "classic exit restore adds no duplicates");
        }
        finally { ClassProgressionFeature.Enabled = featureWasEnabled; }
    }

    private static object? Invoke(object? instance, string name, params object?[] args)
    {
        var method = Check.NotNull(
            typeof(SpiritRebirthState).Assembly.GetType("TorannMagic.ClassProgression.SpiritRebirthRuntime", false)?
                .GetMethod(name, Flags),
            "production spirit runtime restore helper missing: " + name);
        return method.Invoke(instance, args);
    }

    private static object? StateInvoke(object instance, string name, params object?[] args) =>
        typeof(SpiritRebirthState).GetMethod(name, Flags)!.Invoke(instance, args);
}
