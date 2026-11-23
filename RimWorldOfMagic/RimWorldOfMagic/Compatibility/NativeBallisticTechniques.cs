using System;
using TorannMagic.ClassProgression;
using Verse;

namespace TorannMagic.Compatibility
{
    public readonly struct NativeBallisticWeapon
    {
        public bool Compatible { get; }
        public bool Bow { get; }
        public bool Ready { get; }

        public NativeBallisticWeapon(bool compatible, bool bow, bool ready)
        {
            Compatible = compatible;
            Bow = bow;
            Ready = ready;
        }
    }

    public static class NativeBallisticTechniques
    {
        internal static Func<Verb, NativeBallisticWeapon?> Weapon { get; private set; }
        internal static Func<Verb, Verb, LocalTargetInfo, string, Pawn, bool> Fire { get; private set; }

        public static void Register(Func<Verb, NativeBallisticWeapon?> weapon,
            Func<Verb, Verb, LocalTargetInfo, string, Pawn, bool> fire)
        {
            Weapon = weapon;
            Fire = fire;
        }

        internal static float DamageScale(string technique, Pawn owner) =>
            technique switch
            {
                "TM_SniperAimedRound" => SniperTraining.DamagePercent(SniperTraining.Rank(owner, breach: false)) / 100f *
                    FiniteSkillEffects.Factor(owner, "TM_SniperAimedShot", 0, .03f),
                "TM_SniperFractureRound" => 1f + .03f * FiniteSkillTrees.Rank(owner, "TM_SniperArmorFracture", 0),
                "TM_SniperOpeningRound" => 1.2f,
                "TM_RangerHuntArrow" => .7f,
                _ => 1f
            };

        internal static int FractureRank(Pawn owner) => SniperTraining.Rank(owner, breach: true);

        internal static void ReachArmor(Pawn owner, Pawn victim, int rank)
        {
            SniperMastery.Hit(owner);
            if (!victim.Dead) SniperArmorBreach.Apply(owner, victim, rank);
        }
    }
}
