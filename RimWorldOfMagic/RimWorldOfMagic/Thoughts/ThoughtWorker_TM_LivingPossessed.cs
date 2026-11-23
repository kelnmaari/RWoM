using Verse;
using RimWorld;

namespace TorannMagic.Thoughts
{
    public class ThoughtWorker_TM_LivingPossessed : ThoughtWorker
    {
        protected override ThoughtState CurrentStateInternal(Pawn p)
        {
            if (p.needs == null) return false;
            if (!p.RaceProps.Humanlike) return false;
            Need_Spirit nd = p.needs.TryGetNeed(TorannMagicDefOf.TM_SpiritND) as Need_Spirit;
            if(nd != null && !nd.wasDead)
            {
                return true;
            }
            return false;
        }
    }

    public class ThoughtWorker_TM_PossessionMood : ThoughtWorker
    {
        protected override ThoughtState CurrentStateInternal(Pawn p)
        {
            if (!p.RaceProps.Humanlike || p.Dead) return ThoughtState.Inactive;
            var possession = Compatibility.TM_SpiritCommands.Possession(p);
            if (possession == null) return ThoughtState.Inactive;
            var legacy = possession.SpiritPawn.health.hediffSet
                .GetFirstHediffOfDef(TorannMagicDefOf.TM_SpiritPossessorHD) as Hediff_Possessor;
            if (possession.ReanimatedHost || legacy?.wasDead == true)
                return ThoughtState.ActiveAtStage(4);
            int adaptationStage = possession.parent.ageTicks / (2 * GenDate.TicksPerDay);
            return ThoughtState.ActiveAtStage(System.Math.Clamp(adaptationStage, 0, 3));
        }
    }
}
