using System.Reflection;
using TorannMagic;
using Verse;
using static RWoM.RegressionTests.GrimoireProgressionTests;

namespace RWoM.RegressionTests;

internal static class SpellSkillCatalogTests
{
    private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    private sealed record Entry(MagicPowerSkill Skill, string Suffix, List<TMAbilityDef> Abilities);

    public static IEnumerable<TestCase> Cases()
    {
        yield return NoviceSpellEffectTests.Isolated("SpellSkillCatalog.ResolvesAndRoundTripsAllBranches", f =>
        {
            var p = World(f);
            var entries = Discover(p.magic.MagicData);
            var unresolved = entries.Where(entry => entry.Abilities.Count == 0 && !entry.Skill.label.StartsWith("TM_global_", StringComparison.Ordinal))
                .Select(entry => entry.Skill.label).ToArray();
            Console.WriteLine($"SKILL CATALOG resolved={entries.Count - unresolved.Length}/{entries.Count}; unresolved={string.Join(", ", unresolved)}; global exceptions=3");
            Check.Equal(0, unresolved.Length, "every discovered skill must resolve through the production lookup");
            foreach (var skill in p.magic.MagicData.AllMagicPowerSkills)
                skill.level = skill.levelMax > 0 ? 1 : 0;
            string path = f.Save(p.magic.MagicData);
            var loaded = LoadWithOwner(f, path, p.pawn);
            foreach (var saved in p.magic.MagicData.AllMagicPowerSkills)
            {
                var restored = loaded.AllMagicPowerSkills.SingleOrDefault(skill => skill.label == saved.label);
                Check.NotNull(restored, "loaded skill retains label " + saved.label);
                Check.Equal(saved.level, restored.level, "loaded skill retains invested rank " + saved.label);
                Check.Equal(saved.levelMax, restored.levelMax, "loaded skill retains rank cap " + saved.label);
            }
        });
        yield return NoviceSpellEffectTests.Isolated("SpellSkillCatalog.ManaEfficiencyUsesShippedCoefficients", f =>
        {
            var p = World(f);
            int checkedCount = 0;
            foreach (var entry in Discover(p.magic.MagicData).Where(entry => entry.Suffix == "_eff"))
            foreach (var def in entry.Abilities)
            {
                NoviceSpellEffectTests.ApplyShippedFields(f, def, "manaCost", "efficiencyReductionPercent");
                if (def.manaCost <= 0f || def.efficiencyReductionPercent <= 0f) continue;
                var skill = p.magic.MagicData.GetSkill_Efficiency(def);
                Check.Same(entry.Skill, skill, "efficiency probe retains exact owner for " + def.defName);
                int rank = Math.Min(3, skill.levelMax);
                if (rank <= 0) continue;
                skill.level = 0;
                float baseline = p.magic.ActualManaCost(def);
                skill.level = rank;
                float actual = p.magic.ActualManaCost(def);
                Near(baseline * (1f - def.efficiencyReductionPercent * rank), actual,
                    "shared mana formula for " + def.defName);
                checkedCount++;
            }
            Check.Equal(true, checkedCount > 0, "catalog finds mana-efficiency probes");
            Console.WriteLine($"SKILL CATALOG mana efficiency probes={checkedCount}");
        });
        yield return NoviceSpellEffectTests.Isolated("SpellSkillCatalog.SustainedEfficiencyUsesShippedCoefficients", f =>
        {
            var p = World(f);
            var method = typeof(CompAbilityUserMagic).GetMethod("SustainedUpkeep", Flags)!;
            int checkedCount = 0;
            foreach (var entry in Discover(p.magic.MagicData).Where(entry => entry.Suffix == "_eff"))
            foreach (var def in entry.Abilities)
            {
                NoviceSpellEffectTests.ApplyShippedFields(f, def, "upkeepEnergyCost", "upkeepRegenCost", "upkeepEfficiencyPercent");
                if (def.upkeepEfficiencyPercent <= 0f || def.upkeepEnergyCost == 0f && def.upkeepRegenCost == 0f) continue;
                var skill = p.magic.MagicData.GetSkill_Efficiency(def);
                Check.Same(entry.Skill, skill, "upkeep probe retains exact owner for " + def.defName);
                int rank = Math.Min(3, skill.levelMax);
                if (rank <= 0) continue;
                skill.level = 0;
                var initial = ((float Energy, float Regen))method.Invoke(p.magic, [def, true])!;
                skill.level = rank;
                var ranked = ((float Energy, float Regen))method.Invoke(p.magic, [def, true])!;
                Near(def.upkeepEnergyCost, initial.Energy, "base max-mana upkeep for " + def.defName);
                Near(def.upkeepRegenCost, initial.Regen, "base regen upkeep for " + def.defName);
                Near(initial.Energy * (1f - def.upkeepEfficiencyPercent * rank), ranked.Energy,
                    "ranked max-mana upkeep for " + def.defName);
                Near(initial.Regen * (1f - def.upkeepEfficiencyPercent * rank), ranked.Regen,
                    "ranked regen upkeep for " + def.defName);
                checkedCount++;
            }
            Check.Equal(true, checkedCount > 0, "catalog finds sustained-efficiency probes");
            Console.WriteLine($"SKILL CATALOG sustained efficiency probes={checkedCount}");
        });
    }

    private static MagicData LoadWithOwner(RuntimeFixture f, string path, Pawn owner)
    {
        LoadBaseDefinitions(f);
        MagicData data = null!;
        try
        {
            Scribe.loader.InitLoading(path);
            var crossRefs = typeof(ScribeLoader).GetField("crossRefs", Flags)!.GetValue(Scribe.loader)!;
            var directory = (LoadedObjectDirectory)crossRefs.GetType().GetField("loadedObjectDirectory", Flags)!.GetValue(crossRefs)!;
            directory.RegisterLoaded(owner);
            Scribe_Deep.Look(ref data, "magicData");
            Scribe.loader.FinalizeLoading();
        }
        finally { Scribe.ForceStop(); }
        RuntimeLog.AssertClean();
        return Check.NotNull(data, "Scribe loaded MagicData with its owner");
    }

    private static (Pawn pawn, CompAbilityUserMagic magic, CompAbilityUserMight might) World(RuntimeFixture f)
    {
        TorannMagic.ModOptions.Settings.Instance ??= new TorannMagic.ModOptions.Settings();
        Current.Game ??= (Game)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(Game));
        if (Current.Game.tickManager == null) Set(Current.Game, "tickManager", new TickManager());
        LoadBaseDefinitions(f);
        return PawnWithComps(true, false);
    }

    private static List<Entry> Discover(MagicData data)
    {
        var abilities = data.AllMagicPowers.Where(power => power?.TMabilityDefs != null)
            .SelectMany(power => power.TMabilityDefs.OfType<TMAbilityDef>())
            .Where(def => def != null).Distinct().ToArray();
        return data.AllMagicPowerSkills.Where(skill => skill != null && skill.label != null)
            .GroupBy(skill => skill.label, StringComparer.Ordinal)
            .Select(group => group.First())
            .Select(skill => new Entry(skill, Suffix(skill.label), abilities.Where(def =>
                ReferenceEquals(GetSkill(data, def, Suffix(skill.label)), skill)).ToList()))
            .OrderBy(entry => entry.Skill.label, StringComparer.Ordinal)
            .ToList();
    }

    private static string Suffix(string label)
    {
        foreach (string suffix in new[] { "_pwr", "_eff", "_ver" })
            if (label.EndsWith(suffix, StringComparison.Ordinal)) return suffix;
        return null!;
    }

    private static MagicPowerSkill GetSkill(MagicData data, TMAbilityDef def, string suffix)
    {
        if (suffix == "_pwr") return data.GetSkill_Power(def);
        if (suffix == "_eff") return data.GetSkill_Efficiency(def);
        if (suffix == "_ver") return data.GetSkill_Versatility(def);
        return null!;
    }

    private static void Near(float expected, float actual, string message)
        => Check.Equal(true, Math.Abs(expected - actual) <= .0001f, $"{message}: expected {expected}, got {actual}");
}
