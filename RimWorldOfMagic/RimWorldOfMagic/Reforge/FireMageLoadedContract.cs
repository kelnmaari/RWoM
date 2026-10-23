#if RW17
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using RimWorld;
using Verse;

namespace TorannMagic.Reforge
{
    internal static class FireMageLoadedContract
    {
        internal const string Fingerprint = "InnerFire.gameplay.defs.v1:bolt80/ball20/claw200-overhead:owned-fire:defense-v1:mana-native-adult-v1:silver1:scoped-tribal-raid-v1";
        internal static readonly ReadOnlyCollection<string> NativeClassNames = Array.AsReadOnly(new[] {
            "InnerFire", "HeartOfFrost", "StormBorn", "Arcanist", "Paladin", "Summoner", "Druid", "Necromancer", "Lich", "Priest",
            "TM_Bard", "Chronomancer", "ChaosMage", "TM_Wanderer", "Enchanter", "BloodMage", "Technomancer", "Geomancer", "Warlock", "Succubus",
            "Faceless", "TM_Monk", "DeathKnight", "TM_Psionic", "Gladiator", "TM_Sniper", "Bladedancer", "Ranger", "TM_Commander", "TM_SuperSoldier", "TM_Wayfarer"
        });
        static bool Base(Def d) => d?.modContentPack?.PackageId?.ToLowerInvariant() == FireMageGameplay.PackageId;
        static bool Job(string name, Type type)
        {
            var d = DefDatabase<JobDef>.GetNamedSilentFail(name);
            return Base(d) && d.driverClass == type && !d.suspendable;
        }
        static bool Damage(string name, Type type, bool explosive)
        {
            var d = DefDatabase<DamageDef>.GetNamedSilentFail(name);
            return Base(d) && d.workerClass == type && d.isExplosive == explosive;
        }
        static bool Thing(string name, Type type)
        {
            var d = DefDatabase<ThingDef>.GetNamedSilentFail(name);
            return Base(d) && d.thingClass == type;
        }
        static bool Projectile(string name, Type type, float speed, string damage, bool overhead = false)
        {
            var d = DefDatabase<ThingDef>.GetNamedSilentFail(name);
            return Base(d) && d.thingClass == type && d.category == ThingCategory.Projectile && d.projectile != null
                && d.projectile.speed == speed && d.projectile.flyOverhead == overhead && d.projectile.explosionRadius == 0f
                && d.projectile.damageDef == DefDatabase<DamageDef>.GetNamedSilentFail(damage);
        }
        static bool Hediff(string name, Type type)
        {
            var d = DefDatabase<HediffDef>.GetNamedSilentFail(name);
            return Base(d) && d.hediffClass == type && d.GetModExtension<TMDefs.DefModExtension_HediffEnchantments>() == null
                && (d.comps == null || d.comps.Count == 0) && (d.stages == null || d.stages.Count == 0);
        }
        internal static bool Valid(out string reason)
        {
            var trait = DefDatabase<TraitDef>.GetNamedSilentFail("InnerFire");
            if (!Base(trait) || trait.degreeDatas == null || trait.degreeDatas.Count != 1 || trait.degreeDatas[0].degree != 0)
            { reason = "The exact base-package InnerFire degree-0 identity is unavailable."; return false; }
            var mana = DefDatabase<NeedDef>.GetNamedSilentFail("TM_Mana");
            if (!Base(mana) || mana.needClass != typeof(Need_Mana))
            { reason = "The exact native mana definition is unavailable."; return false; }
            if (!Job("TM_ReforgeFirebolt", typeof(JobDriver_CastFirebolt)) || !Job("TM_ReforgeFireball", typeof(JobDriver_CastFireball))
                || !Job("TM_ReforgeFireclaw", typeof(JobDriver_CastFireball)) || !Job("TM_ReforgeInnerFire", typeof(JobDriver_CastInnerFire))
                || !Job("TM_ReforgeCrown", typeof(JobDriver_CastCrown))
                || !Job("TM_ReforgeFireMageAssessment", typeof(JobDriver_FireMageAssessment))
                || !Projectile("TM_ReforgeFireboltProjectile", typeof(Projectile_Firebolt), 80f, "TM_ReforgeFireboltDamage")
                || !Projectile("TM_ReforgeFireballProjectile", typeof(Projectile_Fireball), 20f, "TM_ReforgeFireballDamage")
                || !Projectile("TM_ReforgeFireclawProjectile", typeof(Projectile_Fireclaw), 200f, "TM_ReforgeFireclawDamage", true)
                || !Thing("TM_ReforgeFireballExplosion", typeof(Explosion_Fireball)) || !Thing("TM_ReforgeFireclawExplosion", typeof(Explosion_Fireclaw))
                || !Thing("TM_ReforgeFireclawController", typeof(FireclawController))
                || !Damage("TM_ReforgeFireboltDamage", typeof(DamageWorker_Flame), false)
                || !Damage("TM_ReforgeFireballDamage", typeof(DamageWorker_Fireball), true)
                || !Damage("TM_ReforgeFireclawDamage", typeof(DamageWorker_Fireclaw), true)
                || !Damage("TM_ReforgeCrownDamage", typeof(DamageWorker_Crown), false)
                || !Damage("TM_ReforgeEmberWritBurn", typeof(DamageWorker_AddInjury), false)
                || !Hediff("TM_ReforgeInnerFireSourceV1", typeof(Hediff_InnerFireSource)))
            { reason = "An owned Fire Mage job, effect or damage definition differs from the approved contract."; return false; }
            if (!Hediff("TM_ReforgeInnerFireRecipientV1", typeof(Hediff_InnerFireRecipient)))
            { reason = "The owned Inner Fire recipient definition differs from the approved contract."; return false; }
            var silver = DefDatabase<ThingDef>.GetNamedSilentFail("Silver");
            if (silver == null || silver != ThingDefOf.Silver || silver.modContentPack?.PackageId != "ludeon.rimworld" || silver.BaseMarketValue != 1f)
            { reason = "The assessment input descriptor requires vanilla Silver at value 1."; return false; }
            if (!FireMageRaidEnvelope.Loaded)
            { reason = "The scoped tribal raid definitions differ from the approved contract."; return false; }
            reason = null; return true;
        }
        internal static bool NativePawn(Pawn p)
        {
            var c = InnerFireSourceCast.Comp(p); var n = p?.needs?.TryGetNeed<Need_Mana>();
            return NativeBody(p)
                && c != null && c.parent == p && p.GetCompAbilityUserMagic() == c && n != null && n.GetType() == typeof(Need_Mana)
                && c.MagicData?.MagicPawn == p
                && n.def == DefDatabase<NeedDef>.GetNamedSilentFail("TM_Mana");
        }
        internal static bool NativeBody(Pawn p)
        {
            return p?.def != null && p.def == ThingDefOf.Human && p.def == DefDatabase<ThingDef>.GetNamedSilentFail("Human")
                && p.def.modContentPack?.PackageId == "ludeon.rimworld" && p.RaceProps?.Humanlike == true && p.RaceProps.body == BodyDefOf.Human
                && p.ageTracker != null && p.ageTracker.AgeBiologicalYears >= 13 && !TM_Calc.IsUndead(p) && !TM_Calc.IsPolymorphed(p)
                && !TM_Calc.IsSpirit(p) && p.health?.hediffSet?.HasHediff(TorannMagicDefOf.TM_ShapeshiftHD) != true;
        }
    }
}
#endif
