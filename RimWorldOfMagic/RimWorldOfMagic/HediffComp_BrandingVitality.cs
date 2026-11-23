using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using UnityEngine;

namespace TorannMagic
{
    [StaticConstructorOnStartup]
    public class HediffComp_BrandingVitality : HediffComp_BrandingBase
    {
        public override int AverageUpdateTick => 600;

        public override void DoSigilAction(bool surging = false, bool draining = false)
        {
            if(parent.Severity >= .1f)
            {
                float magnitude = this.parent.Severity * ClassProgression.FiniteSkillEffects.Factor(BranderPawn, "TM_VitalityBrand", 0, .03f);
                float healAmt = .8f * magnitude;
                int healCount = surging ? 2 : 1;

                TM_Action.DoAction_HealPawn(this.Pawn, this.Pawn, healCount, healAmt);

                float restAmt = magnitude * .01f * healCount;
                if(this.Pawn.needs != null && this.Pawn.needs.rest != null)
                {
                    this.Pawn.needs.rest.CurLevel += restAmt;
                }
            }
        }
    }
}
