using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using AbilityUser;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace TorannMagic.ClassProgression
{
    internal static class ClassLineageCombat
    {
        internal sealed class Source : IExposable
        {
            internal double Bonus;
            internal int OwnerId, LauncherId;
            internal bool Matches(Thing thing) => thing != null &&
                (thing.thingIDNumber == OwnerId || thing.thingIDNumber == LauncherId);

            public void ExposeData()
            {
                Scribe_Values.Look(ref Bonus, "bonus");
                Scribe_Values.Look(ref OwnerId, "ownerId");
                Scribe_Values.Look(ref LauncherId, "launcherId");
            }
        }

        internal readonly struct Scope
        {
            internal readonly Source Source;
            internal readonly Thing Origin;
            internal Scope(Source source, Thing origin) { Source = source; Origin = origin; }
            internal bool Matches(Thing instigator) => Source != null &&
                (Source.Matches(instigator) || instigator != null && instigator == Origin);
        }

        private static readonly ConditionalWeakTable<Thing, Source> shots = new();
        [System.ThreadStatic] internal static Scope Current;

        internal static Source For(Pawn owner, Thing launcher, AbilityUser.AbilityDef def)
        {
            if (owner == null || launcher == null || def is not TMAbilityDef || def.abilityClass == null) return null;
            bool magic = typeof(MagicAbility).IsAssignableFrom(def.abilityClass);
            if (!magic && !typeof(MightAbility).IsAssignableFrom(def.abilityClass)) return null;
            double bonus = ClassLineages.Damage(owner, magic);
            return bonus > 0 ? new Source { Bonus = bonus, OwnerId = owner.thingIDNumber, LauncherId = launcher.thingIDNumber } : null;
        }

        internal static Scope Enter(Source source, Thing origin = null)
        {
            var previous = Current;
            Current = new Scope(source, origin);
            return previous;
        }

        internal static Source Read(Thing thing) =>
            thing != null && shots.TryGetValue(thing, out var value) ? value : null;

        internal static void Store(Thing thing, Source source)
        {
            if (source == null) return;
            shots.Remove(thing);
            shots.Add(thing, source);
        }

        internal static float Damage(float amount, double bonus) => (float)(amount * (1 + bonus));

        internal static void Expose(Thing thing)
        {
            var source = Read(thing);
            if (Scribe.mode == LoadSaveMode.Saving && source == null) return;
            Scribe_Deep.Look(ref source, "TM_lineageDamage");
            if (Scribe.mode == LoadSaveMode.LoadingVars) Store(thing, source);
        }
    }

    [HarmonyPatch(typeof(Verb), "TryCastNextBurstShot")]
    internal static class ClassLineageCast
    {
        static void Prefix(Verb __instance, out ClassLineageCombat.Scope __state)
        {
            var ability = (__instance as Verb_UseAbility)?.Ability;
            __state = ClassLineageCombat.Enter(ClassLineageCombat.For(ability?.Pawn, __instance.Caster, ability?.Def));
        }
        static void Finalizer(ClassLineageCombat.Scope __state) => ClassLineageCombat.Current = __state;
    }

    [HarmonyPatch(typeof(Projectile), nameof(Projectile.Launch),
        new[] { typeof(Thing), typeof(Vector3), typeof(LocalTargetInfo), typeof(LocalTargetInfo),
            typeof(ProjectileHitFlags), typeof(bool), typeof(Thing), typeof(ThingDef) })]
    internal static class ClassLineageProjectileLaunch
    {
        static void Postfix(Projectile __instance, Thing launcher)
        {
            var scope = ClassLineageCombat.Current;
            if (scope.Matches(launcher))
                ClassLineageCombat.Store(__instance, scope.Source);
            else if (__instance is Projectile_AbilityBase ability)
                ClassLineageCombat.Store(__instance, ClassLineageCombat.For(launcher as Pawn, launcher, ability.localAbilityDef));
        }
    }

    [HarmonyPatch]
    internal static class ClassLineageProjectileImpact
    {
        static IEnumerable<MethodBase> TargetMethods()
        {
            var baseTypes = new[] { typeof(Projectile), typeof(Bullet), typeof(Projectile_Explosive), typeof(Projectile_AbilityBase) };
            return baseTypes.Concat(typeof(ClassLineageProjectileImpact).Assembly.GetTypes()
                    .Where(t => typeof(Projectile).IsAssignableFrom(t)))
                .Select(t => AccessTools.DeclaredMethod(t, "Impact", new[] { typeof(Thing), typeof(bool) }))
                .Where(method => method != null && !method.IsAbstract);
        }

        static void Prefix(Projectile __instance, out ClassLineageCombat.Scope __state)
            => __state = ClassLineageCombat.Enter(ClassLineageCombat.Read(__instance), __instance);
        static void Finalizer(ClassLineageCombat.Scope __state) => ClassLineageCombat.Current = __state;
    }

    [HarmonyPatch(typeof(Explosion), nameof(Explosion.StartExplosion))]
    internal static class ClassLineageExplosionStart
    {
        static void Prefix(Explosion __instance)
        {
            var scope = ClassLineageCombat.Current;
            if (scope.Matches(__instance.instigator)) ClassLineageCombat.Store(__instance, scope.Source);
        }
    }

    [HarmonyPatch(typeof(DamageWorker), "ExplosionDamageThing")]
    internal static class ClassLineageExplosionDamage
    {
        static void Prefix(Explosion explosion, out ClassLineageCombat.Scope __state)
            => __state = ClassLineageCombat.Enter(ClassLineageCombat.Read(explosion), explosion);
        static void Finalizer(ClassLineageCombat.Scope __state) => ClassLineageCombat.Current = __state;
    }

    [HarmonyPatch]
    internal static class ClassLineageDamageSave
    {
        static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.DeclaredMethod(typeof(Projectile), nameof(Projectile.ExposeData));
            yield return AccessTools.DeclaredMethod(typeof(Explosion), nameof(Explosion.ExposeData));
        }
        static void Postfix(Thing __instance) => ClassLineageCombat.Expose(__instance);
    }

    [HarmonyPatch(typeof(Thing), nameof(Thing.TakeDamage))]
    internal static class ClassLineageDamage
    {
        [System.ThreadStatic] private static bool applying;
        static void Prefix(ref DamageInfo dinfo, out bool __state)
        {
            __state = applying;
            if (applying || !ClassLineages.Enabled || dinfo.Amount <= 0 || dinfo.Def?.harmsHealth != true) return;
            var scope = ClassLineageCombat.Current;
            var source = scope.Matches(dinfo.Instigator) ? scope.Source
                : dinfo.Instigator is Projectile ? ClassLineageCombat.Read(dinfo.Instigator) : null;
            if (source == null) return;
            dinfo.SetAmount(ClassLineageCombat.Damage(dinfo.Amount, source.Bonus));
            applying = true;
        }
        static void Finalizer(bool __state) => applying = __state;
    }
}
