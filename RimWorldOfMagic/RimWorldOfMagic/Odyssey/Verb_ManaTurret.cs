using RimWorld;
using UnityEngine;
using Verse;

namespace TorannMagic.Odyssey
{
    public sealed class PlaceWorker_ShowManaTurretRadius : PlaceWorker
    {
        public override void DrawGhost(ThingDef def, IntVec3 center, Rot4 rot, Color ghostCol, Thing thing = null)
        {
            var gunDef = def?.building?.turretGunDef;
            var verb = gunDef?.Verbs?.Find(v => v?.verbClass != null && typeof(Verb_Shoot).IsAssignableFrom(v.verbClass));
            if (verb == null) return;
            if (verb.range > 0f)
                GenDraw.DrawRadiusRing(center, verb.range);
            if (verb.minRange > 0f)
                GenDraw.DrawRadiusRing(center, verb.minRange);
        }
    }

    public sealed class Verb_ManaTurret : Verb_Shoot
    {
        private const float ManaPerBolt = 3f;

        private CompShieldManaBuffer ReadyBuffer()
        {
            if (!(caster is Building turret) || !turret.Spawned || turret.Faction?.IsPlayer != true
                || turret.GetComp<CompStunnable>()?.StunHandler?.Stunned == true || turret.IsBrokenDown()
                || turret.GetComp<CompFlickable>()?.SwitchIsOn == false) return null;
            var bank = turret.GetComp<CompShieldManaBuffer>();
            return bank?.StoredMana >= ManaPerBolt ? bank : null;
        }

        public override bool Available() => ReadyBuffer() != null && base.Available();

        protected override bool TryCastShot()
        {
            var bank = ReadyBuffer();
            if (bank == null) return false;
            // Debit only the turret's already charged buffer. Network transfer runs
            // separately, respecting receiver settings and the ship's fuel reserve.
            float paid = bank.WithdrawMana(ManaPerBolt);
            if (paid == ManaPerBolt && base.TryCastShot()) return true;
            bank.RefundWithdrawnMana(paid);
            return false;
        }
    }
}
