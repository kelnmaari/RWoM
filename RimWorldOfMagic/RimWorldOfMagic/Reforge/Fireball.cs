#if RW17
using System;
using System.Collections.Generic;
using Verse;
namespace TorannMagic.Reforge
{
    // Internal effect authority only: no command, provider registration or paid cast.
    internal static class FireballLaunchAuthority
    {
        internal static bool TryStamp(Projectile_Fireball projectile, Pawn caster, CareerRegistry registry,
            string processMode, IEnumerable<CareerSelector> selectors)
        {
            if (projectile == null || !FireboltHitDescriptor.Living(caster) || caster.Downed
                || !projectile.NativeLaunchMatches(caster) || !projectile.Spawned || projectile.Map != caster.Map
                || projectile.thingIDNumber <= 0 || caster.thingIDNumber <= 0) return false;
            var archive = PawnCareerRepository.TryGet(caster);
            if (FireMageGameplay.IsProductionBinding(archive)) return false;
            var decision = CareerAuthority.Resolve(archive, registry, processMode, selectors);
            var family = archive?.Ledger?.GetFamily("InnerFire");
            if (decision.Owner != CareerOwner.Reforge || decision.Reason != CareerAuthorityReason.Ready
                || decision.FamilyId != "InnerFire" || archive.OriginalPawnId != caster.GetUniqueLoadID()
                || family?.Build == null || !family.HasCoreAccess("Core2")) return false;
            return projectile.TryStamp(FireballDescriptor.Create(projectile, caster, archive.Binding,
                family.Build.Rank("Core2"), family.Build.Rank("Passive2")));
        }
    }

    public sealed class Projectile_Fireball : Projectile
    {
        private FireballDescriptor descriptor;
        private bool impacting, paidDispatch, paidLaunched;
        internal bool NativeLaunchMatches(Pawn pawn)
            => launcher == pawn && origin == pawn.Position.ToVector3Shifted() && equipment == null && equipmentDef == null
                && !preventFriendlyFire && !landed && lifetime > 0 && lifetime == ticksToImpact
                && damageDefOverride == null && extraDamages != null && extraDamages.Count == 0;
        public override int DamageAmount => Owned ? descriptor.Nominal : 0;
        internal bool TryStamp(FireballDescriptor value)
        {
            if (paidDispatch || descriptor != null || value == null || value.Paid || !value.ProjectileMatches(this)) return false;
            descriptor = value;
            return true;
        }
        private bool Owned => descriptor != null && descriptor.Paid == paidDispatch && (!paidDispatch || paidLaunched) && descriptor.ProjectileMatches(this);
        internal void BeginPaidDispatch()
        {
            if (descriptor != null || paidDispatch) throw new InvalidOperationException("Projectile already owned");
            paidDispatch = true;
        }
        internal bool NativeLaunchMatches(Pawn pawn, IntVec3 source, LocalTargetInfo target)
            => NativeLaunchMatches(pawn) && origin == source.ToVector3Shifted() && targetCoverDef == null
                && usedTarget.HasThing == target.HasThing && intendedTarget.HasThing == target.HasThing
                && (target.HasThing ? usedTarget.Thing == target.Thing && intendedTarget.Thing == target.Thing
                    : usedTarget.Cell == target.Cell && intendedTarget.Cell == target.Cell)
                && Math.Abs(destination.x - target.Cell.ToVector3Shifted().x) <= .3001f
                && Math.Abs(destination.z - target.Cell.ToVector3Shifted().z) <= .3001f && destination.y == 0f
                && HitFlags == (ProjectileHitFlags.IntendedTarget | ProjectileHitFlags.NonTargetPawns | ProjectileHitFlags.NonTargetWorld);
        internal bool TryStampPaid(PaidFireballCast.LaunchPlan plan)
        {
            if (!paidDispatch || paidLaunched || descriptor != null || plan == null || !plan.Matches(this, true)) return false;
            var value = plan.CreateDescriptor(this);
            if (!value.ProjectileMatches(this)) return false;
            descriptor = value; return true;
        }
        internal bool PaidSnapshotMatches(PaidFireballCast.LaunchPlan plan)
            => paidDispatch && !paidLaunched && descriptor != null && descriptor.Paid && descriptor.ProjectileMatches(this) && plan.Matches(this, true);
        internal void FinishPaidLaunch() { paidLaunched = true; }
        internal void RevokeOwned()
        {
            if (descriptor == null) descriptor = FireballDescriptor.Disabled();
            descriptor.Disable();
        }
        protected override void Impact(Thing hitThing, bool blockedByShield = false)
        {
            if (Destroyed || impacting) return;
            impacting = true;
            try
            {
                bool eligible = Owned && !blockedByShield;
                // Claim before every lifecycle/creation callback. Even an absent envelope
                // becomes permanently disabled, never an unstamped reusable projectile.
                if (descriptor == null) descriptor = FireballDescriptor.Disabled();
                descriptor.Consume();
                var map = Map; var cell = Position; int now = FireboltHitDescriptor.Now;
                base.Impact(hitThing, blockedByShield);
                if (!eligible || !descriptor.OwnerMatches() || descriptor.Caster.Map != map
                    || now != FireboltHitDescriptor.Now || !cell.InBounds(map)) return;
                Explosion_Fireball.Emit(descriptor, map, cell, intendedTarget.Thing);
            }
            finally { impacting = false; }
        }
        public override void ExposeData()
        {
            base.ExposeData();
            if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                paidDispatch = paidLaunched = false;
                var parent = Scribe.loader.curXmlParent;
                if (parent.SelectNodes("fireballPaid").Count != 0 || parent.SelectNodes("fireballPaidLaunched").Count != 0)
                {
                    paidDispatch = true;
                    try {
                        if (FireboltHitDescriptor.Integer(parent, "fireballPaid") != 1 || FireboltHitDescriptor.Integer(parent, "fireballPaidLaunched") != 1) throw new FormatException();
                        paidLaunched = true;
                    } catch (FormatException) { paidLaunched = false; }
                }
            }
            FireballDescriptor.Expose(ref descriptor, 0, impacting || (paidDispatch && !paidLaunched));
            if (Scribe.mode == LoadSaveMode.Saving && paidDispatch)
            {
                int paid = 1, final = paidLaunched ? 1 : 0;
                Scribe_Values.Look(ref paid, "fireballPaid", 0, true); Scribe_Values.Look(ref final, "fireballPaidLaunched", 0, true);
            }
            if (Scribe.mode == LoadSaveMode.PostLoadInit && ((paidDispatch && !paidLaunched) || (descriptor != null && descriptor.Paid != paidDispatch))) RevokeOwned();
        }
    }

    public sealed class Explosion_Fireball : Explosion
    {
        private FireballDescriptor descriptor;
        private bool starting, ticking, cleanupAttempted;
        private int lastTick = -1;
        internal FireballDescriptor Descriptor => descriptor;
        internal static void Emit(FireballDescriptor source, Map map, IntVec3 cell, Thing target)
        {
            Explosion_Fireball candidate = null;
            bool success = false;
            try
            {
                var ownedDef = DefDatabase<ThingDef>.GetNamedSilentFail("TM_ReforgeFireballExplosion");
                var damage = DefDatabase<DamageDef>.GetNamedSilentFail("TM_ReforgeFireballDamage");
                var projectileDef = DefDatabase<ThingDef>.GetNamedSilentFail("TM_ReforgeFireballProjectile");
                if (ownedDef?.thingClass != typeof(Explosion_Fireball) || damage?.workerClass != typeof(DamageWorker_Fireball)
                    || projectileDef?.thingClass != typeof(Projectile_Fireball)) return;
                // Retain the exact candidate before spawn; never rediscover a global explosion.
                var made = ThingMaker.MakeThing(ownedDef);
                candidate = made as Explosion_Fireball;
                if (candidate == null) return;
                candidate.descriptor = source.ForExplosion(candidate);
                candidate.radius = 3.6f; candidate.damType = damage; candidate.damAmount = source.Nominal;
                candidate.armorPenetration = 0f; candidate.damageFalloff = true; candidate.chanceToStartFire = .1f;
                candidate.propagationSpeed = 1f; candidate.instigator = source.Caster;
                candidate.projectile = projectileDef; candidate.weapon = null; candidate.intendedTarget = target;
                var spawned = GenSpawn.Spawn(candidate, cell, map);
                if (spawned != candidate || !candidate.Spawned || candidate.Map != map || candidate.Position != cell
                    || !candidate.Valid(false)) return;
                candidate.StartExplosion(null, null);
                success = candidate.Valid(true);
            }
            finally
            {
                if (!success && candidate != null)
                {
                    // Revoke first. Cleanup exceptions never restore the emission opportunity.
                    candidate.Disable();
                    candidate.CleanupDisabled();
                }
            }
        }
        internal void Disable()
        {
            if (descriptor == null) descriptor = FireballDescriptor.Disabled();
            descriptor.Disable();
        }
        private void CleanupDisabled()
        {
            if (starting || ticking || cleanupAttempted || Destroyed) return;
            cleanupAttempted = true;
            // Best effort only, after revocation and outside a native callback stack.
            // A broken cleanup extension must not replace the original failure, retry
            // the effect, or repeatedly throw/log on every Normal tick.
            try { Destroy(); } catch { }
        }
        internal bool Valid(bool requireStarted = true)
        {
            bool valid = descriptor != null && descriptor.ExplosionMatches(this, requireStarted);
            if (!valid) Disable();
            return valid;
        }
        public override void StartExplosion(SoundDef explosionSound, List<Thing> ignoredThings)
        {
            if (starting || ticking || descriptor == null || descriptor.Started) return;
            if (!Valid(false)) return;
            descriptor.Start(); starting = true;
            try { base.StartExplosion(explosionSound, ignoredThings); if (!Valid()) Disable(); }
            catch { Disable(); throw; }
            finally { starting = false; }
        }
        protected override void Tick()
        {
            if (starting || ticking) return;
            if (!Valid()) { CleanupDisabled(); return; }
            if (lastTick == FireboltHitDescriptor.Now) return;
            lastTick = FireboltHitDescriptor.Now;
            ticking = true;
            try { base.Tick(); }
            catch { Disable(); throw; }
            finally { ticking = false; }
            // Native private AffectCell can finish scenery effects (including later due
            // cells in this already-entered tick). No further native tick runs when invalid.
            if (!Destroyed && !Valid()) CleanupDisabled();
        }
        public override void ExposeData()
        {
            base.ExposeData();
            FireballDescriptor.Expose(ref descriptor, 1, starting || ticking || descriptor == null || !descriptor.Started);
            if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                try { lastTick = FireboltHitDescriptor.Integer(Scribe.loader.curXmlParent, "fireballLastTick"); }
                catch (FormatException) { lastTick = -1; Disable(); }
            }
            else if (Scribe.mode == LoadSaveMode.Saving) Scribe_Values.Look(ref lastTick, "fireballLastTick", -1, true);
            if (Scribe.mode == LoadSaveMode.PostLoadInit && (lastTick > FireboltHitDescriptor.Now || lastTick < -1)) Disable();
        }
    }
}
#endif
