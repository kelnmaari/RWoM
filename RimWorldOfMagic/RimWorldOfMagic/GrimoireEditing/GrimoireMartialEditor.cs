using System;
using System.Collections.Generic;
using System.Linq;
using TorannMagic.ClassProgression;
using Verse;

namespace TorannMagic.GrimoireEditing
{
    public static class GrimoireMartialEditor
    {
        public sealed class Choice
        {
            public string Id, Trial;
            internal Func<bool> Claim;
            public string Label => Id=="TM_GladiatorLastCircle"?"TM_EditorLastCircle".Translate().ToString():
                Id=="TM_GladiatorCoverAlly"?"TM_EditorCoverAlly".Translate().ToString():
                DefDatabase<TMAbilityDef>.GetNamedSilentFail(Id)?.LabelCap.ToString() ?? Id.Translate().ToString();
        }

        public static bool NeedsSchool(Pawn pawn) => SuperSoldierMartialPath.Path(pawn)!=null&&SuperSoldierMartialPath.Existing(SuperSoldierMartialPath.Path(pawn))?.School==null;

        public static IEnumerable<string> Schools => SuperSoldierMartialPath.Schools;

        public static bool SelectSchool(Pawn pawn,string school,out string error)
        {
            error="TM_EditorUnavailable";
            var comp=pawn?.GetComp<CompClassProgression>();
            if(pawn==null||pawn.Dead||pawn.Destroyed||Scribe.mode!=LoadSaveMode.Inactive||comp?.SpiritRebirth!=null||comp?.SpiritRitual!=null||SpiritRebirthState.TryGetPossessingSpirit(pawn,out _))return false;
            if(!ClassProgressionFeature.Enabled||comp?.State?.Version!=ClassProgressionState.CurrentVersion||pawn.GetCompAbilityUserMight()?.ExistingMightData==null)return false;
            if(!SuperSoldierMartialPath.SelectSchool(pawn,school)){error="TM_EditorMartialChoiceRefused";return false;}
            var might=pawn.GetCompAbilityUserMight();
            foreach(var owner in GrimoireEditorSummary.ExistingPowers<MightPower>(might.ExistingMightData).Where(p=>p.learned))
                GrimoireKnowledge.SyncEntry(pawn,owner.abilityDef,owner.level,true);
            error=null;return true;
        }

        public static List<Choice> Choices(Pawn pawn,string id,InitiationStage stage)
        {
            var result=new List<Choice>();
            void Add(string ability,string trial,Func<bool> claim)=>result.Add(new Choice{Id=ability,Trial=trial,Claim=claim});
            if(id=="rwom.bladedancer")
            {
                if(stage==InitiationStage.Foundation)Add("TM_BladeSpin","rwom.bladedancer.foundation",()=>BladeCareer.Claim(pawn));
                if(stage==InitiationStage.Adept)Add("TM_SeismicSlash","rwom.bladedancer.mastery",()=>BladeMastery.Claim(pawn));
                if(stage==InitiationStage.Master)
                {Add("TM_PhaseStrike","rwom.bladedancer.routes",()=>BladeAscension.Choose(pawn,false));Add("TM_BladeSevenSteps","rwom.bladedancer.routes",()=>BladeAscension.Choose(pawn,true));}
            }
            if(id=="rwom.ranger")
            {
                if(stage==InitiationStage.Foundation)Add("TM_PoisonTrap","rwom.ranger.companion",()=>RangerCareer.Claim(pawn));
                if(stage==InitiationStage.Adept)Add("TM_RangerSafeTrail","rwom.ranger.routes",()=>RangerMastery.Claim(pawn));
                if(stage==InitiationStage.Master)
                {Add("TM_ArrowStorm","rwom.ranger.guardian",()=>RangerAscension.Choose(pawn,false));Add("TM_RangerBreakthrough","rwom.ranger.guardian",()=>RangerAscension.Choose(pawn,true));}
            }
            if(id=="rwom.sniper")
            {
                if(stage==InitiationStage.Foundation)
                {Add("TM_Headshot",SniperSurvey.Trial,()=>SniperSurvey.Choose(pawn,SniperShotChoice.Headshot));Add("TM_SniperAimedShot",SniperSurvey.Trial,()=>SniperSurvey.Choose(pawn,SniperShotChoice.Aimed));}
                if(stage==InitiationStage.Adept)Add("TM_DisablingShot","rwom.sniper.mastery",()=>SniperMastery.Claim(pawn));
                if(stage==InitiationStage.Master)
                {Add("TM_ShadowSlayer","rwom.sniper.evacuation",()=>SniperAscension.Choose(pawn,false));Add("TM_SniperSingleOpening","rwom.sniper.evacuation",()=>SniperAscension.Choose(pawn,true));}
            }
            if(id=="rwom.gladiator")
            {
                if(stage==InitiationStage.Foundation)
                {Add("TM_Fortitude","rwom.gladiator.relief",()=>JobDriver_GladiatorDefense.Choose(pawn,GladiatorDefense.Fortitude));Add("TM_GladiatorCoverAlly","rwom.gladiator.relief",()=>JobDriver_GladiatorDefense.Choose(pawn,GladiatorDefense.Cover));}
                if(stage==InitiationStage.Adept)
                {Add("TM_Cleave",GladiatorMastery.Trial,()=>GladiatorMastery.Choose(pawn,GladiatorAttack.Cleave));Add("TM_GladiatorSweep",GladiatorMastery.Trial,()=>GladiatorMastery.Choose(pawn,GladiatorAttack.Sweep));}
                if(stage==InitiationStage.Master)
                {Add("TM_Whirlwind",GladiatorAscension.Trial,()=>GladiatorAscension.Choose(pawn,GladiatorUltimate.Whirlwind));Add("TM_GladiatorLastCircle",GladiatorAscension.Trial,()=>GladiatorAscension.Choose(pawn,GladiatorUltimate.LastCircle));}
            }
            if(stage>=InitiationStage.Foundation&&stage<InitiationStage.Ascended)
            {
                void Standard(string primary,string alternative,Func<bool,bool> claim)
                {
                    string trial=id+"."+stage;
                    Add(stage==InitiationStage.Master?primary:"TM_EditorAdvanceStage",trial,()=>claim(false));
                    if(stage==InitiationStage.Master)Add(alternative,trial,()=>claim(true));
                }
                if(id==DeathKnightMartialPath.ClassId)Standard("TM_GraveBlade","TM_DKOath",choice=>DeathKnightMartialPath.Claim(pawn,choice));
                if(id==FacelessMartialPath.ClassId)Standard("TM_Possess","TM_FacelessVirtuoso",choice=>FacelessMartialPath.Claim(pawn,choice));
                if(id==ShadowWalkerMartialPath.ClassId)Standard("TM_ShadowWalkerStrongStrike","TM_ShadowWalkerLongVeil",choice=>ShadowWalkerMartialPath.Claim(pawn,choice));
                if(id==MonkMartialPath.ClassId)Standard("TM_ChiBurst",MonkMartialPath.MeridianName,choice=>MonkMartialPath.Claim(pawn,choice));
                if(id==PsionicMartialPath.Career)Standard("TM_PsionicStorm",PsionicMartialPath.Crucible,choice=>PsionicMartialPath.Claim(pawn,choice));
                if(id==CommanderMartialPath.PathId)Standard("TM_CommanderAura","TM_CommanderEveryoneHome",choice=>new CommanderMartialPath().Claim(pawn,choice));
                if(id==ApothecaryMartialPath.Career)Standard("TM_Elixir",ApothecaryMartialPath.Kit,choice=>ApothecaryMartialPath.Claim(pawn,choice));
                if(id==SuperSoldierMartialPath.PathId&&!NeedsSchool(pawn))Standard("TM_SoldierMarksman","TM_SoldierSurgeon",choice=>SuperSoldierMartialPath.Advance(pawn,choice));
            }
            return result;
        }

        public static bool Advance(Pawn pawn,string id,InitiationStage expected,string choiceId,bool bypassTrial,out string error)
        {
            error=null;
            var comp=pawn?.GetComp<CompClassProgression>();
            if(pawn==null||pawn.Dead||pawn.Destroyed||Scribe.mode!=LoadSaveMode.Inactive||comp?.SpiritRebirth!=null||comp?.SpiritRitual!=null
                ||SpiritRebirthState.TryGetPossessingSpirit(pawn,out _))
            {error="TM_EditorUnavailable";return false;}
            if(!ClassProgressionFeature.Enabled){error="TM_EditorBetaDisabled";return false;}
            var path=comp?.State?.Find(id);var might=pawn.GetCompAbilityUserMight();
            if(comp?.State?.Version!=ClassProgressionState.CurrentVersion||path?.Domain!=DisciplineDomain.Might||path.Stage!=expected||might?.ExistingMightData==null)
            {error="TM_EditorStale";return false;}
            var choice=Choices(pawn,id,expected).SingleOrDefault(c=>c.Id==choiceId);
            if(choice==null){error="TM_EditorStageSeparateAction";return false;}
            if(expected==InitiationStage.Master&&might.MightData.MightUserLevel<30)
            {error="TM_EditorMartialLevelRequired";return false;}
            bool hadTrial=path.CompletedTrials.Contains(choice.Trial);
            if(!bypassTrial&&!hadTrial){error="TM_EditorTrialRequired";return false;}
            var rollback=new GrimoireSkillRollback(pawn,might,might.ExistingMightData);
            rollback.RememberMartialStage(comp.State,path);
            try
            {
            if(bypassTrial&&!hadTrial)path.RecordCompletedTrial(choice.Trial);
            bool claimed;
            if(bypassTrial&&id=="rwom.ranger"&&expected==InitiationStage.Foundation)claimed=RangerCareer.ClaimFromEditor(pawn);
            else if(bypassTrial&&id==CommanderMartialPath.PathId)claimed=new CommanderMartialPath().ClaimFromEditor(pawn,choice.Id=="TM_CommanderEveryoneHome");
            else if(bypassTrial&&id==ApothecaryMartialPath.Career)claimed=ApothecaryMartialPath.ClaimFromEditor(pawn,choice.Id==ApothecaryMartialPath.Kit);
            else if(bypassTrial&&id==SuperSoldierMartialPath.PathId)claimed=SuperSoldierMartialPath.AdvanceFromEditor(pawn,choice.Id=="TM_SoldierSurgeon");
            else claimed=choice.Claim();
            if(!claimed)
            {
                rollback.Restore();
                error="TM_EditorMartialChoiceRefused";return false;
            }
            TM_ClassState.RestoreCurrentMightRuntime(might);
            foreach(var owner in GrimoireEditorSummary.ExistingPowers<MightPower>(might.ExistingMightData).Where(p=>p.learned))
                GrimoireKnowledge.SyncEntry(pawn,owner.abilityDef,owner.level,true);
            }
            catch(Exception)
            {
                rollback.Restore();error="TM_EditorStageFailed";return false;
            }
            comp.SynchronizeHealthDisplay();
            return true;
        }
    }
}

