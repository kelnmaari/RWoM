using System;
using System.Linq;
using TorannMagic.Compatibility;
using TorannMagic.ClassProgression;
using Verse;

namespace TorannMagic.GrimoireEditing
{
    public static class GrimoireStageEditor
    {
        public static bool AscendMagic(Pawn pawn, string classId, bool bypassTrial, out string error)
        {
            error=null;
            var progression=pawn?.GetComp<CompClassProgression>();
            if(pawn==null||pawn.Dead||pawn.Destroyed||Scribe.mode!=LoadSaveMode.Inactive
                ||progression?.SpiritRitual!=null||progression?.SpiritRebirth!=null
                ||SpiritRebirthState.TryGetPossessingSpirit(pawn,out _))
            {error="TM_EditorUnavailable";return false;}
            if(!ClassProgressionFeature.Enabled){error="TM_EditorBetaDisabled";return false;}
            var state=progression?.State;var path=state?.Find(classId);
            if(state?.Version!=ClassProgressionState.CurrentVersion||state.Vocation!=Vocation.Mage
                ||path?.Stage!=InitiationStage.Master||!ClassAscension.Candidates(pawn).Contains(classId))
            {error="TM_EditorStageSeparateAction";return false;}
            string trial=classId+".ascension";
            if(!bypassTrial&&!path.CompletedTrials.Contains(trial)){error="TM_EditorTrialRequired";return false;}
            var profile=ClassIdentity.Profile(classId);var magic=pawn.GetCompAbilityUserMagic();
            if(profile?.domain!=DisciplineDomain.Magic||magic?.ExistingMagicData==null)
            {error="TM_EditorUnsupportedClass";return false;}
            MagicPower owner=null;
            if(classId!="rwom.chaos")
            {
                var ultimate=ClassAscension.Ultimate(classId);
                var powers=ClassInitiation.Powers(magic.ExistingMagicData,profile);
                if(ultimate==null||profile.spells?.Count(s=>s?.stage==InitiationStage.Ascended&&s.ability==ultimate)!=1
                    ||powers?.Count(p=>p.TMabilityDefs.Contains(ultimate))!=1)
                {error="TM_EditorUnsupportedClass";return false;}
                owner=powers.Single(p=>p.TMabilityDefs.Contains(ultimate));
            }
            var rollback=new GrimoireSkillRollback(pawn,magic,magic.ExistingMagicData);
            var restoreStage=state.CaptureEditorMagicStage(path);
            try
            {
                if(bypassTrial)path.RecordCompletedTrial(trial);
                if(!state.TryAdvanceAfterTrial(classId,InitiationStage.Master,trial))
                {restoreStage();error="TM_EditorStale";return false;}
                ClassAscension.GrantUltimateAbilities(pawn,classId,owner);
                if(owner!=null)GrimoireKnowledge.SyncEntry(pawn,owner.abilityDef,owner.level,true);
            }
            catch(Exception exception)
            {
                rollback.Restore();restoreStage();
                TM_Log.Trace("GrimoireEditor","Ascension ability grant rolled back: "+exception);
                error="TM_EditorStageFailed";return false;
            }
            progression.SynchronizeHealthDisplay();
            return true;
        }

        // This action advances one validated magic book stage. Ascension and
        // martial choices have different lifecycle contracts and are separate actions.
        public static bool AdvanceMagic(Pawn pawn, string classId, InitiationStage expected, bool bypassTrial, out string error)
        {
            error=null;
            var progression=pawn?.GetComp<CompClassProgression>();
            if(pawn==null||pawn.Dead||pawn.Destroyed||Scribe.mode!=LoadSaveMode.Inactive
                ||progression?.SpiritRitual!=null||progression?.SpiritRebirth!=null
                ||SpiritRebirthState.TryGetPossessingSpirit(pawn,out _))
            {error="TM_EditorUnavailable";return false;}
            if(!ClassProgressionFeature.Enabled)
            {error="TM_EditorBetaDisabled";return false;}
            var state=progression?.State;var path=state?.Find(classId);
            if(path==null||state.Version!=ClassProgressionState.CurrentVersion||path.Stage!=expected)
            {error="TM_EditorStale";return false;}
            if(path.Domain!=DisciplineDomain.Magic||classId=="rwom.shadow"||classId=="rwom.wanderer"
                ||(expected!=InitiationStage.Foundation&&expected!=InitiationStage.Adept))
            {error="TM_EditorStageSeparateAction";return false;}
            var profile=ClassIdentity.Profile(classId);
            var magic=pawn.GetCompAbilityUserMagic();
            if(profile?.domain!=DisciplineDomain.Magic||profile.spells==null||magic?.ExistingMagicData==null)
            {error="TM_EditorUnsupportedClass";return false;}
            string trial=expected==InitiationStage.Foundation?profile.adeptTrialId:profile.masterTrialId;
            if(string.IsNullOrWhiteSpace(trial))
            {error="TM_EditorUnsupportedClass";return false;}
            if(!bypassTrial&&!path.CompletedTrials.Contains(trial))
            {error="TM_EditorTrialRequired";return false;}
            var next=(InitiationStage)((int)expected+1);
            var powers=ClassInitiation.Powers(magic.ExistingMagicData,profile);
            var spells=profile.spells.Where(s=>s!=null&&s.stage==next).ToList();
            if(powers==null||spells.Any(s=>s.ability==null||powers.Count(p=>p.TMabilityDefs.Contains(s.ability))!=1))
            {error="TM_EditorUnsupportedClass";return false;}
            var shared=(classId=="rwom.warlock"||classId=="rwom.succubus")?TM_ClassState.PrepareDemonOwners(magic,profile):null;
            if((classId=="rwom.warlock"||classId=="rwom.succubus")&&shared==null)
            {error="TM_EditorUnsupportedClass";return false;}
            var brands=classId=="rwom.golemancer"&&next==InitiationStage.Adept?GolemancerBrands.Prepare(magic,path):null;
            if(classId=="rwom.golemancer"&&next==InitiationStage.Adept&&brands==null)
            {error="TM_EditorUnsupportedClass";return false;}
            var rollback=new GrimoireSkillRollback(pawn,magic,magic.ExistingMagicData);
            var restoreStage=state.CaptureEditorMagicStage(path);
            try
            {
                // No item payment, XP spending, or trial event is fabricated by an editor action.
                if(bypassTrial)path.RecordCompletedTrial(trial);
                if(!state.TryAdvanceAfterTrial(classId,expected,trial))
                {restoreStage();error="TM_EditorStale";return false;}
                shared?.Apply();
                foreach(var spell in spells)
                {
                    var owner=powers.Single(p=>p.TMabilityDefs.Contains(spell.ability));
                    owner.learned=true;
                    GrimoireKnowledge.SyncEntry(pawn,owner.abilityDef,owner.level,true);
                }
                if(brands!=null)GolemancerBrands.Commit(path,brands);
                ClassSpellAccess.RestoreLearned(magic);
            }
            catch(Exception exception)
            {
                rollback.Restore();restoreStage();
                TM_Log.Trace("GrimoireEditor","Magic stage grant rolled back: "+exception);
                error="TM_EditorStageFailed";return false;
            }
            pawn.Notify_DisabledWorkTypesChanged();
            pawn.skills?.Notify_SkillDisablesChanged();
            progression.SynchronizeHealthDisplay();
            return true;
        }
    }
}
