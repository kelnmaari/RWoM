using AbilityUser;
using RimWorld;
using Verse;
using TorannMagic.Golems;

namespace TorannMagic
{
    public class Projectile_ChargeBattery : Projectile_AbilityBase
    {
        protected override void Impact(Thing hitThing, bool blockedByShield = false)
        {
            Map map = base.Map;
            base.Impact(hitThing);
            CellRect cellRect = CellRect.CenteredOn(base.Position, 1);
            cellRect.ClipInsideMap(map);
            Pawn caster = this.launcher as Pawn;
            CompAbilityUserMagic comp = caster?.GetCompAbilityUserMagic();
            if (comp == null) return;

            float charge = 400f * comp.arcaneDmg * ClassProgression.FiniteSkillEffects.Factor(caster, "TM_ChargeBattery", 0, .05f);
            IntVec3 c = cellRect.CenterCell;

            TMPawnGolem pg = c.GetFirstPawn(map) as TMPawnGolem;
            var bldg = c.GetFirstBuilding(map);            
            if (bldg != null)
            {
                if (bldg is Building_TMGolemBase gb)
                {
                    gb.Energy.AddEnergyFlat(charge);
                }
                else if (bldg.GetComp<CompPowerBattery>() != null)
                {
                    var battery = bldg.GetComp<CompPowerBattery>();
                    battery.AddEnergy(System.Math.Min(charge, battery.AmountCanAccept));
                }
                else
                {
                    Messages.Message("InvalidBattery".Translate(), MessageTypeDefOf.NegativeEvent);
                }                    
            }
            else if(pg != null)
            {
                pg.Golem.Energy.AddEnergy(charge);
            }
            else
            {
                Messages.Message("NotABuilding".Translate(), MessageTypeDefOf.NegativeEvent);
            }            

        }
    }
}
