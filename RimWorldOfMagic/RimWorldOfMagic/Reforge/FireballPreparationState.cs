#if RW17
using System;
using Verse;
using Verse.AI;
namespace TorannMagic.Reforge
{
    internal enum FireballPreparationStatus { Preparing = 1, Dispatching = 2, Launched = 3, Canceled = 4, Faulted = 5 }
    internal enum FireballCastKind { Invalid = 0, Fireball = 1, Fireclaw = 2 }
    // One current/last generation only. An unpaid cancellation never consumes a paid sequence.
    internal sealed class FireballPreparationState : IExposable
    {
        int schema = 2, castKind = 1, status = 1, jobId, startTick, startDowned, targetKind;
        IntVec3 targetCell = IntVec3.Invalid;
        long generation, paidSequence;
        string pawnId, lineageId, registrationId, familyId, providerId, providerVersion;
        Pawn caster;
        Thing target;
        Map map;
        IntVec3 source;
        Projectile candidate;
        bool invalid, referencesReady = true;
        public FireballPreparationState() { }
        internal long Generation => generation;
        internal long PaidSequence => paidSequence;
        internal int StartTick => startTick;
        internal LocalTargetInfo Target => targetKind == 1 ? new LocalTargetInfo(target) : new LocalTargetInfo(targetCell);
        internal bool Location => targetKind == 2;
        internal Map Map => map;
        internal IntVec3 Source => source;
        internal bool StartedDowned => startDowned == 1;
        internal FireballPreparationStatus Status => (FireballPreparationStatus)status;
        internal Projectile Candidate => candidate;
        internal FireballCastKind Kind => !invalid && ((schema == 1 && castKind == 1) || (schema == 2 && (castKind == 1 || castKind == 2)))
            ? (FireballCastKind)castKind : FireballCastKind.Invalid;
        internal int Duration => Kind == FireballCastKind.Fireball ? 90 : Kind == FireballCastKind.Fireclaw ? 60 : 0;
        internal string JobName => Kind == FireballCastKind.Fireball ? "TM_ReforgeFireball" : Kind == FireballCastKind.Fireclaw ? "TM_ReforgeFireclaw" : null;
        internal bool CandidateMatches(Projectile value) => value != null && (Kind == FireballCastKind.Fireball
            ? value.GetType() == typeof(Projectile_Fireball) && value.def == DefDatabase<ThingDef>.GetNamedSilentFail("TM_ReforgeFireballProjectile")
            : Kind == FireballCastKind.Fireclaw && value.GetType() == typeof(Projectile_Fireclaw) && value.def == DefDatabase<ThingDef>.GetNamedSilentFail("TM_ReforgeFireclawProjectile"));
        internal bool Matches(CareerProviderBinding b) => Kind != FireballCastKind.Invalid && b != null && b.IsValid
            && (candidate == null || CandidateMatches(candidate))
            && generation > 0 && paidSequence > 0 && jobId >= 0 && startTick >= 0 && startTick <= int.MaxValue - 1200 - Duration
            && source.IsValid && ((targetKind == 1 && targetCell == IntVec3.Invalid) || (targetKind == 2 && targetCell.IsValid && startDowned == 0 && target == null)) && (startDowned == 0 || startDowned == 1) && status >= 1 && status <= 5
            && ProgressionLedger.Key(pawnId) && lineageId == b.LineageId && registrationId == b.RegistrationId
            && familyId == "InnerFire" && familyId == b.FamilyId && providerId == b.ProviderId && providerVersion == b.ProviderVersion;
        internal bool Owns(Pawn pawn, Job job, long key) => referencesReady && pawn == caster && pawnId == pawn?.GetUniqueLoadID()
            && key == generation && job != null && job.loadID == jobId && SameTarget(job.targetA)
            && Kind != FireballCastKind.Invalid && job.def?.defName == JobName && job.def.driverClass == typeof(JobDriver_CastFireball);
        internal bool SameTarget(LocalTargetInfo other) => targetKind == 1 ? other.HasThing && other.Thing == target : !other.HasThing && other.Cell == targetCell;
        internal static FireballPreparationState Create(Pawn pawn, LocalTargetInfo selected, Job job, long generation, long paidSequence, CareerProviderBinding b, int tick)
            => CreateFor(FireballCastKind.Fireball, pawn, selected, job, generation, paidSequence, b, tick);
        internal static FireballPreparationState CreateFor(FireballCastKind kind, Pawn pawn, LocalTargetInfo selected, Job job, long generation, long paidSequence, CareerProviderBinding b, int tick)
            => new FireballPreparationState { castKind = (int)kind, caster = pawn, pawnId = pawn.GetUniqueLoadID(), target = selected.Thing, targetCell = selected.HasThing ? IntVec3.Invalid : selected.Cell, targetKind = selected.HasThing ? 1 : 2, jobId = job.loadID,
                generation = generation, paidSequence = paidSequence, map = pawn.Map, source = pawn.Position, startTick = tick,
                startDowned = selected.Thing is Pawn p && p.Downed ? 1 : 0, lineageId = b.LineageId, registrationId = b.RegistrationId,
                familyId = b.FamilyId, providerId = b.ProviderId, providerVersion = b.ProviderVersion };
        internal void Cancel() { if (status == 1) status = 4; }
        internal void Dispatch() { if (status != 1) throw new InvalidOperationException("Preparation already retired"); status = 2; }
        internal void RecordCandidate(Projectile value)
        { if (status != 2 || candidate != null || !CandidateMatches(value)) throw new InvalidOperationException("Invalid dispatch candidate"); candidate = value; }
        internal void Finish(bool success) { if (status == 2) status = success ? 3 : 5; }
        internal static void RevokeAndClean(Projectile bolt)
        {
            if (bolt == null) return;
            if (bolt is Projectile_Fireball ball) ball.RevokeOwned();
            else if (bolt is Projectile_Fireclaw claw) claw.RevokeOwned();
            else return;
            try { if (!bolt.Destroyed) bolt.Destroy(DestroyMode.Vanish); } catch { /* Authority is already irrevocably gone. */ }
        }
        public void ExposeData()
        {
            ReforgeScalar.Flag(ref invalid, "invalid");
            ReforgeScalar.Look(ref schema, "schema", 0, ref invalid);
            if (schema == 2) ReforgeScalar.Look(ref castKind, "castKind", 0, ref invalid);
            else if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                castKind = 1;
                if (schema != 1 || Scribe.loader.curXmlParent.SelectNodes("castKind").Count != 0) invalid = true;
            }
            ReforgeScalar.Look(ref generation, "generation", -1L, ref invalid);
            ReforgeScalar.Look(ref paidSequence, "paidSequence", -1L, ref invalid);
            ReforgeScalar.Look(ref jobId, "jobId", -1, ref invalid);
            ReforgeScalar.Look(ref startTick, "startTick", -1, ref invalid);
            ReforgeScalar.Look(ref startDowned, "startDowned", -1, ref invalid);
            ReforgeScalar.Look(ref status, "status", -1, ref invalid);
            ReforgeScalar.Look(ref targetKind, "targetKind", -1, ref invalid);
            foreach (var name in new[] { "caster", "target", "targetCell", "map", "source" })
                if (Scribe.mode == LoadSaveMode.LoadingVars)
                {
                    var nodes = Scribe.loader.curXmlParent.SelectNodes(name);
                    if (nodes.Count != 1 || nodes[0].Attributes?["IsNull"] != null || nodes[0].ChildNodes.Count != 1
                        || nodes[0].FirstChild.NodeType != System.Xml.XmlNodeType.Text
                        || ((status == 1 || status == 2) && nodes[0].InnerText == "null" && (name != "target" || targetKind == 1))) invalid = true;
                }
            ReforgeScalar.Text(ref pawnId, "pawnId", false, ref invalid);
            ReforgeScalar.Text(ref lineageId, "lineageId", false, ref invalid);
            ReforgeScalar.Text(ref registrationId, "registrationId", false, ref invalid);
            ReforgeScalar.Text(ref familyId, "familyId", false, ref invalid);
            ReforgeScalar.Text(ref providerId, "providerId", false, ref invalid);
            ReforgeScalar.Text(ref providerVersion, "providerVersion", false, ref invalid);
            Scribe_References.Look(ref caster, "caster"); Scribe_References.Look(ref target, "target"); Scribe_References.Look(ref map, "map");
            Scribe_Values.Look(ref targetCell, "targetCell", IntVec3.Invalid, true);
            Scribe_Values.Look(ref source, "source", IntVec3.Invalid, true);
            if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                if (Scribe.loader.curXmlParent.SelectSingleNode("targetCell")?.InnerText != targetCell.ToString()
                    || Scribe.loader.curXmlParent.SelectSingleNode("source")?.InnerText != source.ToString()) invalid = true;
                referencesReady = false;
                var nodes = Scribe.loader.curXmlParent.SelectNodes("candidate");
                if (nodes.Count > 1 || (nodes.Count == 1 && (nodes[0].Attributes?["IsNull"] != null
                    || nodes[0].ChildNodes.Count != 1 || nodes[0].FirstChild.NodeType != System.Xml.XmlNodeType.Text))) invalid = true;
            }
            Scribe_References.Look(ref candidate, "candidate");
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                referencesReady = true;
                if (startTick > FireboltHitDescriptor.Now || ((status == 1 || status == 2)
                    && (caster == null || map == null || (targetKind == 1 && target == null) || (targetKind == 2 && !targetCell.InBounds(map)) || !source.InBounds(map) || pawnId != caster.GetUniqueLoadID()))) invalid = true;
                // Interrupted callback-stack saves never promote or resume a launch.
                if (status == 2 || (invalid && candidate != null)) { RevokeAndClean(candidate); if (status == 2) status = 5; }
            }
        }
    }
}
#endif
