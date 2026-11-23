using System.Collections.Generic;
using System.Linq;
using AbilityUser;
using TorannMagic.ClassProgression;
using Verse;

namespace TorannMagic.GrimoireEditing
{
    internal static class GrimoireSustainedEffects
    {
        private static HediffDef SustainedEffect(AbilityDef definition)
        {
            var ability=definition as TMAbilityDef;
            return ability?.MainVerb?.AbilityTargetCategory==AbilityTargetCategory.TargetSelf
                && (ability.upkeepEnergyCost>0f||ability.upkeepRegenCost>0f) ? ability.abilityHediff : null;
        }

        // Run only after the reversible skill writes and runtime refresh succeed.
        // Health removal callbacks are commit effects, not part of that rollback.
        internal static void Forget(Pawn owner,IEnumerable<AbilityDef> family)
        {
            var effects=new HashSet<HediffDef>(family.Select(SustainedEffect).Where(d=>d!=null));
            if(effects.Count==0)return;
            var magic=owner.GetCompAbilityUserMagic()?.ExistingMagicData;
            var might=owner.GetCompAbilityUserMight()?.ExistingMightData;
            var retained=GrimoireEditorSummary.ExistingPowers<MagicPower>(magic).Where(p=>p.learned).SelectMany(p=>p.TMabilityDefs)
                .Concat(GrimoireEditorSummary.ExistingPowers<MightPower>(might).Where(p=>p.learned).SelectMany(p=>p.TMabilityDefs));
            effects.ExceptWith(retained.Select(SustainedEffect).Where(d=>d!=null));
            RemoveOwned(owner,owner,effects);
            if(SpiritRebirthState.TryGet(owner,out var state)&&state.Host!=null&&state.Host!=owner)
                RemoveOwned(owner,state.Host,effects);
        }

        private static void RemoveOwned(Pawn owner,Pawn body,HashSet<HediffDef> effects)
        {
            if(body?.health?.hediffSet==null)return;
            foreach(var effect in body.health.hediffSet.hediffs.Where(h=>effects.Contains(h.def)).ToList())
            {
                var prediction=effect.TryGetComp<HediffComp_Prediction>();
                var stance=effect.TryGetComp<HediffComp_HostedStance>();
                var aspect=effect.TryGetComp<HediffComp_EnchanterAspect>();
                bool owned=body==owner;
                if(prediction?.projectedOwner!=null)owned=prediction.projectedOwner==owner&&prediction.Owner==owner;
                if(stance?.Projected==true)owned=stance.From(owner,body);
                if(aspect?.projectedOwner!=null)owned=HediffComp_EnchanterAspect.Owner(effect)==owner;
                if(owned)body.health.RemoveHediff(effect);
            }
        }
    }
}
