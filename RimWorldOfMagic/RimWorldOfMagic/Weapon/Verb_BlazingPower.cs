using Verse;
using RimWorld;
using TorannMagic.Golems;

namespace TorannMagic.Weapon
{
    public class Verb_BlazingPower : Verb_Shoot
    {
        public static bool CanProject(Pawn pawn) => pawn is TMHollowGolem || pawn?.GetCompAbilityUserMagic()?.IsMagicUser == true;

        protected override bool TryCastShot()
        {
            if (CanProject(CasterPawn)) return base.TryCastShot();
            MoteMaker.ThrowText(CasterPawn.DrawPos, CasterPawn.Map, "Failed", -1);
            return false;
        }
    }
}
