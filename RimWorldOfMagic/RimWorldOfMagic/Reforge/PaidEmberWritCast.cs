#if RW17
using System;
using Verse;
namespace TorannMagic.Reforge
{
    internal enum PaidEmberWritResult { Refused, Success, Faulted }
    internal static class PaidEmberWritCast
    {
        internal static PaidEmberWritResult TryExecute(Pawn pawn, long expectedSequence, Pawn[] targets,
            CareerRegistry registry, string processMode, CareerSelector[] selectors)
        {
            if (!PaidCastDispatch.TryEnter(pawn)) return PaidEmberWritResult.Refused;
            try
            {
                int tick = FirebreakProtection.Now;
                if (pawn.thingIDNumber <= 0 || pawn.Dead || pawn.Downed || !pawn.Spawned || pawn.Map == null
                    || tick < 0 || tick > int.MaxValue - 2400 || expectedSequence <= 0) return PaidEmberWritResult.Refused;
                var archive = PawnCareerRepository.TryGet(pawn);
                if (archive == null || archive.OriginalPawnId != pawn.GetUniqueLoadID()) return PaidEmberWritResult.Refused;
                var authority = CareerAuthority.Resolve(archive, registry, processMode, selectors);
                if (authority.Owner != CareerOwner.Reforge || authority.Reason != CareerAuthorityReason.Ready
                    || authority.FamilyId != "InnerFire" || archive.Ledger.ActiveFamilyId != "InnerFire") return PaidEmberWritResult.Refused;
                var build = archive.Ledger.GetFamily("InnerFire")?.Build;
                int rank = build?.Rank("ActiveB") ?? 0, doctrine = build?.Rank("DoctrineB") ?? 0;
                if (targets == null || System.Array.Exists(targets, t => !FireMageTargeting.Allows(pawn, t, 26f, false, true))) return PaidEmberWritResult.Refused;
                if (!archive.CanBeginEmberWrit(expectedSequence, tick)
                    || !EmberWrit.TryPrepare(pawn, rank, doctrine, targets, tick, out var plan)
                    || !NativeManaPayment.TryPrepareFor(pawn, ClosedCastPolicy.EmberWrit, out var payment)) return PaidEmberWritResult.Refused;
                var receipt = archive.BeginEmberWrit(expectedSequence, tick);
                try
                {
                    if (!payment.TryDebit()) { receipt.Finish(false, "NativeManaDebitMismatch"); return PaidEmberWritResult.Faulted; }
                    bool applied = EmberWrit.ApplyPrepared(plan);
                    receipt.Finish(applied, applied ? null : "PreparedEmberWritInvalidated");
                    return applied ? PaidEmberWritResult.Success : PaidEmberWritResult.Faulted;
                }
                catch (Exception exception)
                {
                    receipt.Finish(false, exception.ToString());
                    return PaidEmberWritResult.Faulted;
                }
            }
            finally { PaidCastDispatch.Exit(pawn); }
        }
    }
}
#endif
