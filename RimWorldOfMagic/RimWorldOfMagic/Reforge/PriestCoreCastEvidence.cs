#if RW17
using Verse;
namespace TorannMagic.Reforge
{
    internal sealed class PriestCoreCastEvidence
    {
        readonly Pawn pawn;readonly PawnCareerArchive archive;readonly Game game;
        PriestCoreCastEvidence(Pawn pawn,PawnCareerArchive archive){this.pawn=pawn;this.archive=archive;game=Current.Game;}
        internal static PriestCoreCastEvidence Capture(Pawn pawn,PriestCoreKind kind)
        {
            var a=PawnCareerRepository.TryGet(pawn);var e=new PriestCoreCastEvidence(pawn,a);
            return e.Resolve(pawn,a,kind,out _,out _)?e:null;
        }
        internal static PriestCoreCastEvidence CaptureCast(Pawn pawn,PriestCastKind kind)
        {
            var a=PawnCareerRepository.TryGet(pawn);var e=new PriestCoreCastEvidence(pawn,a);
            return e.ResolveCast(pawn,a,kind,out _,out _,out _)?e:null;
        }
        internal bool ResolveCast(Pawn actor,PawnCareerArchive a,PriestCastKind kind,out int rank,out int hands,out int doctrine)
        {
            rank=hands=doctrine=0;
            if(PriestOwnedCastPolicy.TryCore(kind,out var core))return Resolve(actor,a,core,out rank,out hands);
            if(kind!=PriestCastKind.Triage && kind!=PriestCastKind.Ward && kind!=PriestCastKind.Vigil || actor==null || actor!=pawn || a==null || a!=archive
                || game==null || game!=Current.Game || PawnCareerRepository.TryGet(actor)!=a || !a.IsValid
                || PriestGameplay.Owner(actor).Owner!=CareerOwner.Reforge || a.Ledger.ActiveFamilyId!="Priest")return false;
            var family=a.Ledger.GetFamily("Priest");if(family?.Build==null)return false;
            if(kind==PriestCastKind.Vigil){rank=family.Build.Rank("Ultimate");return rank==1;}
            rank=family.Build.Rank(kind==PriestCastKind.Triage?"ActiveA":"ActiveB");
            doctrine=family.Build.Rank(kind==PriestCastKind.Triage?"DoctrineA":"DoctrineB");
            return rank>=1 && rank<=3 && doctrine>=0 && doctrine<=3;
        }
        internal bool Resolve(Pawn actor,PawnCareerArchive a,PriestCoreKind kind,out int core,out int hands)
        {
            core=hands=0;
            if(actor==null || actor!=pawn || a==null || a!=archive || game==null || game!=Current.Game
                || PawnCareerRepository.TryGet(actor)!=a || !a.IsValid || !PriestCoreExecutionState.KindValid(kind))return false;
            var owner=PriestGameplay.Owner(actor);var family=a.Ledger.GetFamily("Priest");
            string line=kind==PriestCoreKind.AdvancedHeal?"Core1":kind==PriestCoreKind.HealingCircle?"Core2":"Core3";
            if(owner.Owner!=CareerOwner.Reforge || owner.FamilyId!="Priest" || a.Ledger.ActiveFamilyId!="Priest"
                || family?.Build==null || !family.HasCoreAccess(line))return false;
            core=family.Build.Rank(line);hands=family.Build.Rank("Passive1");
            return core>=0 && core<=3 && hands>=0 && hands<=5;
        }
    }
}
#endif
