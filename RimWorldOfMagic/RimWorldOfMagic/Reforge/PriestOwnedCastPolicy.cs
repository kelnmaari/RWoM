#if RW17
namespace TorannMagic.Reforge
{
    internal enum PriestCastKind { AdvancedHeal=0,HealingCircle=1,Purify=2,Triage=3,Ward=4,Vigil=5 }
    // Closed ordinary metadata; effect potency still belongs to the existing kernels.
    internal sealed class PriestOwnedCastPolicy
    {
        internal PriestCastKind Kind { get; }
        internal string AbilityId { get; }
        internal int PreparationTicks { get; }
        internal int CooldownTicks { get; }
        internal float ManaFraction { get; }
        internal bool RequiresNativePotency => (int)Kind<=2;
        PriestOwnedCastPolicy(PriestCastKind kind,string id,int preparation,int cooldown,float fraction)
        {Kind=kind;AbilityId=id;PreparationTicks=preparation;CooldownTicks=cooldown;ManaFraction=fraction;}
        internal static bool TryCore(PriestCastKind kind,out PriestCoreKind core)
        {core=(PriestCoreKind)(int)kind;return PriestCoreExecutionState.KindValid(core);}
        internal static bool TryGet(PriestCastKind kind,out PriestOwnedCastPolicy policy)
        {
            policy=null;
            if(TryCore(kind,out var core))
            {
                var p=PriestCoreExecutionState.Neutral(core);
                policy=new PriestOwnedCastPolicy(kind,core==PriestCoreKind.AdvancedHeal?PriestCastPolicy.AdvancedHeal:core==PriestCoreKind.HealingCircle?PriestCastPolicy.HealingCircle:PriestCastPolicy.Purify,p.PreparationTicks,p.CooldownTicks,p.ManaFraction);
            }
            else if(kind==PriestCastKind.Triage)policy=new PriestOwnedCastPolicy(kind,PriestCastPolicy.Triage,60,1800,.20f);
            else if(kind==PriestCastKind.Ward)policy=new PriestOwnedCastPolicy(kind,PriestCastPolicy.Ward,90,2700,.25f);
            else if(kind==PriestCastKind.Vigil)policy=new PriestOwnedCastPolicy(kind,PriestCastPolicy.Vigil,300,120000,.60f);
            return policy!=null;
        }
    }
    // Runtime handle only: no second serialized receipt store or allocator.
    internal sealed class PriestCastReceipt
    {
        internal readonly PriestCoreReceipt Core;
        internal readonly PriestDefensiveReceipt Defense;
        internal readonly PriestVigilReceipt Vigil;
        internal PriestCastReceipt(PriestCoreReceipt core){Core=core;}
        internal PriestCastReceipt(PriestDefensiveReceipt defense){Defense=defense;}
        internal PriestCastReceipt(PriestVigilReceipt vigil){Vigil=vigil;}
        internal PriestCastKind Kind=>Core!=null?(PriestCastKind)(int)Core.Kind:Defense?.Kind??Vigil.Kind;
        internal PriestCoreReceiptStatus Status=>Core?.Status??Defense?.Status??Vigil.Status;
        internal long Sequence=>Core?.Sequence??Defense?.Sequence??Vigil.Sequence;
        internal long EffectIdentity=>Core?.EffectIdentity??Defense?.EffectIdentity??Vigil.EffectIdentity;
        internal int CooldownUntil=>Core?.CooldownUntil??Defense?.CooldownUntil??Vigil.CooldownUntil;
        internal int CommitTick=>Core?.CommitTick??Defense?.CommitTick??Vigil.CommitTick;
        internal int Rank=>Core?.Rank??Defense?.Rank??Vigil.Rank;
        internal int DoctrineRank=>Defense?.DoctrineRank??0;
        internal bool PaidConfirmed=>Core?.PaidConfirmed??Defense?.PaidConfirmed??Vigil.PaidConfirmed;
        internal bool Terminal=>Core?.Terminal??Defense?.Terminal??Vigil.Terminal;
        internal bool Valid=>Core?.Valid??Defense?.Valid??Vigil.Valid;
        internal string PawnId=>Core?.PawnId??Defense?.PawnId??Vigil.PawnId;
        internal Verse.Pawn Caster=>Core!=null?Core.Caster:Defense!=null?Defense.Caster:Vigil.Caster;
        internal Verse.Map Map=>Core!=null?Core.Map:Defense!=null?Defense.Map:Vigil.Map;
        internal bool Same(PriestCastReceipt other)=>other!=null && Core==other.Core && Defense==other.Defense && Vigil==other.Vigil;
        internal bool MatchesPreparation(PriestCorePreparationState p)=>Core!=null?Core.MatchesPreparation(p):Defense!=null?Defense.MatchesPreparation(p):Vigil.MatchesPreparation(p);
    }
}
#endif
