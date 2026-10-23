#if RW17
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace TorannMagic.Reforge
{
    internal static class FireMageNpc
    {
        internal static bool EnemyOnly(Pawn p)
        {
            var a = PawnCareerRepository.TryGet(p);
            return FireMageGameplay.IsProductionBinding(a) && a.CareerOrigin != null
                && a.CareerOrigin.Matches(a) && !a.CareerOrigin.PlayerTransferAuthorized;
        }
        internal static bool HasReserve(Pawn p, float remaining, float nominal)
            => !EnemyOnly(p) || remaining >= .20f * nominal;
        internal static bool Eligible(Pawn p)
        {
            var a = PawnCareerRepository.TryGet(p);
            return p != null && EnemyOnly(p) && a.IsValid && a.NpcState?.Matches(p, a) == true
                && FireMageGameplay.Owner(p).Owner == CareerOwner.Reforge && PaidFireboltCast.CasterValid(p)
                && !p.InMentalState && !p.IsPrisoner && !p.IsSlave && !p.IsQuestLodger() && !p.IsQuestHelper()
                && p.Faction != null && p.Faction != Faction.OfPlayer && p.Faction.HostileTo(Faction.OfPlayer)
                && p.Map?.mapPawns != null && p.jobs != null && p.pather != null;
        }
        internal static bool TargetValid(Pawn p, Pawn target)
            => p != null && target != null && p.Position.DistanceToSquared(target.Position) <= 1600
                && SafeTarget(p, target) && PaidFireboltCast.TargetValid(p, target);
        internal static bool SafeTarget(Pawn p, Pawn target)
        {
            if (p?.Map == null || target == null || target == p || target.Dead || target.Downed || target.IsPrisoner || target.IsSlave
                || !target.Spawned || target.Map != p.Map || !target.HostileTo(p)
                || target.IsQuestLodger() || target.IsQuestHelper() || ((IAttackTarget)target).ThreatDisabled(p)
                || !AttackTargetFinder.IsAutoTargetable(target)) return false;
            // The native projectile can intercept non-target pawns: refuse an occupied friendly/neutral firing corridor.
            foreach (var cell in GenSight.PointsOnLineOfSight(p.Position, target.Position))
                foreach (var thing in cell.GetThingList(p.Map))
                    if (thing is Pawn other && other != p && other != target && !other.Dead && !other.HostileTo(p)) return false;
            return true;
        }
        internal static void Tick(Pawn p)
        {
            var a = PawnCareerRepository.TryGet(p);
            if (a?.NpcState == null || !EnemyOnly(p)) return;
            int now = FireboltHitDescriptor.Now;
            if (!a.NpcState.Matches(p, a) || !a.NpcState.DecisionDue(now)) return;
            if (!Eligible(p)) { a.NpcState.ClearTarget(); return; }
            if (a.FireboltPreparation?.Status == FireboltPreparationStatus.Preparing) return;
            var target = p.Map.mapPawns.AllPawnsSpawned.FirstOrDefault(q => q.GetUniqueLoadID() == a.NpcState.TargetId);
            if (!a.NpcState.Tracks(target, now) || !TargetValid(p, target))
            {
                a.NpcState.ClearTarget();
                target = p.Map.mapPawns.AllPawnsSpawned.Where(q => TargetValid(p, q))
                    .OrderBy(q => p.Position.DistanceToSquared(q.Position)).ThenBy(q => q.thingIDNumber).FirstOrDefault();
                if (target != null) a.NpcState.Acquire(target, now);
                return;
            }
            if (!a.NpcState.Ready(target, now) || !FireMageCommands.CanUse(p, "Core1", out _)) return;
            var mana = p.needs.TryGetNeed<Need_Mana>();
            if (mana == null || !HasReserve(p, mana.CurLevel - .15f * mana.MaxLevel, mana.MaxLevel)) return;
            // Actual native preparation, target checks, fixed cost and cooldown are shared with player casts.
            FireMageCommands.Execute(p, "Core1", target);
        }
        internal static bool CanTransfer(Pawn p)
        {
            var a = PawnCareerRepository.TryGet(p);
            return p != null && EnemyOnly(p) && a.IsValid && a.NpcState?.Matches(p, a) == true
                && FireMageGameplay.Owner(p).Owner == CareerOwner.Reforge && PaidFireboltCast.CasterValid(p)
                && p.IsColonistPlayerControlled && !p.IsPrisoner && !p.IsSlave && !p.IsQuestLodger() && !p.IsQuestHelper()
                && !p.InMentalState && !p.Drafted && a.FireboltPreparation?.Status != FireboltPreparationStatus.Preparing
                && a.FireballPreparation?.Status != FireballPreparationStatus.Preparing
                && (a.Crown == null || a.Crown.Terminal)
                && !GenHostility.AnyHostileActiveThreatToPlayer(p.Map, countDormantPawnsAsHostile: true, canBeFogged: true);
        }
        internal static bool Transfer(Pawn p)
        {
            if (!CanTransfer(p)) return false;
            var a = PawnCareerRepository.TryGet(p);
            if (!a.CareerOrigin.CommitPlayerTransfer(a)) return false;
            a.NpcState.ClearTarget();
            // Authorization changes; the earned ledger, actual mana and saved cooldowns do not.
            FireMageAppraisal.PermanentChanged(p); return true;
        }
    }
    [HarmonyPatch(typeof(CompAbilityUserMagic), nameof(CompAbilityUserMagic.CompTick))]
    internal static class FireMageNpcTickPatch
    {
        static void Postfix(CompAbilityUserMagic __instance) => FireMageNpc.Tick(__instance.Pawn);
    }
}
#endif
