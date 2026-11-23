using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace TorannMagic.Factions
{
    public sealed class RaidStrategyWorker_MageHunterRaid : RaidStrategyWorker_ImmediateAttack
    {
        internal const string Strategy = "TM_MageHunterCapture";
        internal const string Tracker = "TM_MageHunterTracker";

        internal static Pawn SelectQuarry(Map map) => map?.mapPawns.FreeColonistsSpawned
            .Where(pawn => !pawn.Dead && !pawn.IsPrisoner && !pawn.IsSlave && !pawn.IsSubhuman && TM_Calc.IsMagicUser(pawn))
            .OrderByDescending(pawn => pawn.GetCompAbilityUserMagic()?.ExistingMagicData?.MagicUserLevel ?? 0)
            .ThenBy(pawn => pawn.thingIDNumber)
            .FirstOrDefault();

        public override bool CanUseWith(IncidentParms parms, PawnGroupKindDef groupKind)
            => parms?.faction?.def?.defName == ReclaimedFactions.Hunters
                && parms.faction.HostileTo(Faction.OfPlayer) && parms.canKidnap && parms.attackTargets.NullOrEmpty()
                && (parms.raidArrivalMode == null || parms.raidArrivalMode.defName == "EdgeWalkIn")
                && parms.target is Map map && map.IsPlayerHome && SelectQuarry(map) != null
                && base.CanUseWith(parms, groupKind);

        public override bool CanUsePawnGenOption(float pointsTotal, PawnGenOption option,
            List<PawnGenOptionWithXenotype> chosenGroups, Faction faction = null)
            => (chosenGroups.NullOrEmpty() ? option.kind.defName == Tracker : true)
                && base.CanUsePawnGenOption(pointsTotal, option, chosenGroups, faction);

        protected override LordJob MakeLordJob(IncidentParms parms, Map map, List<Pawn> pawns, int raidSeed)
        {
            var quarry = SelectQuarry(map);
            bool capture = parms.canKidnap && quarry != null && pawns.Any(pawn => pawn.kindDef.defName == Tracker);
            return new LordJob_MageHunterRaid(parms.faction, quarry, capture, parms.canTimeoutOrFlee);
        }
    }

    public sealed class LordJob_MageHunterRaid : LordJob_AssaultColony
    {
        private Pawn quarry;
        private bool suppressorDeployed;
        public Pawn Quarry => quarry;

        public LordJob_MageHunterRaid() { }
        public LordJob_MageHunterRaid(Faction faction, Pawn quarry, bool capture, bool canTimeoutOrFlee)
            : base(faction, canKidnap: capture, canTimeoutOrFlee: canTimeoutOrFlee, canSteal: false)
        {
            this.quarry = quarry;
        }

        public override void LordJobTick()
        {
            base.LordJobTick();
            if (suppressorDeployed || quarry?.Spawned != true || quarry.Map != lord.Map
                || Find.TickManager.TicksGame % 60 != 0) return;
            var specialist = lord.ownedPawns.FirstOrDefault(pawn => pawn.kindDef.defName == MageHunterSuppression.Operator
                && pawn.Spawned && !pawn.Downed && !pawn.InMentalState && pawn.Position.InHorDistOf(quarry.Position, 11f));
            if (specialist != null) suppressorDeployed = MageHunterSuppression.Deploy(specialist);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_References.Look(ref quarry, "mageHunterQuarry");
            Scribe_Values.Look(ref suppressorDeployed, "mageHunterSuppressorDeployed");
        }
    }

    [HarmonyPatch(typeof(IncidentWorker_RaidEnemy), "GetLetterText")]
    internal static class MageHunterRaidLetter
    {
        static void Postfix(IncidentParms parms, ref string __result)
        {
            if (parms.raidStrategy?.defName != RaidStrategyWorker_MageHunterRaid.Strategy ||
                RaidStrategyWorker_MageHunterRaid.SelectQuarry(parms.target as Map) is not Pawn quarry) return;
            __result += "\n\n" + "TM_MageHunterQuarry".Translate(quarry.Named("PAWN")).Resolve();
        }
    }

    [HarmonyPatch(typeof(KidnapAIUtility), nameof(KidnapAIUtility.TryFindGoodKidnapVictim))]
    internal static class MageHunterKidnapTarget
    {
        static bool Prefix(Pawn kidnapper, float maxDist, ref Pawn victim, List<Thing> disallowed, ref bool __result)
        {
            if (kidnapper.GetLord()?.LordJob is not LordJob_MageHunterRaid hunt) return true;

            var target = hunt.Quarry;
            var map = kidnapper.Map;
            __result = kidnapper.kindDef.defName == RaidStrategyWorker_MageHunterRaid.Tracker
                && target?.Spawned == true && target.Map == map && !target.Dead && target.Downed
                && target.Faction == Faction.OfPlayer && target.RaceProps.Humanlike && !target.IsSubhuman
                && target.Faction.HostileTo(kidnapper.Faction) && disallowed?.Contains(target) != true
                && (target.Position - kidnapper.Position).LengthHorizontalSquared <= maxDist * maxDist
                && kidnapper.health.capacities.CapableOf(PawnCapacityDefOf.Manipulation) && kidnapper.CanReserve(target)
                && map.reachability.CanReachMapEdge(kidnapper.Position, TraverseParms.For(kidnapper, Danger.Some))
                && map.reachability.CanReach(kidnapper.Position, target, PathEndMode.OnCell,
                    TraverseParms.For(TraverseMode.NoPassClosedDoors, Danger.Some));
            victim = __result ? target : null;
            return false;
        }
    }

    [HarmonyPatch(typeof(JobGiver_AIFightEnemy), "FindAttackTargetIfPossible")]
    internal static class MageHunterPursuit
    {
        static void Postfix(Pawn pawn, ref Thing __result)
        {
            if (pawn.kindDef?.defName != RaidStrategyWorker_MageHunterRaid.Tracker
                || pawn.GetLord()?.LordJob is not LordJob_MageHunterRaid hunt
                || hunt.Quarry is not Pawn target || !target.Spawned || target.Dead || target.Downed
                || target.Map != pawn.Map || !target.HostileTo(pawn)
                || !pawn.Position.InHorDistOf(target.Position, 40f) || pawn.TryGetAttackVerb(target) == null
                || !GenSight.LineOfSight(pawn.Position, target.Position, pawn.Map)
                || !pawn.CanReach(target, PathEndMode.Touch, Danger.Some)) return;
            __result = target;
        }
    }
}
