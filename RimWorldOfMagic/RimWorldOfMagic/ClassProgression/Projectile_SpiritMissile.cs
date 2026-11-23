using System.Collections.Generic;
using Verse;

namespace TorannMagic.ClassProgression
{
    public sealed class Projectile_SpiritMissile : Projectile_SpiritImpact
    {
        protected override List<MagicPowerSkill> Skills(MagicData data) => data.MagicPowerSkill_MagicMissile;
        protected override string SkillStem => "TM_MagicMissile";

        protected override void Impact(Thing hitThing, bool blockedByShield = false)
        {
            var target = hitThing as Pawn;
            bool eligible = !blockedByShield && InfiniteOpponent(target);
            float before = eligible ? target.health.summaryHealth.SummaryHealthPercent : 0;
            var source = extraDamages;
            if (infinitePower > 0 && source != null)
                extraDamages = source.ConvertAll(d => d == null ? null : new AbilityUser.ExtraDamage {
                    damageDef = d.damageDef, chance = d.chance, damage = UnityEngine.Mathf.RoundToInt(d.damage * (1 + infinitePower))
                });
            try { base.Impact(hitThing, blockedByShield); }
            finally { extraDamages = source; }
            if (eligible && (target.Dead || target.health.summaryHealth.SummaryHealthPercent < before)) ConfirmInfiniteHit();
        }
    }

    public sealed class Projectile_SpiritAmp : Projectile_SpiritImpact
    {
        protected override List<MagicPowerSkill> Skills(MagicData data) => data.MagicPowerSkill_AMP;
        protected override string SkillStem => "TM_AMP";
    }

    public abstract class Projectile_SpiritImpact : Projectile_SpiritBolt
    {
        protected override void Impact(Thing hitThing, bool blockedByShield = false)
        {
            if (!projected) { base.Impact(hitThing, blockedByShield); return; }
            // The flight originates at the host, but Jecs uses launcher as the
            // instigator for every native damage packet during impact.
            var host = launcher;
            launcher = SpellInstigator;
            try { base.Impact(hitThing, blockedByShield); }
            finally { launcher = host; }
        }
    }
}
