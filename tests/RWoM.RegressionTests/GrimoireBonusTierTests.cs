using System.Reflection;
using System.Runtime.CompilerServices;
using RimWorld;
using TorannMagic;
using TorannMagic.ClassProgression;
using Verse;

namespace RWoM.RegressionTests;

internal static class GrimoireBonusTierTests
{
    public static IEnumerable<TestCase> Cases()
    {
        yield return new("GrimoireBonusTier.BetaWarriorMageDisplayAndWasteGuard", BetaWarriorMageDisplayAndWasteGuard);
        yield return new("GrimoireBonusTier.CantripsAndFieldTraining15LinesPresent", CantripsAndFieldTraining15LinesPresent);
    }

    private static void BetaWarriorMageDisplayAndWasteGuard(RuntimeFixture f)
    {
        GrimoireProgressionTests.LoadBaseDefinitions(f);
        var prevBeta = ClassProgressionFeature.Enabled;
        try
        {
            ClassProgressionFeature.Enabled = true;
            var p = GrimoireProgressionTests.PawnWithComps(true, true);
            var prog = new CompClassProgression { parent = p.pawn };
            p.pawn.AllComps.Add(prog);
            Check.Equal(true, prog.BeginNewProgression(Vocation.WarriorMage), "begin warrior-mage progression");
            var chooseWanderer = typeof(ClassProgressionState).GetMethod("ChooseWanderer", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!;
            Check.Equal(true, (bool)chooseWanderer.Invoke(prog.State, new object[] { Vocation.WarriorMage })!, "choose beta wanderer/wayfarer");

            p.magic.MagicData.MagicPowerSkill_Cantrips.Single(s => s.label == "TM_Cantrips_pwr").level = 10; // tier 2
            p.magic.MagicData.MagicPowerSkill_Cantrips.Single(s => s.label == "TM_Cantrips_ver").level = 15; // tier 3
            p.might.MightData.MightPowerSkill_FieldTraining.Single(s => s.label == "TM_FieldTraining_pwr").level = 9; // tier 1
            p.might.MightData.MightPowerSkill_FieldTraining.Single(s => s.label == "TM_FieldTraining_ver").level = 13; // tier 2

            var grimoire = (Window_TMGrimoire)RuntimeHelpers.GetUninitializedObject(typeof(Window_TMGrimoire));
            GrimoireProgressionTests.Set(grimoire, "pawn", p.pawn);
            GrimoireProgressionTests.Set(grimoire, "magic", p.magic);
            GrimoireProgressionTests.Set(grimoire, "might", p.might);
            GrimoireProgressionTests.Set(grimoire, "chaosSnapshot", new HashSet<MagicPower>());

            var mDisplay = typeof(Window_TMGrimoire).GetMethod("MagicSkillDisplayLevel", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var mCanUp = typeof(Window_TMGrimoire).GetMethod("CanUpgradeMagicSkill", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var ftBonus = typeof(Window_TMGrimoire).GetMethod("FieldTrainingBonusTier", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var wDisplay = typeof(Window_TMGrimoire).GetMethod("MightSkillDisplayLevel", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var wCanUp = typeof(Window_TMGrimoire).GetMethod("CanUpgradeMightSkill", BindingFlags.Instance | BindingFlags.NonPublic)!;

            var minionPwr = p.magic.MagicData.GetSkill_Power(TorannMagicDefOf.TM_SummonMinion)!;
            var minionVer = p.magic.MagicData.GetSkill_Versatility(TorannMagicDefOf.TM_SummonMinion)!;
            var tpPwr = p.magic.MagicData.GetSkill_Power(TorannMagicDefOf.TM_Teleport)!;
            var healPwr = p.magic.MagicData.GetSkill_Power(TorannMagicDefOf.TM_Heal)!;
            minionPwr.level = 0; minionVer.level = 0; tpPwr.level = 0; healPwr.level = 0;

            // Even with directClassAccess=true (Beta Warrior-Mage), Grimoire must show effective Cantrips floor.
            Check.Equal(2, (int)mDisplay.Invoke(grimoire, new object[] { TorannMagicDefOf.TM_SummonMinion, minionPwr, true })!, "Summon Minion Power shows Cantrips tier 2 with directClassAccess");
            Check.Equal(3, (int)mDisplay.Invoke(grimoire, new object[] { TorannMagicDefOf.TM_SummonMinion, minionVer, true })!, "Summon Minion Vers shows Cantrips tier 3 with directClassAccess");
            Check.Equal(2, (int)mDisplay.Invoke(grimoire, new object[] { TorannMagicDefOf.TM_Teleport, tpPwr, true })!, "Teleport Power shows Cantrips tier 2 with directClassAccess");
            Check.Equal(2, (int)mDisplay.Invoke(grimoire, new object[] { TorannMagicDefOf.TM_Heal, healPwr, true })!, "Heal Power shows Cantrips tier 2 with directClassAccess");

            // Wasted-point guard: cannot buy raw 0->1 when Cantrips already grants tier 2 or max tier 3.
            Check.Equal(false, (bool)mCanUp.Invoke(grimoire, new object[] { TorannMagicDefOf.TM_SummonMinion, minionPwr, true, true, 0, 5 })!, "cannot waste SP on raw 0->1 covered by Cantrips tier 2");
            Check.Equal(false, (bool)mCanUp.Invoke(grimoire, new object[] { TorannMagicDefOf.TM_SummonMinion, minionVer, true, true, 0, 5 })!, "cannot spend SP when Cantrips already caps tier 3");

            // Once raw level reaches the Cantrips floor (2 == 2), buying 2->3 IS productive and allowed.
            minionPwr.level = 2;
            Check.Equal(true, (bool)mCanUp.Invoke(grimoire, new object[] { TorannMagicDefOf.TM_SummonMinion, minionPwr, true, true, 0, 5 })!, "can upgrade 2->3 once raw matches Cantrips floor");

            // Field Training (Lethality/Survival) -> TM_Legion display and guard
            var legionPwr = new MightPowerSkill("TM_Legion_pwr", "TM_Legion_pwr_desc") { level = 0, levelMax = 3, costToLevel = 1 };
            var legionVer = new MightPowerSkill("TM_Legion_ver", "TM_Legion_ver_desc") { level = 0, levelMax = 3, costToLevel = 1 };
            var sprintPwr = new MightPowerSkill("TM_Sprint_pwr", "TM_Sprint_pwr_desc") { level = 0, levelMax = 3, costToLevel = 1 };

            Check.Equal(1, (int)wDisplay.Invoke(grimoire, new object[] { TorannMagicDefOf.TM_Legion, legionPwr })!, "Legion Power shows Lethality Lv.9 tier 1");
            Check.Equal(2, (int)wDisplay.Invoke(grimoire, new object[] { TorannMagicDefOf.TM_Legion, legionVer })!, "Legion Vers shows Survival Lv.13 tier 2");
            Check.Equal(false, (bool)wCanUp.Invoke(grimoire, new object[] { TorannMagicDefOf.TM_Legion, legionPwr, true, 0, 5 })!, "cannot waste SP on Legion Power 0->1 covered by Lethality tier 1");
            Check.Equal(false, (bool)wCanUp.Invoke(grimoire, new object[] { TorannMagicDefOf.TM_Legion, legionVer, true, 0, 5 })!, "cannot waste SP on Legion Vers 0->1 covered by Survival tier 2");
            legionVer.level = 2;
            Check.Equal(true, (bool)wCanUp.Invoke(grimoire, new object[] { TorannMagicDefOf.TM_Legion, legionVer, true, 0, 5 })!, "can upgrade Legion Vers 2->3 once raw matches Survival tier 2");
            Check.Equal(0, (int)ftBonus.Invoke(grimoire, new object[] { TorannMagicDefOf.TM_Sprint, sprintPwr.label })!, "non-Legion might skill does not show Field Training Legion floor");
        }
        finally
        {
            ClassProgressionFeature.Enabled = prevBeta;
        }
    }

    private static void CantripsAndFieldTraining15LinesPresent(RuntimeFixture f)
    {
        string xml = File.ReadAllText(Path.Combine(f.Repository, "Languages/English/Keyed/TM_English.xml"));
        foreach (var key in new[] { "TM_Cantrips_pwr_desc", "TM_Cantrips_ver_desc", "TM_FieldTraining_pwr_desc", "TM_FieldTraining_ver_desc" })
        {
            int start = xml.IndexOf($"<{key}>", StringComparison.Ordinal);
            int end = xml.IndexOf($"</{key}>", StringComparison.Ordinal);
            Check.Equal(true, start >= 0 && end > start, $"{key} exists in English XML");
            string body = xml.Substring(start, end - start);
            Check.Equal(true, body.Contains("Level 14:", StringComparison.Ordinal), $"{key} contains Level 14");
            Check.Equal(true, body.Contains("Level 15:", StringComparison.Ordinal), $"{key} contains Level 15");
        }
    }
}
