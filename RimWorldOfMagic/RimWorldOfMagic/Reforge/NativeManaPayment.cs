#if RW17
using Verse;
namespace TorannMagic.Reforge
{
    // Immediate native debit only. No balance mirror, escrow, gains, or refunds.
    internal sealed class NativeManaPayment
    {
        readonly Pawn pawn;
        readonly Need_Mana need;
        readonly CompAbilityUserMagic comp;
        readonly float before, after, nominal, storable;
        readonly ResourceDiscipline.Revision revision;
        readonly CrownState hold;
        readonly float held;
        readonly PawnCareerArchive priestArchive;
        readonly PriestCorePreparationState priestHold;readonly string priestAbility;
        bool used;
        NativeManaPayment(Pawn pawn, Need_Mana need, CompAbilityUserMagic comp, float before, float after, float nominal, float storable, ResourceDiscipline.Revision revision,CrownState hold,float held,PawnCareerArchive priestArchive=null,PriestCorePreparationState priestHold=null,string priestAbility=null)
        { this.pawn = pawn; this.need = need; this.comp = comp; this.before = before; this.after = after; this.nominal = nominal; this.storable = storable; this.revision=revision; this.hold=hold;this.held=held;this.priestArchive=priestArchive;this.priestHold=priestHold;this.priestAbility=priestAbility; }
        static bool Finite(float n) => !float.IsNaN(n) && !float.IsInfinity(n);
        internal static bool TryPrepare(Pawn pawn, out NativeManaPayment payment)
            => TryPrepareFor(pawn, ClosedCastPolicy.Firebreak, out payment);
        internal static bool TryPrepareFor(Pawn pawn, string ability, out NativeManaPayment payment)
        {
            payment = null;
            if (PriestCastPolicy.TryGet(ability,out float priestFraction,out _)) return TryPreparePriest(pawn,ability,priestFraction,out payment);
            if (!ClosedCastPolicy.TryGet(ability, out float fraction, out _)) return false;
            if (PriestClaim(pawn)) return false;
            var need = pawn?.needs?.TryGetNeed<Need_Mana>();
            var comp = pawn?.GetCompAbilityUserMagic();
            if (need == null || comp == null || comp.parent != pawn || !pawn.AllComps.Contains(comp) || pawn.ageTracker == null) return false;
            if (!ResourceDiscipline.PaymentReady(pawn,out var revision)) return false;
            if (!CrownCast.PaymentReady(pawn,need,out var hold,out float held)) return false;
            float nominal = need.MaxLevel, total = need.CurLevel, bound = 2f * comp.maxMP;
            float cost = fraction * nominal, after = total - cost;
            if (!Finite(nominal) || nominal <= 0 || !Finite(bound) || bound <= 0 || nominal > bound
                || !Finite(total) || total < 0 || total > bound || !Finite(cost) || cost <= 0 || total < cost
                || !Finite(after) || after < held || after >= total || !FireMageNpc.HasReserve(pawn,after,nominal)) return false;
            payment = new NativeManaPayment(pawn, need, comp, total, after, nominal, bound, revision,hold,held);
            return true;
        }
        static bool PriestClaim(Pawn pawn)
        {
            var a=PawnCareerRepository.TryGet(pawn);
            return a?.Binding?.FamilyId=="Priest" || PriestGameplay.BlocksClassic(pawn);
        }
        static bool PriestCurrent(Pawn pawn,PawnCareerArchive archive)
            => archive!=null && ReferenceEquals(PawnCareerRepository.TryGet(pawn),archive) && !archive.HasFireMagePayload
                && PriestGameplay.Owner(pawn).Owner==CareerOwner.Reforge;
        static bool TryPreparePriest(Pawn pawn,string ability,float fraction,out NativeManaPayment payment)
        {
            payment=null;var archive=PawnCareerRepository.TryGet(pawn);
            if(!PriestGameplay.IsProductionBinding(archive) || !PriestCurrent(pawn,archive))return false;
            var need=pawn?.needs?.TryGetNeed<Need_Mana>();var comp=pawn?.GetCompAbilityUserMagic();
            if(need==null || need.GetType()!=typeof(Need_Mana) || comp==null || comp.parent!=pawn || !pawn.AllComps.Contains(comp))return false;
            if(!ResourceDiscipline.TryGetRevision(pawn,out var revision) || revision==null)return false;
            if(!PriestVigilNative.PaymentReady(pawn,need,ability,out var reservation,out float reserved))return false;
            float nominal=need.MaxLevel,total=need.CurLevel,bound=2f*comp.maxMP,cost=fraction*nominal,after=total-cost;
            if(!Finite(nominal) || nominal<=0f || !Finite(bound) || bound<=0f || nominal>bound
                || !Finite(total) || total<0f || total>bound || !Finite(cost) || cost<=0f || total<cost
                || !Finite(after) || after<reserved || after>=total)return false;
            payment=new NativeManaPayment(pawn,need,comp,total,after,nominal,bound,revision,null,reserved,archive,reservation,ability);return true;
        }
        internal bool TryDebit()
        {
            if (used) return false;
            used = true;
            if(priestArchive!=null)
            {
                if(!PriestCurrent(pawn,priestArchive) || revision==null || !ResourceDiscipline.TryGetRevision(pawn,out var current)
                    || !ReferenceEquals(current,revision) || pawn.needs?.TryGetNeed<Need_Mana>()!=need || pawn.GetCompAbilityUserMagic()!=comp
                    || comp.parent!=pawn || !pawn.AllComps.Contains(comp) || need.CurLevel!=before || need.MaxLevel!=nominal
                    || 2f*comp.maxMP!=storable || !PriestVigilNative.PaymentCurrent(pawn,need,priestAbility,priestHold,held))return false;
                need.CurLevel=after;return need.CurLevel==after;
            }
            if(PriestClaim(pawn))return false;
            // Nothing supplied by a caller runs between this exact recheck and the setter.
            if (!ResourceDiscipline.Current(pawn,revision) || !CrownCast.PaymentCurrent(pawn,need,hold,held) || pawn.needs?.TryGetNeed<Need_Mana>() != need || pawn.GetCompAbilityUserMagic() != comp
                || comp.parent != pawn || !pawn.AllComps.Contains(comp) || need.CurLevel != before || need.MaxLevel != nominal
                || 2f * comp.maxMP != storable || !FireMageNpc.HasReserve(pawn,after,nominal)) return false;
            need.CurLevel = after;
            return need.CurLevel == after;
        }
    }
}
#endif
