#if RW17
using System;
using Verse;
namespace TorannMagic.Reforge
{
    // Views and closed typed checks on the existing transient launch plans.
    internal interface IPaidProjectileLaunch<TProjectile> where TProjectile : Projectile
    {
        ThingDef Def { get; }
        IntVec3 Source { get; }
        Map Map { get; }
        LocalTargetInfo Target { get; }
        string CreationFailure { get; }
        string BoundaryName { get; }
        bool CreationMatches(TProjectile candidate);
        void BeginPaidDispatch(TProjectile candidate);
        void RecordCandidate(TProjectile candidate);
        bool Matches(TProjectile candidate, bool launched);
        bool TryStampAndMatch(TProjectile candidate);
    }
    internal static class PaidProjectileDispatch
    {
        // The caller retains its original pawn capture and owns terminal success/cleanup.
        internal static void Dispatch<TProjectile>(IPaidProjectileLaunch<TProjectile> plan,
            NativeManaPayment payment, Pawn pawn, ref TProjectile candidate) where TProjectile : Projectile
        {
            if (!payment.TryDebit()) throw new InvalidOperationException("NativeManaDebitMismatch");
            candidate = ThingMaker.MakeThing(plan.Def) as TProjectile;
            if (!plan.CreationMatches(candidate)) throw new InvalidOperationException(plan.CreationFailure);
            plan.BeginPaidDispatch(candidate);
            plan.RecordCandidate(candidate);
            var spawned = GenSpawn.Spawn(candidate, plan.Source, plan.Map);
            if (spawned != candidate || !plan.Matches(candidate, false)) throw new InvalidOperationException(plan.BoundaryName + " spawn context changed");
            candidate.Launch(pawn, plan.Source.ToVector3Shifted(), plan.Target, plan.Target,
                ProjectileHitFlags.IntendedTarget | ProjectileHitFlags.NonTargetPawns | ProjectileHitFlags.NonTargetWorld, false, null, null);
            if (!plan.Matches(candidate, true)) throw new InvalidOperationException(plan.BoundaryName + " launch context changed");
            if (!plan.TryStampAndMatch(candidate)) throw new InvalidOperationException(plan.BoundaryName + " stamp failed");
        }
    }
}
#endif
