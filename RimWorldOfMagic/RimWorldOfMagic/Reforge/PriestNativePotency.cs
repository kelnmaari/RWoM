#if RW17
using System;
using System.Runtime.CompilerServices;
using Verse;
namespace TorannMagic.Reforge
{
    // Unsaved provenance of one normal native ResolveEnchantments completion.
    internal static class PriestNativePotency
    {
        sealed class State { internal Frame Active; internal Evidence Current; }
        internal sealed class Frame
        {
            internal Pawn Pawn; internal CompAbilityUserMagic Comp; internal Need_Mana Need;
            internal PawnCareerArchive Archive; internal Game Game; internal Frame Parent;
            internal bool Poisoned;
        }
        internal sealed class Evidence
        {
            readonly Frame frame; readonly ResourceDiscipline.Revision revision;
            internal float ArcaneFactor { get; }
            internal Evidence(Frame frame, ResourceDiscipline.Revision revision, float factor)
            { this.frame=frame;this.revision=revision;ArcaneFactor=factor; }
            internal bool Current()
            {
                return states.TryGetValue(frame.Comp,out var state) && state.Active==null && ReferenceEquals(state.Current,this)
                    && NativeCurrent(frame) && ResourceDiscipline.TryGetRevision(frame.Pawn,out var current)
                    && current!=null && ReferenceEquals(current,revision);
            }
        }
        static readonly ConditionalWeakTable<CompAbilityUserMagic,State> states=new ConditionalWeakTable<CompAbilityUserMagic,State>();
        internal static Frame Enter(CompAbilityUserMagic comp)
        {
            if(comp==null)return null;
            var p=comp.Pawn;var a=PawnCareerRepository.TryGet(p);
            if(!PriestGameplay.IsProductionBinding(a) && !states.TryGetValue(comp,out _))return null;
            var state=states.GetValue(comp,_=>new State());state.Current=null;
            var frame=new Frame{Pawn=p,Comp=comp,Need=p?.needs?.TryGetNeed<Need_Mana>(),Archive=a,Game=Current.Game,Parent=state.Active};
            if(state.Active!=null){state.Active.Poisoned=true;frame.Poisoned=true;}
            state.Active=frame;return frame;
        }
        static bool NativeCurrent(Frame f)=>f!=null && !f.Poisoned && f.Game!=null && f.Game==Current.Game
            && f.Pawn!=null && f.Comp.parent==f.Pawn && f.Pawn.GetCompAbilityUserMagic()==f.Comp
            && f.Comp.MagicData?.MagicPawn==f.Pawn && f.Need!=null && f.Pawn.needs?.TryGetNeed<Need_Mana>()==f.Need
            && f.Archive!=null && PawnCareerRepository.TryGet(f.Pawn)==f.Archive
            && PriestGameplay.Owner(f.Pawn).Owner==CareerOwner.Reforge;
        internal static void Exit(Frame frame,float factor,bool completed)
        {
            if(frame==null || !states.TryGetValue(frame.Comp,out var state))return;
            if(state.Active!=frame){frame.Poisoned=true;state.Current=null;return;}
            state.Active=frame.Parent;state.Current=null;
            if(frame.Parent!=null || !completed || !PriestCoreExecutionState.Finite(factor) || factor<=0f || !NativeCurrent(frame)
                || !ResourceDiscipline.TryGetRevision(frame.Pawn,out var revision) || revision==null)return;
            // Owner/revision checks above may retire a frame. Validate exact identities once more;
            // no caller callback runs between this final check and issuance.
            if(state.Active==null && !frame.Poisoned && frame.Game==Current.Game && frame.Comp.parent==frame.Pawn
                && frame.Comp.MagicData?.MagicPawn==frame.Pawn && frame.Pawn.needs?.TryGetNeed<Need_Mana>()==frame.Need
                && PawnCareerRepository.TryGet(frame.Pawn)==frame.Archive)state.Current=new Evidence(frame,revision,factor);
        }
        internal static bool TryCapture(Pawn pawn,out Evidence evidence)
        {
            evidence=null;var comp=pawn?.GetCompAbilityUserMagic();
            if(comp==null || PriestGameplay.Owner(pawn).Owner!=CareerOwner.Reforge)return false;
            try {comp.ResolveEnchantments();}
            catch {Forget(pawn);return false;}
            if(!states.TryGetValue(comp,out var state) || state.Current==null || !state.Current.Current())return false;
            evidence=state.Current;return true;
        }
        internal static void Forget(Pawn pawn)
        {
            var comp=pawn?.GetCompAbilityUserMagic();if(comp==null || !states.TryGetValue(comp,out var state))return;
            state.Current=null;for(var f=state.Active;f!=null;f=f.Parent)f.Poisoned=true;
        }
    }
}
#endif
