#if RW17
using RimWorld;
using Verse;
using Verse.AI;

namespace TorannMagic.Reforge
{
    // Validation only: this verb never starts a cast, pays resources, or awards Classic XP.
    internal static class FireMageTargeting
    {
        sealed class ValidationVerb : Verb
        {
            protected override bool TryCastShot() => false;
        }
        internal static bool Allows(Pawn p, LocalTargetInfo target, float range, bool locations, bool violent)
        {
            if (!FireMageGameplay.IsProductionBinding(PawnCareerRepository.TryGet(p))) return true;
            return NativeAllows(p, target, range, locations, violent);
        }
        internal static bool NativeAllows(Pawn p, LocalTargetInfo target, float range, bool locations, bool violent)
        {
            if (p?.Map == null || !p.Spawned || !target.IsValid || !target.Cell.InBounds(p.Map) || target.Cell.Fogged(p.Map)
                || target.Thing == p
                || target.HasThing && (target.Thing.Destroyed || !target.Thing.Spawned || target.Thing.Map != p.Map)
                || !locations && !target.HasThing || target.HasThing && !(target.Thing is Pawn) && !(target.Thing is Building)
                || target.Thing is Pawn dead && dead.Dead
                || violent && p.WorkTagIsDisabled(WorkTags.Violent)) return false;
            if(FireMageNpc.EnemyOnly(p) && (target.Pawn==null || !FireMageNpc.SafeTarget(p,target.Pawn)))return false;
            var parameters = new TargetingParameters {
                canTargetPawns = true, canTargetBuildings = true, canTargetLocations = locations, canTargetSelf = false
            };
            var verb = new ValidationVerb {
                caster = p, verbTracker = new VerbTracker(p),
                verbProps = new VerbProperties {
                    verbClass = typeof(ValidationVerb), range = range, requireLineOfSight = true,
                    targetParams = parameters
                }
            };
            // Preserve the engine's psychological invisibility, apparel eligibility and shoot-line rules.
            // The existing Torann CanSee patch additionally handles its disguise/invisibility hediffs.
            return verb.CanHitTarget(target) && verb.TryFindShootLineFromTo(p.Position, target, out _)
                && (!target.HasThing || p.CanSee(target.Thing));
        }
    }
}
#endif
