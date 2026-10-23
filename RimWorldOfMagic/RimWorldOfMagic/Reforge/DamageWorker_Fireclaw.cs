#if RW17
using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
namespace TorannMagic.Reforge
{
    // Invocation provenance only. No frame/permit or DamageResult survives this stack.
    internal static class FireclawDamageInvocation
    {
        internal sealed class Permit
        {
            internal Explosion_Fireclaw Explosion; internal FireclawController Descriptor;
            internal Thing Victim; internal DamageInfo Info; internal int Tick; internal bool Used;
        }
        internal sealed class Frame
        {
            internal Frame Previous; internal Permit Permit; internal bool Accepted, Applied;
        }
        [ThreadStatic] private static Permit armed;
        [ThreadStatic] private static Frame current;
        internal static bool Owned(DamageDef damage) => damage != null && damage.defName == "TM_ReforgeFireclawDamage";
        internal static DamageWorker.DamageResult Take(Explosion_Fireclaw explosion, Thing victim, DamageInfo info)
        {
            var previous = armed;
            var permit = new Permit { Explosion = explosion, Descriptor = explosion.Descriptor, Victim = victim, Info = info, Tick = FireboltHitDescriptor.Now };
            armed = permit;
            try { return victim.TakeDamage(info); }
            finally { armed = previous; }
        }
        internal static Frame Enter(Thing victim, DamageInfo info)
        {
            var frame = new Frame { Previous = current };
            current = frame; // Even a denied own-Def invocation masks an accepted outer frame.
            var permit = armed;
            if (permit != null && !permit.Used && permit.Victim == victim && permit.Info.Equals(info)
                && permit.Tick == FireboltHitDescriptor.Now && permit.Descriptor == permit.Explosion.Descriptor && permit.Explosion.Valid())
            {
                permit.Used = true; frame.Accepted = true; frame.Permit = permit;
            }
            return frame;
        }
        internal static void Exit(Frame frame) { if (frame != null) current = frame.Previous; }
        internal static bool ClaimApply(DamageInfo info, Thing victim)
        {
            var frame = current; var permit = frame?.Permit;
            if (frame == null || !frame.Accepted || frame.Applied || permit == null || permit.Victim != victim
                || info.Def != permit.Info.Def || info.Instigator != permit.Descriptor.Caster || info.Weapon != null
                || permit.Tick != FireboltHitDescriptor.Now || permit.Descriptor != permit.Explosion.Descriptor || !permit.Explosion.Valid()) return false;
            frame.Applied = true; return true;
        }
    }
    // Attribute scanner discovers this class (TorannMagicMod.ApplyAttributePatches).
    // First precedes native PreApplyDamage and normal callback prefixes. Existing
    // TakeDamage patches in this assembly are postfix recorders, at normal priority.
    // Last keeps the frame alive through those postfixes and restores it on throws.
    // Earlier arbitrary Harmony replacement/reflection is outside this boundary.
    [HarmonyPatch(typeof(Thing), nameof(Thing.TakeDamage))]
    internal static class FireclawDamageInvocationPatch
    {
        [HarmonyPrefix, HarmonyPriority(Priority.First)]
        private static bool Prefix(Thing __instance, DamageInfo dinfo, ref DamageWorker.DamageResult __result, out FireclawDamageInvocation.Frame __state)
        {
            __state = null;
            if (!FireclawDamageInvocation.Owned(dinfo.Def)) return true;
            __state = FireclawDamageInvocation.Enter(__instance, dinfo);
            if (__state.Accepted) return true;
            __result = new DamageWorker.DamageResult(); return false;
        }
        [HarmonyFinalizer, HarmonyPriority(Priority.Last)]
        private static void Finalizer(FireclawDamageInvocation.Frame __state) { FireclawDamageInvocation.Exit(__state); }
    }

    public sealed class DamageWorker_Fireclaw : DamageWorker_AddInjury
    {
        public override DamageResult Apply(DamageInfo dinfo, Thing victim)
            => FireclawDamageInvocation.ClaimApply(dinfo, victim) ? base.Apply(dinfo, victim) : new DamageResult();

        // Pinned Verse.DamageWorker.ExplosionAffectCell + ExplosionDamageThing:
        // RimWorld 1.7.4985 rev1269, Assembly-CSharp SHA256
        // 0BE7A7EA4B3111D4430F45B36C234A5E43287880B0514B23915F2EF9A0629E16.
        // Native geometry/Start/Tick/private environmental tail are NOT copied.
        // The cell's scratch list is invocation-local for distinct nested explosions.
        public override void ExplosionAffectCell(Explosion explosion, IntVec3 c, List<Thing> damagedThings, List<Thing> ignoredThings, bool canThrowMotes)
        {
            var owned = explosion as Explosion_Fireclaw;
            if (owned == null || !owned.NativeTickActive || !owned.Valid() || c != owned.Position || def != owned.damType) return;
            var controller = owned.Descriptor;
            controller.Enter();
            try { AffectOwnedCell(explosion, c, damagedThings, ignoredThings, canThrowMotes); }
            catch { owned.Fault(); throw; }
            finally { controller.Exit(); }
        }
        private void AffectOwnedCell(Explosion explosion, IntVec3 c, List<Thing> damagedThings, List<Thing> ignoredThings, bool canThrowMotes)
        {
            if ((explosion.doVisualEffects && (def.explosionCellMote != null || def.explosionCellFleck != null)) & canThrowMotes)
            {
                float t = Mathf.Clamp01((explosion.Position - c).LengthHorizontal / explosion.radius);
                Color color = Color.Lerp(def.explosionColorCenter, def.explosionColorEdge, t);
                if (def.explosionCellMote != null)
                {
                    if (c.GetFirstThing(explosion.Map, def.explosionCellMote) is Mote mote) mote.spawnTick = Find.TickManager.TicksGame;
                    else MoteMaker.ThrowExplosionCell(c, explosion.Map, def.explosionCellMote, color);
                }
                else FleckMaker.ThrowExplosionCell(c, explosion.Map, def.explosionCellFleck, color);
            }
            if (def.explosionCellEffecter != null && (def.explosionCellEffecterMaxRadius < float.Epsilon || c.InHorDistOf(explosion.Position, def.explosionCellEffecterMaxRadius)) && Rand.Chance(def.explosionCellEffecterChance))
                def.explosionCellEffecter.Spawn(explosion.Position, c, explosion.Map);
            var thingsToAffect = new List<Thing>();
            float altitude = float.MinValue; bool full = false;
            var things = explosion.Map.thingGrid.ThingsListAt(c);
            for (int i = 0; i < things.Count; i++)
            {
                Thing thing = things[i];
                if (thing.def.category != ThingCategory.Mote && thing.def.category != ThingCategory.Ethereal)
                {
                    thingsToAffect.Add(thing);
                    if (thing.def.Fillage == FillCategory.Full && thing.def.Altitude > altitude) { full = true; altitude = thing.def.Altitude; }
                }
            }
            for (int i = 0; i < thingsToAffect.Count; i++)
                if (thingsToAffect[i].def.Altitude >= altitude) ExplosionDamageThing(explosion, thingsToAffect[i], damagedThings, ignoredThings, c);
            if (!full) ExplosionDamageTerrain(explosion, c);
            if (def.explosionSnowMeltAmount > .0001f)
            {
                float amount = 1f - (c - explosion.Position).LengthHorizontal / explosion.radius;
                if (amount > 0f) explosion.Map.snowGrid.AddDepth(c, -amount * def.explosionSnowMeltAmount);
            }
            // Native RectTrigger activation only applies by exact Bomb/Flame identity;
            // this owned Heat/AddInjury Def is neither, so that native branch is inert.
        }
        protected override void ExplosionDamageThing(Explosion explosion, Thing victim, List<Thing> damagedThings, List<Thing> ignoredThings, IntVec3 cell)
        {
            var owned = explosion as Explosion_Fireclaw;
            if (owned == null || !owned.Valid() || victim.def.category == ThingCategory.Mote || victim.def.category == ThingCategory.Ethereal || damagedThings.Contains(victim)) return;
            damagedThings.Add(victim); // Preserve native claim before callbacks, including ignoredThings.
            var descriptor = owned.Descriptor;
            if (!descriptor.Claim(victim)) return;
            if (ignoredThings != null && ignoredThings.Contains(victim)) return;
            int now = FireboltHitDescriptor.Now;
            float amount = explosion.GetDamageAmountAt(cell);
            var pawn = victim as Pawn;
            if (pawn != null && EmberWrit.HasOwnActiveMark(descriptor.Caster, pawn, now)) amount *= 1f + .02f * descriptor.Passive;
            var info = new DamageInfo(def, amount, explosion.GetArmorPenetrationAt(cell),
                victim.Position != explosion.Position ? (victim.Position - explosion.Position).AngleFlat : Rand.RangeInclusive(0, 359),
                descriptor.Caster, null, explosion.weapon, DamageInfo.SourceCategory.ThingOrUnknown, explosion.intendedTarget);
            if (def.explosionAffectOutsidePartsOnly) info.SetBodyRegion(BodyPartHeight.Undefined, BodyPartDepth.Outside);
            BattleLogEntry_ExplosionImpact log = null;
            if (pawn != null)
            {
                log = new BattleLogEntry_ExplosionImpact(explosion.instigator, victim, explosion.weapon, explosion.projectile, def);
                Find.BattleLog.Add(log);
            }
            // Exactly the final return at this callsite; never an Apply accumulator,
            // a health delta or a result supplied by a nested callback.
            string packetId=owned.Descriptor.CastId;
            using(var combat=FireMageCombat.Capture(descriptor.Caster,pawn,"Fireclaw",packetId,0))
            {
                var result = FireclawDamageInvocation.Take(owned, victim, info);
                combat?.Complete(result);
                result.AssociateWithLog(log);
                if (pawn != null && result.wounded && pawn.stances != null) pawn.stances.stagger.StaggerFor(95);
                if (pawn != null && now == FireboltHitDescriptor.Now && owned.Valid())
                    EmberWrit.OnNativeFireHitWithOrigin(descriptor.Caster, pawn, result, now,packetId);
            }
        }
    }
}
#endif
