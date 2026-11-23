using RimWorld;
using System.Reflection;
using TorannMagic.ClassProgression;
using Verse;
using static RWoM.RegressionTests.GrimoireProgressionTests;

namespace RWoM.RegressionTests;

internal static class InfiniteCombatTests
{
    public static IEnumerable<TestCase> Cases()
    {
        yield return new("InfiniteCombat.PrimaryMeleeAndDirectDefense", f =>
        {
            LoadBaseDefinitions(f);
            var (pawn, mage, might) = PawnWithComps(false, true);
            var comp = new CompClassProgression { parent = pawn };
            pawn.AllComps.Add(comp);
            comp.BeginNewProgression(Vocation.Warrior);
            comp.State.TryAddFoundation("rwom.wanderer", DisciplineDomain.Might);
            var path = comp.State.Find("rwom.wanderer");
            path.RecordCompletedTrial("rwom.wanderer.expedition");
            Set(path, "stage", InitiationStage.Master);
            might.MightData.MightUserLevel = 200;
            var account = InfiniteProgression.For(pawn);
            Check.Equal(true, account != null, "qualified warrior");
            Set(account, "available", 100L);
            for (int i = 0; i < 40; i++) account.TrySpend(InfiniteAttribute.Fortitude);
            for (int i = 0; i < 5; i++) account.TrySpend(InfiniteAttribute.CombatPower);
            var blunt = new DamageDef { defName = "Blunt" };
            var attacker = PawnWithComps(false,false).pawn;
            var hit = new DamageInfo(blunt, 100, instigator: attacker);
            comp.PostPreApplyDamage(ref hit, out bool absorbed);
            Check.Equal(false, absorbed, "partial mitigation");
            Check.Equal(95f, hit.Amount, "combat defense on recipient");
            foreach (var exempt in new[]{new DamageInfo(blunt, 100, instigator:pawn), new DamageInfo(blunt,100),
                new DamageInfo(new DamageDef{defName="Malnutrition"},100,instigator:attacker)})
            {
                var value=exempt; comp.PostPreApplyDamage(ref value,out _);
                Check.Equal(100f,value.Amount,"self, environment and starvation");
            }
            var patch = typeof(InfiniteProgression).Assembly.GetType("TorannMagic.ClassProgression.InfiniteOrdinaryMelee")!;
            var verb = new Verb_MeleeAttackDamage{caster=pawn,verbTracker=new VerbTracker(pawn)};
            IEnumerable<DamageInfo> packets=[new DamageInfo(blunt,100),new DamageInfo(blunt,10)];
            object[] args=[verb,packets];
            patch.GetMethod("Postfix", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null,args);
            var applied=((IEnumerable<DamageInfo>)args[1]).ToArray();
            Check.Equal(104f,applied[0].Amount,"primary physical contact");
            Check.Equal(10f,applied[1].Amount,"secondary remains unchanged");
        });
    }
}
