#if RW17
using System;
using Verse;
namespace TorannMagic.Reforge
{
    internal enum PaidFirebreakResult { Refused, Success, Faulted }
    internal static class PaidFirebreakCast
    {
        // Process mode alone cannot authorize production: CareerAuthority also demands
        // the actual gameplay campaign, provider and current pawn identity.
        internal static PaidFirebreakResult TryExecute(Pawn pawn, long expectedSequence, IntVec3[] cells,
            CareerRegistry registry, string processMode, CareerSelector[] selectors)
        {
            if (!PaidCastDispatch.TryEnter(pawn)) return PaidFirebreakResult.Refused;
            try
            {
                int tick = FirebreakProtection.Now;
                if (pawn.thingIDNumber <= 0 || pawn.Dead || pawn.Downed || !pawn.Spawned || pawn.Map == null
                    || tick < 0 || tick > int.MaxValue - 1800 || expectedSequence <= 0) return PaidFirebreakResult.Refused;
                var archive = PawnCareerRepository.TryGet(pawn);
                if (archive == null || archive.OriginalPawnId != pawn.GetUniqueLoadID()) return PaidFirebreakResult.Refused;
                var authority = CareerAuthority.Resolve(archive, registry, processMode, selectors);
                if (authority.Owner != CareerOwner.Reforge || authority.Reason != CareerAuthorityReason.Ready
                    || authority.FamilyId != "InnerFire" || archive.Ledger.ActiveFamilyId != "InnerFire") return PaidFirebreakResult.Refused;
                var build = archive.Ledger.GetFamily("InnerFire")?.Build;
                int rank = build?.Rank("ActiveA") ?? 0, doctrine = build?.Rank("DoctrineA") ?? 0;
                if (cells == null || System.Array.Exists(cells, c => !FireMageTargeting.Allows(pawn, c, 24f, true, false))) return PaidFirebreakResult.Refused;
                if (!archive.CanBeginFirebreak(expectedSequence, tick)
                    || !FirebreakProtection.TryPrepare(pawn, rank, doctrine, cells, tick, out var plan)
                    || !NativeManaPayment.TryPrepare(pawn, out var payment)) return PaidFirebreakResult.Refused;
                var assessmentTicket = FireMageAssessment.Capture(pawn);
                var receipt = archive.BeginFirebreak(expectedSequence, tick);
                try
                {
                    if (!payment.TryDebit()) { receipt.Finish(false, "NativeManaDebitMismatch"); return PaidFirebreakResult.Faulted; }
                    bool applied = FirebreakProtection.ApplyPrepared(plan);
                    receipt.Finish(applied, applied ? null : "PreparedFirebreakInvalidated");
                    if (applied) FireMageAssessment.FirebreakCommitted(assessmentTicket, receipt, plan);
                    return applied ? PaidFirebreakResult.Success : PaidFirebreakResult.Faulted;
                }
                catch (Exception exception)
                {
                    // Native teardown may already have changed the world. Retain payment and cooldown.
                    receipt.Finish(false, exception.ToString());
                    return PaidFirebreakResult.Faulted;
                }
            }
            finally { PaidCastDispatch.Exit(pawn); }
        }
    }
}
#endif
