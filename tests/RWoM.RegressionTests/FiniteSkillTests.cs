using System.Reflection;
using RimWorld;
using TorannMagic;
using TorannMagic.ClassProgression;
using Verse;
using static RWoM.RegressionTests.GrimoireProgressionTests;

namespace RWoM.RegressionTests;

internal static class FiniteSkillTests
{
    public static IEnumerable<TestCase> Cases()
    {
        yield return new("FiniteSkills.OwnerAliasesAndNegativeControls", f => {
            foreach (string brand in new[] {"Awareness","Emotion","Fitness","Protection","Siphon","Vitality"})
                Check.Equal("TM_Branding", FiniteSkillTrees.OwnerId("TM_" + brand + "Brand"), brand);
            foreach (var pair in new[] {("TM_LightSkipMass","TM_LightSkipGlobal"), ("TM_HerbalBliss","TM_HerbalClarity"),
                ("TM_Mk203GL","TM_Buckshot"), ("TM_CommanderOperationAid","TM_CommanderOperationEvac")})
                Check.Equal(FiniteSkillTrees.OwnerId(pair.Item1), FiniteSkillTrees.OwnerId(pair.Item2), pair.Item1);
            foreach (string id in new[]{"TM_LichForm","TM_CompVerb","TM_DismissMinion","TM_DismissHeater","TM_Artifact_Conviction"})
                Check.Equal(0, FiniteSkillTrees.LineCount(id), id);
            Check.Equal(1, FiniteSkillTrees.LineCount("TM_BurningFury"), "no invented second line");
        });
        yield return new("FiniteSkills.PurchasePaymentPermanentOwnersAndSave", f => {
            LoadBaseDefinitions(f);
            var (pawn, magic, might) = PawnWithComps(true,true);
            might.MightData.MightAbilityPoints = 7;
            magic.MagicData.MagicAbilityPoints = 8;
            might.skill_Buckshot = true;
            Check.Equal(false, FiniteSkillTrees.TryBuy(pawn,"TM_Buckshot",0,0), "classic remains opt-in");
            var progression = new CompClassProgression {parent=pawn};
            pawn.AllComps.Add(progression);
            Check.Equal(true, progression.BeginNewProgression(Vocation.WarriorMage), "enroll");
            for (int line=0; line<2; line++)
            {
                for (int rank=0; rank<3; rank++)
                {
                    Check.Equal(true, FiniteSkillTrees.TryBuy(pawn, "TM_Buckshot", line, rank), "one purchase");
                    Check.Equal(false, FiniteSkillTrees.TryBuy(pawn,"TM_Mk203GL",line,rank), "no replay via alias");
                    Check.Equal(rank+1, FiniteSkillTrees.Rank(pawn, "TM_Buckshot",line), "effect rank");
                }
                Check.Equal(false, FiniteSkillTrees.TryBuy(pawn,"TM_Buckshot",line,3), "capped");
            }
            Check.Equal(1, might.MightData.MightAbilityPoints, "six ordinary physical points");
            Check.Equal(8, magic.MagicData.MagicAbilityPoints, "magic budget untouched");
            var ledger = typeof(CompClassProgression).GetField("finiteSkills", BindingFlags.NonPublic|BindingFlags.Instance)!;
            IExposable state = (IExposable)ledger.GetValue(progression)!;
            string path = Path.Combine(f.WorkingDirectory,"finite-shared-owner.xml");
            try { Scribe.saver.InitSaving(path,"regression"); Scribe_Deep.Look(ref state,"state"); Scribe.saver.FinalizeSaving(); }
            finally { Scribe.ForceStop(); }
            IExposable loaded = null!;
            try { Scribe.loader.InitLoading(path); Scribe_Deep.Look(ref loaded,"state"); Scribe.loader.FinalizeLoading(); }
            finally { Scribe.ForceStop(); }
            Set(progression,"state",null!);
            Check.Equal(0,FiniteSkillTrees.Rank(pawn,"TM_Buckshot",1),"classic freezes paid ranks");
            Set(progression,"state",new ClassProgressionState(Vocation.Mage));
            Check.Equal(0,FiniteSkillTrees.Rank(pawn,"TM_Buckshot",1),"opposite vocation freezes purchases");
            Set(progression,"state",new ClassProgressionState(Vocation.WarriorMage));
            ledger.SetValue(progression,loaded);
            Check.Equal(6,(int)loaded.GetType().GetMethod("Spent",BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(loaded,[true])!,"editor budget retains six spent points");
            Check.Equal(3,FiniteSkillTrees.Rank(pawn,"TM_Buckshot",1),"saved rank");
            might.skill_Buckshot=false;
            might.MightData.AllMightPowers.Where(p=>p?.TMabilityDefs?.Any(a=>a?.defName is "TM_Buckshot" or "TM_Mk203GL")==true).ToList().ForEach(p=>p.learned=false);
            Check.Equal(0,FiniteSkillTrees.Rank(pawn,"TM_Mk203GL",1),"temporarily inaccessible");
            might.skill_Mk203GL=true;
            Check.Equal(3,FiniteSkillTrees.Rank(pawn,"TM_Mk203GL",1),"permanent source returns");
            Check.Equal(false, FiniteSkillTrees.TryBuy(pawn,"TM_LichForm",0,0),"transformation excluded");
        });
        foreach (string id in new[] {"TM_HeavyBlow","TM_StrongBack","TM_ThickSkin","TM_FightersFocus","TM_EnchantedAura","TM_FitnessBrand","TM_AwarenessBrand","TM_VitalityBrand"})
            yield return new("FiniteSkills.StockStage." + id, f =>
            {
                var operation=typeof(FiniteSkillTrees).Assembly.GetType("TorannMagic.ClassProgression.FiniteHediffStages")!
                    .GetMethod("Adjust",BindingFlags.NonPublic|BindingFlags.Static)!;
                string name=id switch {
                    "TM_HeavyBlow"=>"MeleeWeapon_DamageMultiplier", "TM_StrongBack"=>"CarryingCapacity",
                    "TM_ThickSkin"=>"ArmorRating_Sharp", "TM_FightersFocus"=>"PainShockThreshold",
                    "TM_EnchantedAura"=>"SocialImpact", _=>"ToxicResistance"
                };
                var source=new HediffStage {
                    statOffsets=[new StatModifier {stat=new StatDef {defName=name},value=.2f}],
                    statFactors=[new StatModifier {stat=new StatDef {defName="ToxicResistance"},value=1.2f}],
                    capMods=[new PawnCapacityModifier {offset=.2f}],restFallFactor=1.1f
                };
                for(int rank=0;rank<=3;rank++)
                {
                    var result=(HediffStage)operation.Invoke(null,[source,id,rank,rank])!;
                    float expected=id switch {
                        "TM_StrongBack"=>.2f+2f*rank, "TM_EnchantedAura"=>.2f*(1f+.03f*rank),
                        "TM_HeavyBlow" or "TM_ThickSkin" or "TM_FightersFocus"=>.2f+.01f*rank,_=>.2f
                    };
                    Check.Equal(true,Math.Abs(result.statOffsets[0].value-expected)<.00001f,"native offset at "+rank);
                    if(id=="TM_StrongBack") Check.Equal(true,Math.Abs(result.restFallFactor-(1f+.1f*(1f-.05f*rank)))<.00001f,"own fatigue only");
                    if(id=="TM_VitalityBrand") Check.Equal(true,Math.Abs(result.statFactors[0].value-(1f+.2f*(1f+.03f*rank)))<.00001f,"scale positive portion only");
                    if(id is "TM_FitnessBrand" or "TM_AwarenessBrand") Check.Equal(true,Math.Abs(result.capMods[0].offset-.2f*(1f+.03f*rank))<.00001f,"native capacity bonus");
                    Check.Equal(.2f,source.statOffsets[0].value,"global definition untouched");
                    Check.Equal(1.2f,source.statFactors[0].value,"global factors untouched");
                    Check.Equal(.2f,source.capMods[0].offset,"global capacities untouched");
                }
            });
        yield return new("FiniteSkills.TransferOnlyRecoversRealLoss", f => {
            var method = typeof(FiniteSkillTrees).Assembly.GetType("TorannMagic.ClassProgression.FiniteSkillEffects")!
                .GetMethod("Transfer", BindingFlags.Static | BindingFlags.NonPublic)!;
            float Amount(float removed,float original,int rank) => (float)method.Invoke(null,[removed,original,rank])!;
            for (int rank=0;rank<=3;rank++) {
                Check.Equal(0f,Amount(0f,9f,rank),"unfunded cast");
                Check.Equal(1f,Amount(1f,2f,rank),"no new mana");
                Check.Equal(true,Math.Abs(Amount(1f,.6f,rank)-(.6f+.02f*rank))<.00001f,"recover only transfer loss");
            }
        });
    }
}
