#if RW17
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml;
using RimWorld;
using Verse;

namespace TorannMagic.Reforge
{
    // Trusted evidence seam only. No live cast, free grant, provider registration,
    // cost/XP callback or campaign authorization is supplied by this adapter.
    internal static class FireboltLaunchAuthority
    {
        internal static bool TryStamp(Projectile_Firebolt projectile, Pawn caster, CareerRegistry registry,
            string processMode, IEnumerable<CareerSelector> selectors)
        {
            if (projectile == null || !FireboltHitDescriptor.Living(caster) || caster.Downed
                || projectile.Launcher != caster || !projectile.Spawned || projectile.Map != caster.Map
                || projectile.thingIDNumber <= 0 || caster.thingIDNumber <= 0) return false;
            var archive = PawnCareerRepository.TryGet(caster);
            if (FireMageGameplay.IsProductionBinding(archive)) return false;
            var decision = CareerAuthority.Resolve(archive, registry, processMode, selectors);
            var family = archive?.Ledger?.GetFamily("InnerFire");
            if (decision.Owner != CareerOwner.Reforge || decision.Reason != CareerAuthorityReason.Ready
                || decision.FamilyId != "InnerFire" || archive.OriginalPawnId != caster.GetUniqueLoadID()
                || family?.Build == null || !family.HasCoreAccess("Core1")) return false;
            return projectile.TryStamp(FireboltHitDescriptor.Create(projectile, caster, archive.Binding,
                family.Build.Rank("Core1"), family.Build.Rank("Passive2")));
        }
    }

    // Uses Verse flight, interception and recipient selection. Verse.Projectile's
    // Impact supplies clamor/effect/destruction only; no Bullet/Classic damage base.
    public sealed class Projectile_Firebolt : Projectile
    {
        private const string Node = "TM_ReforgeFirebolt";
        private FireboltHitDescriptor descriptor;
        private bool committed;
        private bool impacting;
        private bool paidDispatch, paidLaunched;

        // Native shields/interceptors query damage before a victim is known.
        // Report the authorized nominal snapshot only; Controlled Burn is
        // conditional on the eventual real recipient and cannot be pre-applied.
        public override int DamageAmount => committed && descriptor != null && descriptor.Paid == paidDispatch
            && (!paidDispatch || paidLaunched) && descriptor.Matches(this) ? FireMageEquipment.NativeDamage(descriptor.NominalDamage) : 0;

        internal bool TryStamp(FireboltHitDescriptor value)
        {
            if (paidDispatch || committed || descriptor != null || value == null || value.Paid || !value.Matches(this)) return false;
            descriptor = value;
            committed = true;
            return true;
        }
        internal void BeginPaidDispatch()
        {
            if (committed || descriptor != null || paidDispatch) throw new InvalidOperationException("Projectile already owned");
            paidDispatch = true;
        }
        internal bool NativeLaunchMatches(Pawn pawn, IntVec3 source, Thing target)
            => launcher == pawn && origin == source.ToVector3Shifted() && equipment == null && equipmentDef == null && targetCoverDef == null
                && !preventFriendlyFire && !landed && lifetime > 0 && lifetime == ticksToImpact
                // Gen.RandomHorizontalVector samples each horizontal axis independently.
                && Math.Abs(destination.x - target.Position.ToVector3Shifted().x) <= .3001f
                && Math.Abs(destination.z - target.Position.ToVector3Shifted().z) <= .3001f && destination.y == 0f
                && usedTarget.Thing == target && intendedTarget.Thing == target
                && HitFlags == (ProjectileHitFlags.IntendedTarget | ProjectileHitFlags.NonTargetPawns | ProjectileHitFlags.NonTargetWorld);
        internal bool TryStampPaid(PaidFireboltCast.LaunchPlan plan)
        {
            if (!paidDispatch || paidLaunched || committed || descriptor != null || plan == null || !plan.Matches(this, true)) return false;
            var value = plan.CreateDescriptor(this);
            if (!value.Matches(this)) return false;
            descriptor = value; committed = true; return true;
        }
        internal bool PaidSnapshotMatches(PaidFireboltCast.LaunchPlan plan)
            => paidDispatch && !paidLaunched && committed && descriptor != null && descriptor.Paid && descriptor.Matches(this)
                && plan.Matches(this, true);
        internal void FinishPaidLaunch() { paidLaunched = true; }
        // Revoke before cleanup callbacks. The persisted committed latch refuses every future stamp.
        internal void RevokeOwned()
        {
            committed = true;
            if (descriptor == null) descriptor = FireboltHitDescriptor.Disabled();
            else descriptor.Consume();
        }

        protected override void Impact(Thing hitThing, bool blockedByShield = false)
        {
            if (Destroyed || impacting) return;
            impacting = true;
            try { ImpactOwned(hitThing, blockedByShield); }
            finally { impacting = false; }
        }

        private void ImpactOwned(Thing hitThing, bool blockedByShield)
        {
            // Commit before base lifecycle or damage callbacks. Even exceptions,
            // misses and shields cannot retry the original ownership envelope.
            if (descriptor != null && descriptor.Consumed) { base.Impact(hitThing, blockedByShield); return; }
            bool owned = committed && descriptor != null && descriptor.Paid == paidDispatch && (!paidDispatch || paidLaunched) && descriptor.Matches(this);
            if (descriptor != null) descriptor.Consume();
            var caster = descriptor?.Caster;
            var impactMap = Map;
            int tick = FireboltHitDescriptor.Now;
            var damage = DefDatabase<DamageDef>.GetNamedSilentFail("TM_ReforgeFireboltDamage");
            bool eligible = owned && !blockedByShield && hitThing != null && hitThing != caster
                && hitThing.Spawned && !hitThing.Destroyed && hitThing.Map == Map
                && (!(hitThing is Pawn pawn) || !pawn.Dead)
                && damage != null && damage.workerClass == typeof(DamageWorker_Flame);
            base.Impact(hitThing, blockedByShield);
            // Lifecycle callbacks are synchronous mod extension points too.
            if (!eligible || !descriptor.OwnerMatches() || tick != FireboltHitDescriptor.Now || caster.Map != impactMap
                || !hitThing.Spawned || hitThing.Destroyed || hitThing.Map != impactMap || (hitThing is Pawn dead && dead.Dead)) return;
            float amount = descriptor.NominalDamage;
            var victim = hitThing as Pawn;
            if (victim != null && EmberWrit.HasOwnActiveMark(caster, victim, tick)) amount *= 1f + .02f * descriptor.PassiveRank;
            string packetId=GetUniqueLoadID();
            using(var combat=FireMageCombat.Capture(caster,victim,"Firebolt",packetId,0))
            {
                var result = hitThing.TakeDamage(new DamageInfo(damage, amount, 0f, -1f, caster));
                combat?.Complete(result);
                if (victim != null) EmberWrit.OnNativeFireHitWithOrigin(caster, victim, result, tick,packetId);
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                descriptor = null;
                committed = false;
                paidDispatch = paidLaunched = false;
                var parent = Scribe.loader.curXmlParent;
                bool paidInvalid = false;
                var paid = parent.SelectNodes("fireboltPaid"); var finished = parent.SelectNodes("fireboltPaidLaunched");
                if (paid.Count != 0 || finished.Count != 0)
                {
                    paidDispatch = true;
                    try {
                        int final = FireboltHitDescriptor.Integer(parent, "fireboltPaidLaunched");
                        if (FireboltHitDescriptor.Integer(parent, "fireboltPaid") != 1 || (final != 0 && final != 1)) throw new FormatException();
                        paidLaunched = final == 1;
                    } catch (FormatException) { paidInvalid = true; }
                }
                var nodes = parent.SelectNodes(Node);
                var markers = parent.SelectNodes("fireboltCommitted");
                if (nodes.Count == 0 && markers.Count == 0 && !paidDispatch) return;
                committed = true;
                try
                {
                    if (paidInvalid || FireboltHitDescriptor.Integer(parent, "fireboltCommitted") != 1 || nodes.Count != 1) throw new FormatException();
                    FireboltHitDescriptor.Validate(nodes[0]);
                    Scribe_Deep.Look(ref descriptor, Node);
                }
                catch (FormatException) { descriptor = FireboltHitDescriptor.Disabled(); }
            }
            else if (Scribe.mode == LoadSaveMode.Saving && committed)
            {
                int marker = 1;
                Scribe_Values.Look(ref marker, "fireboltCommitted", 0, true);
                if (descriptor == null) descriptor = FireboltHitDescriptor.Disabled();
                Scribe_Deep.Look(ref descriptor, Node);
            }
            if (Scribe.mode == LoadSaveMode.Saving && paidDispatch)
            {
                int paid = 1, final = paidLaunched ? 1 : 0;
                Scribe_Values.Look(ref paid, "fireboltPaid", 0, true); Scribe_Values.Look(ref final, "fireboltPaidLaunched", 0, true);
            }
            if (Scribe.mode == LoadSaveMode.PostLoadInit && ((paidDispatch && !paidLaunched) || (descriptor != null && descriptor.Paid != paidDispatch))) RevokeOwned();
            // Scribe owns deep-object CrossRef/PostLoadInit calls. In particular,
            // never call Scribe_References twice during ResolvingCrossRefs.
        }
    }

    internal sealed class FireboltHitDescriptor : IExposable
    {
        private int schema = 1, invalid, consumed, launchTick, core, passive;
        private long paidSequence, preparationGeneration;
        private float equipmentFactor = 1f;
        private Pawn caster;
        private string projectileId, lineageId, registrationId, familyId, providerId, providerVersion;
        private bool ready = true;
        internal static int Now => Find.TickManager == null ? -1 : Find.TickManager.TicksGame;
        internal static bool Living(Pawn pawn) => pawn != null && !pawn.Dead && !pawn.Destroyed && pawn.Spawned && pawn.Map != null;
        internal Pawn Caster => caster;
        internal bool Paid => schema == 2 || schema == 3;
        internal bool Consumed => consumed != 0;
        internal int PassiveRank => passive;
        internal float NominalDamage => (core == 0 ? 10f : core == 1 ? 20f : core == 2 ? 25f : 30f) * equipmentFactor;
        public FireboltHitDescriptor() { }
        internal static FireboltHitDescriptor Disabled() => new FireboltHitDescriptor { invalid = 1, consumed = 1 };
        internal static FireboltHitDescriptor Create(Projectile projectile, Pawn pawn, CareerProviderBinding binding, int coreRank, int passiveRank)
        {
            return new FireboltHitDescriptor { caster = pawn, projectileId = projectile.GetUniqueLoadID(),
                lineageId = binding.LineageId, registrationId = binding.RegistrationId, familyId = binding.FamilyId,
                providerId = binding.ProviderId, providerVersion = binding.ProviderVersion,
                launchTick = Now, core = coreRank, passive = passiveRank };
        }
        internal void Consume() { consumed = 1; }
        internal static FireboltHitDescriptor CreatePaid(Projectile projectile, Pawn pawn, CareerProviderBinding binding, int core, int passive, long sequence, long generation, float equipment = 1f)
        {
            var value = Create(projectile, pawn, binding, core, passive);
            value.schema = FireMageGameplay.IsProductionIdentity(binding.RegistrationId, binding.ProviderId, binding.ProviderVersion) ? 3 : 2;
            value.equipmentFactor = value.schema == 3 ? equipment : 1f;
            value.paidSequence = sequence; value.preparationGeneration = generation; return value;
        }
        private bool Scalars => (schema == 1 || ((schema == 2 || schema == 3) && paidSequence > 0 && preparationGeneration > 0))
            && (schema == 3 ? FireMageGameplay.IsProductionIdentity(registrationId, providerId, providerVersion) && FireMageEquipment.ValidSnapshot(equipmentFactor)
                : !FireMageGameplay.IsProductionIdentity(registrationId, providerId, providerVersion) && equipmentFactor == 1f)
            && invalid == 0 && (consumed == 0 || consumed == 1)
            && launchTick >= 0 && launchTick <= Now && core >= 0 && core <= 3 && passive >= 0 && passive <= 5
            && familyId == "InnerFire" && new[] { projectileId, lineageId, registrationId, providerId, providerVersion }.All(ProgressionLedger.Key);
        internal bool Matches(Projectile projectile)
        {
            return OwnerMatches() && !Consumed && !projectile.Destroyed && projectile.Spawned
                && projectile.Launcher == caster && projectile.Map == caster.Map && projectile.GetUniqueLoadID() == projectileId
                && projectile.def?.defName == "TM_ReforgeFireboltProjectile" && projectile.def.thingClass == typeof(Projectile_Firebolt);
        }
        internal bool OwnerMatches()
        {
            if (!ready || !Scalars || !Living(caster)) return false;
            var archive = PawnCareerRepository.TryGet(caster);
            var binding = archive?.Binding;
            return archive != null && archive.IsValid && FireMageGameplay.EffectOwnerCurrent(caster, archive) && archive.OriginalPawnId == caster.GetUniqueLoadID()
                && archive.Ledger.ActiveFamilyId == familyId && binding != null && binding.IsValid
                && binding.LineageId == lineageId && binding.RegistrationId == registrationId && binding.FamilyId == familyId
                && binding.ProviderId == providerId && binding.ProviderVersion == providerVersion;
        }

        internal static string Text(XmlNode parent, string name)
        {
            var fields = parent.SelectNodes(name);
            if (fields.Count != 1 || fields[0].Attributes?["IsNull"] != null || fields[0].ChildNodes.Count != 1
                || fields[0].FirstChild.NodeType != XmlNodeType.Text || !ProgressionLedger.Key(fields[0].InnerText)) throw new FormatException();
            return fields[0].InnerText;
        }
        internal static int Integer(XmlNode parent, string name)
        {
            if (!int.TryParse(Text(parent, name), NumberStyles.Integer, CultureInfo.InvariantCulture, out int value)) throw new FormatException();
            return value;
        }
        internal static void Validate(XmlNode node)
        {
            int schema = Integer(node, "schema");
            if (node.Attributes?["IsNull"] != null || (schema != 1 && schema != 2 && schema != 3) || Integer(node, "invalid") != 0) throw new FormatException();
            if (schema >= 2 && (!long.TryParse(Text(node, "paidSequence"), out long sequence) || sequence <= 0
                || !long.TryParse(Text(node, "preparationGeneration"), out long generation) || generation <= 0)) throw new FormatException();
            if (schema == 3) FireMageEquipment.ReadSnapshot(node);
            else if (node.SelectNodes("equipmentFactor").Count != 0) throw new FormatException();
            int core = Integer(node, "core"), passive = Integer(node, "passive"), tick = Integer(node, "launchTick"), consumed = Integer(node, "consumed");
            // The whole Game's clock may still be provisional during LoadingVars.
            // Compare it in PostLoadInit, after references and tick state resolve.
            if (core < 0 || core > 3 || passive < 0 || passive > 5 || tick < 0 || (consumed != 0 && consumed != 1)
                || Text(node, "familyId") != "InnerFire" || Text(node, "caster") == "null") throw new FormatException();
            foreach (string name in new[] { "projectileId", "lineageId", "registrationId", "providerId", "providerVersion" }) Text(node, name);
        }
        public void ExposeData()
        {
            Scribe_Values.Look(ref schema, "schema", 0, true);
            Scribe_Values.Look(ref invalid, "invalid", 0, true);
            Scribe_Values.Look(ref consumed, "consumed", 0, true);
            Scribe_Values.Look(ref launchTick, "launchTick", 0, true);
            Scribe_Values.Look(ref core, "core", 0, true);
            Scribe_Values.Look(ref passive, "passive", 0, true);
            if (schema >= 2) { Scribe_Values.Look(ref paidSequence, "paidSequence", 0L, true); Scribe_Values.Look(ref preparationGeneration, "preparationGeneration", 0L, true); }
            if (schema == 3) Scribe_Values.Look(ref equipmentFactor, "equipmentFactor", 0f, true);
            Scribe_Values.Look(ref projectileId, "projectileId", null, true);
            Scribe_Values.Look(ref lineageId, "lineageId", null, true);
            Scribe_Values.Look(ref registrationId, "registrationId", null, true);
            Scribe_Values.Look(ref familyId, "familyId", null, true);
            Scribe_Values.Look(ref providerId, "providerId", null, true);
            Scribe_Values.Look(ref providerVersion, "providerVersion", null, true);
            Scribe_References.Look(ref caster, "caster");
            if (Scribe.mode == LoadSaveMode.LoadingVars) ready = false;
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                ready = true;
                if (!Scalars || caster == null) { invalid = 1; consumed = 1; }
            }
        }
    }
}
#endif
