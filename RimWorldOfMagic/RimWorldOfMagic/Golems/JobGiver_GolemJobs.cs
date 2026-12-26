using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using RimWorld;
using Verse;
using Verse.AI;
using Verse.AI.Group;
using UnityEngine;
using TorannMagic.TMDefs;

namespace TorannMagic.Golems
{
    // Runs golem ability work (mining laser, cleavers) ahead of ordinary golem work. Each ability is done through its
    // WorkGiver_GolemAbility, so it only runs while the golem's own work setting has its work type (Mining, Growing, PlantCutting) on,
    // and is ordered by that work priority.
    public class JobGiver_GolemJobs : ThinkNode_JobGiver
    {
        public override float GetPriority(Pawn pawn)
        {
            if (pawn is not TMPawnGolem || pawn.needs == null)
            {
                return 0f;
            }
            List<WorkGiver_GolemAbility> givers = GolemAbilityWork.Givers;
            for (int i = 0; i < givers.Count; i++)
            {
                if (!givers[i].ShouldSkip(pawn))
                {
                    return 4f;
                }
            }
            return 0f;
        }

        protected override Job TryGiveJob(Pawn pawn)
        {
            CompGolem Golem = pawn.TryGetComp<CompGolem>();
            Need_GolemEnergy energy = pawn.needs?.TryGetNeed(TorannMagicDefOf.TM_GolemEnergy) as Need_GolemEnergy;
            if (energy == null || Golem == null || Golem.shouldDespawn)
            {
                return null;
            }
            if (pawn.Downed || pawn.Map == null)
            {
                return null;
            }
            TM_GolemDef golemDef = Golem.Golem?.golemDef ?? (pawn as TMPawnGolem)?.GolemDef;
            List<WorkGiver_GolemAbility> givers = GolemAbilityWork.Givers;
            WorkGiver_GolemAbility bestGiver = null;
            Thing bestThing = null;
            int bestPriority = int.MaxValue;
            float bestDist = float.MaxValue;
            // Every usable ability is considered (not only the first one); lower work priority wins, then the closest target
            for (int i = 0; i < givers.Count; i++)
            {
                WorkGiver_GolemAbility giver = givers[i];
                TM_GolemUpgrade gu = GolemAbilityWork.UsableUpgrade(pawn, giver.def.workType, giver.AbilityJobDef);
                if (gu == null)
                {
                    continue;
                }
                int priority = GolemAbilityWork.WorkPriority(pawn, golemDef, giver.def.workType, gu.golemUpgradeDef);
                if (priority > bestPriority)
                {
                    continue;
                }
                IEnumerable<Thing> workThings = giver.PotentialWorkThingsGlobal(pawn);
                if (workThings == null || (workThings is ICollection<Thing> col && col.Count == 0))
                {
                    continue;
                }
                Thing jobThing = GenClosest.ClosestThing_Global_Reachable(pawn.Position, pawn.Map, workThings, PathEndMode.ClosestTouch, TraverseParms.For(pawn), 9999f, t => giver.HasJobOnThing(pawn, t));
                if (jobThing == null)
                {
                    continue;
                }
                float dist = (jobThing.Position - pawn.Position).LengthHorizontalSquared;
                if (priority < bestPriority || dist < bestDist)
                {
                    bestGiver = giver;
                    bestThing = jobThing;
                    bestPriority = priority;
                    bestDist = dist;
                }
            }
            return bestGiver?.JobOnThing(pawn, bestThing);
        }
    } 
}
