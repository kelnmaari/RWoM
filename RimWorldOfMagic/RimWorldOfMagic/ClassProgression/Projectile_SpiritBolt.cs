using System.Collections.Generic;
using System.Linq;
using AbilityUser;
using Verse;

namespace TorannMagic.ClassProgression
{
    // A launched spell keeps its original caster and rolled stats even if the
    // host changes allegiance, dies or holds another soul before impact.
    public abstract class Projectile_SpiritBolt : Projectile_AbilityBase
    {
        protected float infinitePower;
        internal void CapturePower(Pawn body, AbilityDef def)
        {
            if (this is not (Projectile_Firebolt or Projectile_Fireball or Projectile_Icebolt or Projectile_SpiritMissile or Projectile_HealingCircle)) return;
            var ability = projected ? SpiritHostedBolt.Find(body, projectedOwner, def as TMAbilityDef)
                : (body?.CurJob?.verbToUse as Verb_UseAbility)?.Ability as MagicAbility;
            if (ability?.Def == def) infinitePower = InfiniteCombat.SpellPower(ability);
        }
        private int infiniteRoot = -1, infiniteStart = -1;
        internal void RecordInfiniteSource(Pawn body, AbilityDef abilityDef)
        {
            if (!(this is Projectile_Firebolt || this is Projectile_Fireball || this is Projectile_SpiritMissile)) return;
            var ability = projected ? SpiritHostedBolt.Find(body, projectedOwner, abilityDef as TMAbilityDef)
                : (body?.CurJob?.verbToUse as Verb_UseAbility)?.Ability as MagicAbility;
            if (ability == null || ability.Def != abilityDef || InfiniteProgression.For(ability.Pawn) == null) return;
            var job = InfiniteActionExperience.CastJob(body, ability);
            if (job == null) return;
            infiniteRoot = job.loadID;
            infiniteStart = job.startTick;
        }

        internal InfiniteExplosions.Scope CaptureInfiniteExplosion()
        {
            var source = infiniteRoot < 0 || SourcePawn == null || localAbilityDef == null ? null : new InfiniteBlast {
                Job = infiniteRoot, Start = infiniteStart, OwnerId = SourcePawn.thingIDNumber, Family = localAbilityDef.defName
            };
            return new InfiniteExplosions.Scope(source);
        }

        protected bool InfiniteOpponent(Pawn target) => infiniteRoot >= 0 && InfiniteActionExperience.Opponent(launcher as Pawn, target);
        protected void ConfirmInfiniteHit()
        {
            if (infiniteRoot >= 0 && localAbilityDef != null)
                InfiniteActionExperience.Observe(SourcePawn, localAbilityDef.defName, DisciplineDomain.Magic, infiniteRoot, infiniteStart, 0, true);
        }

        protected int pwrVal, verVal;
        protected float arcaneDmg = 1f;
        private Pawn projectedOwner;
        protected bool projected;
        protected Thing SpellInstigator => projected ? projectedOwner : launcher;
        internal Pawn SourcePawn => SpellInstigator as Pawn;

        protected abstract List<MagicPowerSkill> Skills(MagicData data);
        protected abstract string SkillStem { get; }

        internal static int SpellRank(Pawn owner, List<MagicPowerSkill> skills, string stem, string suffix)
        {
            if (owner.story?.traits?.HasTrait(TorannMagicDefOf.Faceless) == true)
                return owner.GetCompAbilityUserMight()?.ExistingMightData?.MightPowerSkill_Mimic
                    ?.FirstOrDefault(s => s.label == "TM_Mimic" + suffix)?.level ?? 0;
            return skills.FirstOrDefault(s => s.label == stem + suffix)?.level ?? 0;
        }

        internal virtual void PrepareProjection(MagicAbility owner)
        {
            projectedOwner = owner.Pawn;
            infinitePower = InfiniteCombat.SpellPower(owner);
            projected = true;
            var skills = Skills(owner.MagicUser.MagicData);
            pwrVal = SpellRank(owner.Pawn, skills, SkillStem, "_pwr");
            verVal = SpellRank(owner.Pawn, skills, SkillStem, "_ver");
            arcaneDmg = owner.MagicUser.arcaneDmg;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref infinitePower, "TM_infiniteSpellPower");
            Scribe_Values.Look(ref infiniteRoot, "TM_infiniteCastJob", -1);
            Scribe_Values.Look(ref infiniteStart, "TM_infiniteCastStart", -1);
            Scribe_Values.Look(ref projected,"TM_spiritProjectedBolt");
            if (!projected) return;
            Scribe_References.Look(ref projectedOwner,"TM_boltSoul");
            Scribe_Values.Look(ref pwrVal,"TM_boltPower");
            Scribe_Values.Look(ref verVal,"TM_boltVersatility");
            Scribe_Values.Look(ref arcaneDmg,"TM_boltScale",1f);
        }
    }
}
