using System;
using AbilityUser;
using TorannMagic.ClassProgression;
using Verse;

namespace TorannMagic.Compatibility
{
    public static class NativeProjectileLineage
    {
        public readonly struct Scope : IDisposable
        {
            private readonly ClassLineageCombat.Scope previous;
            private readonly bool active;

            internal Scope(ClassLineageCombat.Scope previous)
            {
                this.previous = previous;
                active = true;
            }

            public void Dispose()
            {
                if (active) ClassLineageCombat.Current = previous;
            }
        }

        public static Scope BeginAbility(Verb verb)
        {
            var ability = (verb as Verb_UseAbility)?.Ability;
            if (ability == null) return default;
            var source = ClassLineageCombat.For(ability.Pawn, verb.Caster, ability.Def);
            return new Scope(ClassLineageCombat.Enter(source));
        }

        public static void Capture(Thing shot, Thing launcher)
        {
            var current = ClassLineageCombat.Current;
            if (current.Matches(launcher)) ClassLineageCombat.Store(shot, current.Source);
        }

        public static Scope BeginImpact(Thing shot)
        {
            var source = ClassLineageCombat.Read(shot);
            return source == null ? default : new Scope(ClassLineageCombat.Enter(source, shot));
        }

        public static void Expose(Thing shot) => ClassLineageCombat.Expose(shot);

        public static bool CanMerge(Thing first, Thing second)
        {
            var a = ClassLineageCombat.Read(first);
            var b = ClassLineageCombat.Read(second);
            return a == b || a != null && b != null && a.Bonus == b.Bonus &&
                a.OwnerId == b.OwnerId && a.LauncherId == b.LauncherId;
        }
    }
}
