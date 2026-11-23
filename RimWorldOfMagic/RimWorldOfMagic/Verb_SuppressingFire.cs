using Verse;
using AbilityUser;
using UnityEngine;
using System.Linq;
using RimWorld;


namespace TorannMagic
{
    public class Verb_SuppressingFire : ClassProgression.Verb_SoldierBurst
    {
        private bool initialized = false;
        private int effVal;
        private int shotcount = 0;

        public override void WarmupComplete()
        {
            // A new cast owns a fresh quota even when the previous native burst hit its
            // configured shot limit before consuming the skill-derived quota.
            initialized = false;
            shotcount = 0;
            base.WarmupComplete();
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref initialized, "TM_suppressingInitialized");
            Scribe_Values.Look(ref shotcount, "TM_suppressingShotsLeft");
        }

        protected override bool TryCastShot()
        {
            Pawn pawn = this.CasterPawn;
            if (this.currentTarget != null && pawn.equipment != null && pawn.equipment.Primary != null)
            {
                IntVec3 targetVariation = this.currentTarget.Cell;
                targetVariation.x += Mathf.RoundToInt(Rand.Range(-.15f, .15f) * Vector3.Distance(pawn.DrawPos, this.currentTarget.CenterVector3) + Rand.Range(-1f, 1f));
                targetVariation.z += Mathf.RoundToInt(Rand.Range(-.15f, .15f) * Vector3.Distance(pawn.DrawPos, this.currentTarget.CenterVector3) + Rand.Range(-1f, 1f));

                if (!initialized)
                {
                    initialized = true;
                    shotcount = GetShotCount(pawn);
                }

                Vector3 drawPos = pawn.DrawPos + (TM_Calc.GetVector(pawn.Position, targetVariation) * .5f);
                FleckMaker.ThrowSmoke(drawPos, pawn.Map, Rand.Range(.4f, .7f));
                var weapon = pawn.equipment.Primary;
                var owner = ClassProgression.SuperSoldierMartialPath.Owner(pawn) ?? pawn;
                int rank = ClassProgression.FiniteSkillTrees.Rank(owner, "TM_SuppressingFire", 0);
                bool? nativeResult = Compatibility.NativeSoldierFire.Fire?.Invoke(this, weapon, targetVariation, rank, 1f);
                if (nativeResult == false) return false;
                if (nativeResult == null)
                {
                    var round = weapon.def.Verbs.FirstOrDefault()?.defaultProjectile;
                    if (round?.thingClass == null || !typeof(Projectile).IsAssignableFrom(round.thingClass)) return false;
                    TM_CopyAndLaunchProjectile.LaunchSoldierRound("TM_SuppressingFire", round, pawn, targetVariation, targetVariation, ProjectileHitFlags.All, weapon);
                }
                shotcount--;
                if (shotcount <= 0)
                {
                    initialized = false;
                }
                return (shotcount > 0);
            }
            else
            {
                Log.Warning("Target or weapon was null when using suppressing fire.");
            }
            return false;
        }

        public static int GetShotCount(Pawn pawn)
        {
            int shots = 0;
            var source=ClassProgression.SuperSoldierMartialPath.Owner(pawn) ?? pawn;
            float weaponDamage = Mathf.Max(1, pawn.equipment.Primary.def.Verbs.FirstOrDefault()?.defaultProjectile?.projectile?.GetDamageAmount(pawn.equipment.Primary, null) ?? 1);
            float burstShots = pawn.equipment.Primary.def.Verbs.FirstOrDefault().burstShotCount;
            int effVal = TM_Calc.GetSkillEfficiencyLevel(source, TorannMagicDefOf.TM_RifleSpec);
            shots = Mathf.RoundToInt(((50f / weaponDamage) + (2 * burstShots)) * (1.2f + .15f * effVal) * source.GetCompAbilityUserMight().mightPwr);
            return shots;
        }
    }
}
