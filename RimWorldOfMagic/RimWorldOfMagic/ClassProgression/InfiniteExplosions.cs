using System;
using System.Runtime.CompilerServices;
using HarmonyLib;
using RimWorld;
using Verse;

namespace TorannMagic.ClassProgression
{
    // Native explosions process cells over multiple ticks. Tie the first
    // successful hostile hit to the cast even if the projectile is gone.
    internal sealed class InfiniteBlast : IExposable
    {
        internal int Job, Start, OwnerId;
        internal string Family;
        public void ExposeData()
        {
            Scribe_Values.Look(ref Job, "job", -1);
            Scribe_Values.Look(ref Start, "start", -1);
            Scribe_Values.Look(ref OwnerId, "ownerId");
            Scribe_Values.Look(ref Family, "family");
        }
    }

    internal static class InfiniteExplosions
    {
        private static readonly ConditionalWeakTable<Explosion, InfiniteBlast> sources = new();
        [ThreadStatic] private static InfiniteBlast creating;

        internal readonly struct Scope : IDisposable
        {
            private readonly InfiniteBlast previous;
            internal Scope(InfiniteBlast source) { previous = creating; creating = source; }
            public void Dispose() => creating = previous;
        }

        internal static void Start(Explosion blast)
        {
            var source = creating;
            creating = null;
            if (source == null || blast.instigator?.thingIDNumber != source.OwnerId) return;
            sources.Remove(blast);
            sources.Add(blast, source);
        }

        internal static void Save(Explosion blast)
        {
            sources.TryGetValue(blast, out var source);
            if (Scribe.mode == LoadSaveMode.Saving && source == null) return;
            Scribe_Deep.Look(ref source, "TM_infiniteBlast");
            if (Scribe.mode == LoadSaveMode.LoadingVars && source != null) { sources.Remove(blast); sources.Add(blast, source); }
        }

        internal sealed class Target
        {
            internal InfiniteBlast Source;
            internal Pawn Victim, Owner;
            internal DamageDef Type;
        }
        [ThreadStatic] internal static Target Current;
        internal static Target Enter(Explosion blast, Thing thing)
        {
            var prior = Current;
            Current = null;
            if (blast != null && thing is Pawn target && sources.TryGetValue(blast, out var source) &&
                blast.instigator is Pawn owner && owner.thingIDNumber == source.OwnerId && InfiniteActionExperience.Opponent(owner, target))
                Current = new Target { Source = source, Victim = target, Owner = owner, Type = blast.damType };
            return prior;
        }
    }

    [HarmonyPatch(typeof(Explosion), nameof(Explosion.StartExplosion))]
    internal static class InfiniteBlastStart
    {
        static void Prefix(Explosion __instance) => InfiniteExplosions.Start(__instance);
    }

    [HarmonyPatch(typeof(Explosion), nameof(Explosion.ExposeData))]
    internal static class InfiniteBlastSave
    {
        static void Postfix(Explosion __instance) => InfiniteExplosions.Save(__instance);
    }

    [HarmonyPatch(typeof(DamageWorker), "ExplosionDamageThing")]
    internal static class InfiniteBlastTarget
    {
        static void Prefix(Explosion explosion, Thing t, out InfiniteExplosions.Target __state)
            => __state = InfiniteExplosions.Enter(explosion, t);
        static void Finalizer(InfiniteExplosions.Target __state) => InfiniteExplosions.Current = __state;
    }

    [HarmonyPatch(typeof(Thing), nameof(Thing.TakeDamage))]
    internal static class InfiniteBlastHit
    {
        static void Prefix(Thing __instance, DamageInfo dinfo, out InfiniteExplosions.Target __state)
        {
            var target = InfiniteExplosions.Current;
            __state = null;
            if (target == null || target.Victim != __instance || dinfo.Instigator != target.Owner || dinfo.Def != target.Type) return;
            InfiniteExplosions.Current = null;
            __state = target;
        }

        static void Postfix(DamageWorker.DamageResult __result, InfiniteExplosions.Target __state)
        {
            if (__state == null || !(__result?.totalDamageDealt > 0)) return;
            var source = __state.Source;
            InfiniteActionExperience.Observe(__state.Owner, source.Family, DisciplineDomain.Magic, source.Job, source.Start, 0, true);
        }
    }
}
