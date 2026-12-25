using RimWorld;
using System;
using Verse;
using AbilityUser;
using UnityEngine;
using System.Collections.Generic;
using System.Linq;

namespace TorannMagic
{
    class Verb_Mimic : Verb_UseAbility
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

        private static void ApplyMimicAbility(Pawn caster, CompAbilityUserMagic magicComp, CompAbilityUserMight mightComp, TMAbilityDef tempAbility, Action applyLevel, bool clearMagicSlot)
        {
            if (tempAbility == null || caster == null || mightComp == null) return;
            applyLevel?.Invoke();

            if (mightComp.mimicAbility != null)
            {
                if (mightComp.mimicAbility.manaCost > 0 && magicComp?.MagicData != null)
                {
                    MagicPower mp = magicComp.MagicData.AllMagicPowers.FirstOrDefault(x => x.abilityDef == mightComp.mimicAbility);
                    if (mp != null) mp.autocast = false;
                }
                else if (mightComp.mimicAbility.staminaCost > 0 && mightComp.MightData != null)
                {
                    MightPower mp = mightComp.MightData.AllMightPowers.FirstOrDefault(x => x.abilityDef == mightComp.mimicAbility);
                    if (mp != null) mp.autocast = false;
                }
                mightComp.RemovePawnAbility(mightComp.mimicAbility);
            }
            if (clearMagicSlot && magicComp?.mimicAbility != null)
            {
                magicComp.RemovePawnAbility(magicComp.mimicAbility);
            }
            TM_Action.ClearSustainedMagicHediffs(magicComp);
            mightComp.mimicAbility = tempAbility;
            mightComp.AddPawnAbility(tempAbility);
        }

        protected override bool TryCastShot()
        {
            if (ClassProgression.FacelessMartialPath.Path(CasterPawn) != null)
            {
                burstShotsLeft = 0;
                return CanHitTargetFrom(CasterPawn.Position, currentTarget) && ClassProgression.FacelessImitation.Learn(CasterPawn, currentTarget.Pawn);
            }
            bool result = false;

            if (this.currentTarget != null && base.CasterPawn != null && this.currentTarget.Thing is Pawn targetPawn && targetPawn.RaceProps.Humanlike)
            {
                CompAbilityUserMagic magicPawn = targetPawn.GetCompAbilityUserMagic();
                CompAbilityUserMight mightPawn = targetPawn.GetCompAbilityUserMight();
                bool copyMagic = magicPawn != null && magicPawn.IsMagicUser;
                bool copyMight = mightPawn != null && mightPawn.IsMightUser;

                CompAbilityUserMight mightComp = this.CasterPawn.GetCompAbilityUserMight();
                CompAbilityUserMagic magicComp = this.CasterPawn.GetCompAbilityUserMagic();

                bool isPlayerChoice = base.CasterPawn.IsColonistPlayerControlled && Find.WindowStack != null
                    && AutoCast.AutoCastContext.IsPlayerOrderedAbilityCast(base.CasterPawn.CurJob, this);

                if (isPlayerChoice && (copyMagic || copyMight))
                {
                    var choices = new List<(TM_Calc.MimicCandidate cand, bool isMight)>();
                    bool showedBloodError = false;
                    if (copyMagic)
                    {
                        if (ClassProgression.ClassIdentity.IsBloodMage(targetPawn))
                        {
                            Messages.Message("TM_CannotMimicBloodMage".Translate(), MessageTypeDefOf.RejectInput);
                            showedBloodError = true;
                        }
                        else
                        {
                            var mc = TM_Calc.GetCopiedMagicCandidates(targetPawn, base.CasterPawn);
                            for (int i = 0; i < mc.Count; i++) choices.Add((mc[i], false));
                        }
                    }
                    if (copyMight)
                    {
                        var fc = TM_Calc.GetCopiedMightCandidates(targetPawn, base.CasterPawn);
                        for (int i = 0; i < fc.Count; i++) choices.Add((fc[i], true));
                    }

                    if (choices.Count > 1)
                    {
                        var caster = base.CasterPawn;
                        var opts = new List<FloatMenuOption>(choices.Count);
                        for (int i = 0; i < choices.Count; i++)
                        {
                            var ch = choices[i];
                            opts.Add(new FloatMenuOption(ch.cand.Ability.LabelCap, () =>
                                ApplyMimicAbility(caster, magicComp, mightComp, ch.cand.Ability, ch.cand.ApplyLevel, ch.isMight)));
                        }
                        Find.WindowStack.Add(new FloatMenu(opts));
                        this.burstShotsLeft = 0;
                        return true;
                    }
                    if (choices.Count == 1)
                    {
                        var ch = choices[0];
                        ApplyMimicAbility(base.CasterPawn, magicComp, mightComp, ch.cand.Ability, ch.cand.ApplyLevel, ch.isMight);
                        this.burstShotsLeft = 0;
                        return true;
                    }
                    if (!showedBloodError)
                    {
                        Messages.Message("TM_MimicFailed".Translate(this.CasterPawn.LabelShort), MessageTypeDefOf.RejectInput);
                    }
                    this.burstShotsLeft = 0;
                    return false;
                }

                // AI / non-interactive fallback: exact original random selection behavior.
                if (copyMight && copyMagic && Rand.Chance(.5f)) copyMagic = false;

                if (copyMagic)
                {
                    TMAbilityDef tempAbility = TM_Calc.GetCopiedMagicAbility(targetPawn, base.CasterPawn);
                    if (tempAbility != null)
                    {
                        ApplyMimicAbility(base.CasterPawn, magicComp, mightComp, tempAbility, null, false);
                    }
                    else
                    {
                        Messages.Message("TM_MimicFailed".Translate(this.CasterPawn.LabelShort), MessageTypeDefOf.RejectInput);
                    }
                }
                else if (copyMight)
                {
                    TMAbilityDef tempAbility = TM_Calc.GetCopiedMightAbility(targetPawn, base.CasterPawn);
                    if (tempAbility != null)
                    {
                        ApplyMimicAbility(base.CasterPawn, magicComp, mightComp, tempAbility, null, true);
                    }
                    else
                    {
                        Messages.Message("TM_MimicFailed".Translate(this.CasterPawn.LabelShort), MessageTypeDefOf.RejectInput);
                    }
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
