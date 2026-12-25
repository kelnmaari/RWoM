using RimWorld;
using System;
using Verse;
using AbilityUser;
using UnityEngine;
using System.Collections.Generic;
using System.Linq;

namespace TorannMagic
{
    class Verb_Legion : Verb_UseAbility
    {
        private bool validTarg = false;

        public override bool CanHitTargetFrom(IntVec3 root, LocalTargetInfo targ)
        {
            if (targ.IsValid && targ.CenterVector3.InBoundsWithNullCheck(base.CasterPawn.Map) && !targ.Cell.Fogged(base.CasterPawn.Map))
            {
                if ((root - targ.Cell).LengthHorizontal < this.verbProps.range)
                {
                    if (targ.Thing is Pawn targetPawn && targetPawn.RaceProps.Humanlike)
                    {
                        validTarg = this.TryFindShootLineFromTo(root, targ, out _);
                    }
                    else
                    {
                        validTarg = false;
                    }
                }
                else
                {
                    validTarg = false;
                }
            }
            else
            {
                validTarg = false;
            }
            return validTarg;
        }

        private static void ApplyLegionAbility(Pawn caster, CompAbilityUserMight mightComp, TMAbilityDef tempAbility, Action applyLevel)
        {
            if (tempAbility == null || caster == null || mightComp == null) return;
            applyLevel?.Invoke();

            if (mightComp.mimicAbility != null)
            {
                TMAbilityDef oldMimic = mightComp.mimicAbility;
                if (oldMimic.staminaCost > 0)
                {
                    MightPower mp = mightComp.MightData.AllMightPowers.FirstOrDefault(x => x.abilityDef == oldMimic);
                    if (mp != null) mp.autocast = false;
                }
                mightComp.RemovePawnAbility(oldMimic);
                bool nativelyKnown = mightComp.MightData.AllMightPowers.Any(p => p?.learned == true && p.TMabilityDefs.Contains(oldMimic));
                if (!nativelyKnown)
                {
                    AbilityKnowledgeComp.FromPawn(caster)?.Remove(SpellIds.Of(oldMimic));
                }
            }
            mightComp.mimicAbility = tempAbility;
            TM_ClassState.AddRuntimeAbility(mightComp, tempAbility);
            ClassProgression.WandererLessons.RestoreMartialResource(mightComp, tempAbility);
            GrimoireKnowledge.SyncEntry(caster, tempAbility, 0, true);
            VanillaBridgeSync.Sync(caster);
        }

        protected override bool TryCastShot()
        {
            bool result = false;

            if (this.currentTarget != null && base.CasterPawn != null && this.currentTarget.Thing is Pawn targetPawn && targetPawn.RaceProps.Humanlike)
            {
                CompAbilityUserMight mightPawn = targetPawn.GetCompAbilityUserMight();
                CompAbilityUserMight mightComp = this.CasterPawn.GetCompAbilityUserMight();

                if (mightPawn != null && mightPawn.IsMightUser)
                {
                    TraitDef casterTrait = TM_Calc.GetMightTrait(this.CasterPawn);
                    bool sameClassicClass = casterTrait != null && targetPawn.story?.traits?.HasTrait(casterTrait) == true;
                    bool targetOnlyBetaWanderer = ClassProgression.ClassIdentity.TryGetState(this.CasterPawn, out _)
                        && ClassProgression.ClassIdentity.TryGetState(targetPawn, out var targetState)
                        && targetState.Disciplines.Count == 1
                        && targetState.Disciplines[0]?.ClassId == "rwom.wanderer";
                    if (!sameClassicClass && !targetOnlyBetaWanderer)
                    {
                        var candidates = TM_Calc.GetCopiedMightCandidates(targetPawn, base.CasterPawn);
                        if (candidates.Count > 1 && base.CasterPawn.IsColonistPlayerControlled && Find.WindowStack != null
                            && AutoCast.AutoCastContext.IsPlayerOrderedAbilityCast(base.CasterPawn.CurJob, this))
                        {
                            var caster = base.CasterPawn;
                            var opts = new List<FloatMenuOption>(candidates.Count);
                            for (int i = 0; i < candidates.Count; i++)
                            {
                                var c = candidates[i];
                                opts.Add(new FloatMenuOption(c.Ability.LabelCap, () => ApplyLegionAbility(caster, mightComp, c.Ability, c.ApplyLevel)));
                            }
                            Find.WindowStack.Add(new FloatMenu(opts));
                            result = true;
                        }
                        else if (candidates.Count > 0)
                        {
                            var chosen = candidates.RandomElement();
                            ApplyLegionAbility(base.CasterPawn, mightComp, chosen.Ability, chosen.ApplyLevel);
                            result = true;
                        }
                        else
                        {
                            Messages.Message("TM_MimicFailed".Translate(this.CasterPawn.LabelShort), MessageTypeDefOf.RejectInput);
                        }
                    }
                    else
                    {
                        Messages.Message("TM_MimicFailed".Translate(this.CasterPawn.LabelShort), MessageTypeDefOf.RejectInput);
                    }
                }
                else
                {
                    Messages.Message("TM_MimicFailed".Translate(this.CasterPawn.LabelShort), MessageTypeDefOf.RejectInput);
                }
            }
            else
            {
                Log.Warning("failed to TryCastShot");
            }
            this.burstShotsLeft = 0;
            return result;
        }
    }
}
