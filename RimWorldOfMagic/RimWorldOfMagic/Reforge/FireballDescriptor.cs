#if RW17
using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml;
using Verse;
namespace TorannMagic.Reforge
{
    // Both envelopes are effect-local. The explosion has its own identity and does
    // not retain a reference to the completed projectile or poison its pawn career.
    internal sealed class FireballDescriptor : IExposable
    {
        private int schema = 1, invalid, kind, consumed, started, interrupted, launchTick, emissionTick = -1, core, passive;
        private long paidSequence, preparationGeneration;
        private float equipmentFactor = 1f;
        internal bool Paid => schema == 2 || schema == 3;
        private Pawn caster;
        private string effectId, projectileId, casterId, lineageId, registrationId, familyId, providerId, providerVersion;
        private List<string> attempts = new List<string>();
        private bool ready = true, savingInterrupted;
        internal Pawn Caster => caster;
        internal bool Started => started != 0;
        internal int Passive => passive;
        private static bool ThingId(string id) => ProgressionLedger.Key(id) && id.StartsWith("Thing_", StringComparison.Ordinal)
            && id.Length > 7 && id[id.Length - 1] >= '0' && id[id.Length - 1] <= '9' && !id.Any(char.IsWhiteSpace);
        internal int Nominal => FireMageEquipment.NativeDamage((core == 0 ? 20f : core == 1 ? 40f : core == 2 ? 48f : 56f) * equipmentFactor);
        public FireballDescriptor() { }
        internal static FireballDescriptor Disabled() => new FireballDescriptor { invalid = 1, consumed = 1 };
        internal static FireballDescriptor Create(Projectile_Fireball projectile, Pawn pawn, CareerProviderBinding binding, int coreRank, int passiveRank)
            => new FireballDescriptor { caster = pawn, casterId = pawn.GetUniqueLoadID(), effectId = projectile.GetUniqueLoadID(),
                projectileId = projectile.GetUniqueLoadID(), lineageId = binding.LineageId, registrationId = binding.RegistrationId,
                familyId = binding.FamilyId, providerId = binding.ProviderId, providerVersion = binding.ProviderVersion,
                launchTick = FireboltHitDescriptor.Now, core = coreRank, passive = passiveRank };
        internal static FireballDescriptor CreatePaid(Projectile_Fireball p, Pawn pawn, CareerProviderBinding binding, int core, int passive, long sequence, long generation, float equipment = 1f)
        {
            var value = Create(p, pawn, binding, core, passive);
            value.schema = FireMageGameplay.IsProductionIdentity(binding.RegistrationId, binding.ProviderId, binding.ProviderVersion) ? 3 : 2;
            value.equipmentFactor = value.schema == 3 ? equipment : 1f;
            value.paidSequence = sequence; value.preparationGeneration = generation; return value;
        }
        internal FireballDescriptor ForExplosion(Explosion_Fireball explosion) => new FireballDescriptor {
            schema = schema, paidSequence = paidSequence, preparationGeneration = preparationGeneration, equipmentFactor = equipmentFactor,
            kind = 1, caster = caster, casterId = casterId, effectId = explosion.GetUniqueLoadID(), projectileId = projectileId,
            lineageId = lineageId, registrationId = registrationId, familyId = familyId, providerId = providerId,
            providerVersion = providerVersion, launchTick = launchTick, emissionTick = FireboltHitDescriptor.Now, core = core, passive = passive };
        internal void Consume() { consumed = 1; }
        internal void Start() { started = 1; }
        internal void Disable() { invalid = 1; consumed = 1; }
        private bool Scalars => (schema == 1 || ((schema == 2 || schema == 3) && paidSequence > 0 && preparationGeneration > 0))
            && (schema == 3 ? FireMageGameplay.IsProductionIdentity(registrationId, providerId, providerVersion) && FireMageEquipment.ValidSnapshot(equipmentFactor)
                : !FireMageGameplay.IsProductionIdentity(registrationId, providerId, providerVersion) && equipmentFactor == 1f)
            && invalid == 0 && interrupted == 0 && (kind == 0 || kind == 1)
            && (consumed == 0 || consumed == 1) && (started == 0 || started == 1)
            && launchTick >= 0 && launchTick <= FireboltHitDescriptor.Now && core >= 0 && core <= 3 && passive >= 0 && passive <= 5
            && (kind == 0 ? emissionTick == -1 && started == 0 && effectId == projectileId && attempts?.Count == 0
                : emissionTick >= launchTick && emissionTick <= FireboltHitDescriptor.Now)
            && familyId == "InnerFire" && new[] { effectId, projectileId, casterId, lineageId, registrationId, providerId, providerVersion }.All(ProgressionLedger.Key)
            && attempts != null && attempts.Count <= 4096 && attempts.All(ThingId) && attempts.Distinct().Count() == attempts.Count;
        internal bool OwnerMatches()
        {
            if (!ready || !Scalars || !FireboltHitDescriptor.Living(caster) || caster.GetUniqueLoadID() != casterId) return false;
            var archive = PawnCareerRepository.TryGet(caster); var binding = archive?.Binding;
            return archive != null && archive.IsValid && FireMageGameplay.EffectOwnerCurrent(caster, archive) && archive.OriginalPawnId == casterId
                && archive.Ledger.ActiveFamilyId == familyId && binding != null && binding.IsValid
                && binding.LineageId == lineageId && binding.RegistrationId == registrationId && binding.FamilyId == familyId
                && binding.ProviderId == providerId && binding.ProviderVersion == providerVersion;
        }
        internal bool ProjectileMatches(Projectile_Fireball p) => kind == 0 && consumed == 0 && OwnerMatches()
            && p != null && !p.Destroyed && p.Spawned && p.Map == caster.Map && p.Launcher == caster && p.GetUniqueLoadID() == effectId
            && p.def == DefDatabase<ThingDef>.GetNamedSilentFail("TM_ReforgeFireballProjectile") && p.def.thingClass == typeof(Projectile_Fireball)
            && p.def.projectile != null && p.def.projectile.speed == 20f && !p.def.projectile.flyOverhead
            && p.def.projectile.explosionRadius == 0f && p.def.projectile.damageDef == DefDatabase<DamageDef>.GetNamedSilentFail("TM_ReforgeFireballDamage");
        internal bool ExplosionMatches(Explosion_Fireball e, bool requireStarted) => kind == 1 && consumed == 0 && (!requireStarted || started == 1)
            && OwnerMatches() && e != null && !e.Destroyed && e.Spawned && e.Map == caster.Map && e.GetUniqueLoadID() == effectId
            && e.def == DefDatabase<ThingDef>.GetNamedSilentFail("TM_ReforgeFireballExplosion") && e.def.thingClass == typeof(Explosion_Fireball)
            && e.damType == DefDatabase<DamageDef>.GetNamedSilentFail("TM_ReforgeFireballDamage")
            && e.damType.workerClass == typeof(DamageWorker_Fireball) && e.damType.isExplosive
            && e.radius == 3.6f && e.damAmount == Nominal && e.armorPenetration == 0f && e.damageFalloff && e.chanceToStartFire == .1f
            && e.propagationSpeed == 1f && e.instigator == caster && e.weapon == null
            && e.projectile == DefDatabase<ThingDef>.GetNamedSilentFail("TM_ReforgeFireballProjectile")
            && !e.applyDamageToExplosionCellsNeighbors && !e.affectedAngle.HasValue && !e.needLOSToCell1.HasValue && !e.needLOSToCell2.HasValue
            && e.excludeRadius == 0f && e.overrideCells == null && e.flammabilityChanceCurve == null
            && e.preExplosionSpawnThingDef == null && e.preExplosionSpawnChance == 0f && e.preExplosionSpawnThingCount == 1
            && e.postExplosionSpawnThingDef == null && e.postExplosionSpawnThingDefWater == null && e.postExplosionSpawnChance == 0f && e.postExplosionSpawnThingCount == 1
            && !e.postExplosionGasType.HasValue && e.postExplosionGasAmount == 255 && !e.postExplosionGasRadiusOverride.HasValue
            && e.preExplosionSpawnSingleThingDef == null && e.postExplosionSpawnSingleThingDef == null;
        internal bool Claim(Thing victim)
        {
            if (!Scalars || victim == null || victim.thingIDNumber <= 0) { Disable(); return false; }
            string id = victim.GetUniqueLoadID();
            if (!ThingId(id)) { Disable(); return false; }
            if (attempts.Contains(id)) return false;
            if (attempts.Count >= 4096) { Disable(); return false; }
            attempts.Add(id); return true;
        }
        private static int I(XmlNode n, string name) => FireboltHitDescriptor.Integer(n, name);
        private static string S(XmlNode n, string name) => FireboltHitDescriptor.Text(n, name);
        private static void Validate(XmlNode n, int expectedKind)
        {
            if (n.Attributes?["IsNull"] != null || (I(n,"schema") != 1 && I(n,"schema") != 2 && I(n,"schema") != 3) || I(n,"invalid") != 0 || I(n,"kind") != expectedKind
                || I(n,"interrupted") != 0 || I(n,"core") < 0 || I(n,"core") > 3 || I(n,"passive") < 0 || I(n,"passive") > 5
                || I(n,"launchTick") < 0 || (I(n,"consumed") != 0 && I(n,"consumed") != 1)
                || (I(n,"started") != 0 && I(n,"started") != 1) || S(n,"familyId") != "InnerFire" || S(n,"caster") == "null") throw new FormatException();
            if (I(n,"schema") >= 2 && (!long.TryParse(S(n,"paidSequence"), out long sequence) || sequence <= 0
                || !long.TryParse(S(n,"preparationGeneration"), out long generation) || generation <= 0)) throw new FormatException();
            if (I(n,"schema") == 3) FireMageEquipment.ReadSnapshot(n);
            else if (n.SelectNodes("equipmentFactor").Count != 0) throw new FormatException();
            foreach (string name in new[] { "effectId", "projectileId", "casterId", "lineageId", "registrationId", "providerId", "providerVersion" }) S(n,name);
            I(n,"emissionTick");
            var collections = n.SelectNodes("attempts");
            if (collections.Count != 1 || collections[0].Attributes?["IsNull"] != null || collections[0].ChildNodes.Count > 4096) throw new FormatException();
            var ids = new HashSet<string>();
            foreach (XmlNode item in collections[0].ChildNodes)
            {
                if (item.Name != "li" || item.Attributes?["IsNull"] != null || item.ChildNodes.Count != 1 || item.FirstChild.NodeType != XmlNodeType.Text
                    || !ThingId(item.InnerText) || !ids.Add(item.InnerText)) throw new FormatException();
            }
            // Native damagedThings may discard destroyed/unresolved refs after loading.
            // Stable owned attempts remain authoritative even when those refs disappear.
            var native = n.ParentNode.SelectNodes("damagedThings");
            if (expectedKind == 1 && native.Count > 1) throw new FormatException();
            if (expectedKind == 1 && native.Count == 1 && native[0].Attributes?["IsNull"] == null)
            {
                var seen = new HashSet<string>();
                foreach (XmlNode item in native[0].ChildNodes)
                {
                    if (item.Name != "li" || item.Attributes?["IsNull"] != null || item.ChildNodes.Count != 1
                        || item.FirstChild.NodeType != XmlNodeType.Text) throw new FormatException();
                    // Native reference Scribe omits destroyed things as literal null.
                    // Several destroyed recipients may share this placeholder; owned
                    // stable attempts still retain their distinct original identities.
                    if (item.InnerText == "null") continue;
                    if (!ids.Contains(item.InnerText) || !seen.Add(item.InnerText)) throw new FormatException();
                }
            }
        }
        internal static void Expose(ref FireballDescriptor value, int expectedKind, bool dispatching)
        {
            const string node = "TM_ReforgeFireball";
            if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                value = null;
                try
                {
                    var nodes = Scribe.loader.curXmlParent.SelectNodes(node);
                    if (nodes.Count != 1) throw new FormatException();
                    Validate(nodes[0], expectedKind);
                    Scribe_Deep.Look(ref value, node);
                }
                catch (FormatException) { value = Disabled(); value.kind = expectedKind; }
            }
            else if (Scribe.mode == LoadSaveMode.Saving)
            {
                if (value == null) { value = Disabled(); value.kind = expectedKind; }
                value.savingInterrupted = dispatching;
                try { Scribe_Deep.Look(ref value, node); }
                finally { value.savingInterrupted = false; }
            }
        }
        public void ExposeData()
        {
            Scribe_Values.Look(ref schema,"schema",0,true); Scribe_Values.Look(ref invalid,"invalid",0,true);
            if (schema >= 2) { Scribe_Values.Look(ref paidSequence,"paidSequence",0L,true); Scribe_Values.Look(ref preparationGeneration,"preparationGeneration",0L,true); }
            if (schema == 3) Scribe_Values.Look(ref equipmentFactor,"equipmentFactor",0f,true);
            Scribe_Values.Look(ref kind,"kind",0,true); Scribe_Values.Look(ref consumed,"consumed",0,true); Scribe_Values.Look(ref started,"started",0,true);
            int marker = savingInterrupted ? 1 : interrupted;
            Scribe_Values.Look(ref marker,"interrupted",0,true);
            if (Scribe.mode == LoadSaveMode.LoadingVars) interrupted = marker;
            Scribe_Values.Look(ref launchTick,"launchTick",0,true); Scribe_Values.Look(ref emissionTick,"emissionTick",-1,true);
            Scribe_Values.Look(ref core,"core",0,true); Scribe_Values.Look(ref passive,"passive",0,true);
            Scribe_Values.Look(ref effectId,"effectId",null,true); Scribe_Values.Look(ref projectileId,"projectileId",null,true);
            Scribe_Values.Look(ref casterId,"casterId",null,true); Scribe_Values.Look(ref lineageId,"lineageId",null,true);
            Scribe_Values.Look(ref registrationId,"registrationId",null,true); Scribe_Values.Look(ref familyId,"familyId",null,true);
            Scribe_Values.Look(ref providerId,"providerId",null,true); Scribe_Values.Look(ref providerVersion,"providerVersion",null,true);
            Scribe_Collections.Look(ref attempts,"attempts",LookMode.Value); Scribe_References.Look(ref caster,"caster");
            if (Scribe.mode == LoadSaveMode.LoadingVars) ready = false;
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                ready = true;
                if (!Scalars || caster == null || caster.GetUniqueLoadID() != casterId || (kind == 1 && started != 1)) Disable();
            }
        }
    }
}
#endif
