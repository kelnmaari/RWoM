#if RW17
using System;
using Verse;
using Verse.AI;
namespace TorannMagic.Reforge
{
    internal enum FireboltPreparationStatus { Preparing = 1, Dispatching = 2, Launched = 3, Canceled = 4, Faulted = 5 }
    // One current/last generation only. An unpaid cancellation never consumes a paid sequence.
    internal sealed class FireboltPreparationState : IExposable
    {
        int schema = 1, status = 1, jobId, startTick, startDowned;
        long generation, paidSequence;
        string pawnId, lineageId, registrationId, familyId, providerId, providerVersion;
        Pawn caster;
        Thing target;
        Map map;
        IntVec3 source;
        Projectile_Firebolt candidate;
        bool invalid, referencesReady = true;
        public FireboltPreparationState() { }
        internal long Generation => generation;
        internal long PaidSequence => paidSequence;
        internal int StartTick => startTick;
        internal Thing Target => target;
        internal Map Map => map;
        internal IntVec3 Source => source;
        internal bool StartedDowned => startDowned == 1;
        internal FireboltPreparationStatus Status => (FireboltPreparationStatus)status;
        internal Projectile_Firebolt Candidate => candidate;
        internal bool Matches(CareerProviderBinding b) => !invalid && schema == 1 && b != null && b.IsValid
            && generation > 0 && paidSequence > 0 && jobId >= 0 && startTick >= 0 && startTick <= int.MaxValue - 300
            && source.IsValid && (startDowned == 0 || startDowned == 1) && status >= 1 && status <= 5
            && ProgressionLedger.Key(pawnId) && lineageId == b.LineageId && registrationId == b.RegistrationId
            && familyId == "InnerFire" && familyId == b.FamilyId && providerId == b.ProviderId && providerVersion == b.ProviderVersion;
        internal bool Owns(Pawn pawn, Job job, long key) => referencesReady && pawn == caster && pawnId == pawn?.GetUniqueLoadID()
            && key == generation && job != null && job.loadID == jobId && job.targetA.Thing == target
            && job.def?.defName == "TM_ReforgeFirebolt" && job.def.driverClass == typeof(JobDriver_CastFirebolt);
        internal static FireboltPreparationState Create(Pawn pawn, Thing target, Job job, long generation, long paidSequence, CareerProviderBinding b, int tick)
            => new FireboltPreparationState { caster = pawn, pawnId = pawn.GetUniqueLoadID(), target = target, jobId = job.loadID,
                generation = generation, paidSequence = paidSequence, map = pawn.Map, source = pawn.Position, startTick = tick,
                startDowned = target is Pawn p && p.Downed ? 1 : 0, lineageId = b.LineageId, registrationId = b.RegistrationId,
                familyId = b.FamilyId, providerId = b.ProviderId, providerVersion = b.ProviderVersion };
        internal void Cancel() { if (status == 1) status = 4; }
        internal void Dispatch() { if (status != 1) throw new InvalidOperationException("Preparation already retired"); status = 2; }
        internal void RecordCandidate(Projectile_Firebolt value)
        { if (status != 2 || candidate != null || value == null) throw new InvalidOperationException("Invalid dispatch candidate"); candidate = value; }
        internal void Finish(bool success) { if (status == 2) status = success ? 3 : 5; }
        internal static void RevokeAndClean(Projectile_Firebolt bolt)
        {
            if (bolt == null) return;
            bolt.RevokeOwned();
            try { if (!bolt.Destroyed) bolt.Destroy(DestroyMode.Vanish); } catch { /* Authority is already irrevocably gone. */ }
        }
        public void ExposeData()
        {
            ReforgeScalar.Flag(ref invalid, "invalid");
            ReforgeScalar.Look(ref schema, "schema", 0, ref invalid);
            ReforgeScalar.Look(ref generation, "generation", -1L, ref invalid);
            ReforgeScalar.Look(ref paidSequence, "paidSequence", -1L, ref invalid);
            ReforgeScalar.Look(ref jobId, "jobId", -1, ref invalid);
            ReforgeScalar.Look(ref startTick, "startTick", -1, ref invalid);
            ReforgeScalar.Look(ref startDowned, "startDowned", -1, ref invalid);
            ReforgeScalar.Look(ref status, "status", -1, ref invalid);
            foreach (var name in new[] { "caster", "target", "map", "source" })
                if (Scribe.mode == LoadSaveMode.LoadingVars)
                {
                    var nodes = Scribe.loader.curXmlParent.SelectNodes(name);
                    if (nodes.Count != 1 || nodes[0].Attributes?["IsNull"] != null || nodes[0].ChildNodes.Count != 1
                        || nodes[0].FirstChild.NodeType != System.Xml.XmlNodeType.Text
                        || ((status == 1 || status == 2) && nodes[0].InnerText == "null")) invalid = true;
                }
            ReforgeScalar.Text(ref pawnId, "pawnId", false, ref invalid);
            ReforgeScalar.Text(ref lineageId, "lineageId", false, ref invalid);
            ReforgeScalar.Text(ref registrationId, "registrationId", false, ref invalid);
            ReforgeScalar.Text(ref familyId, "familyId", false, ref invalid);
            ReforgeScalar.Text(ref providerId, "providerId", false, ref invalid);
            ReforgeScalar.Text(ref providerVersion, "providerVersion", false, ref invalid);
            Scribe_References.Look(ref caster, "caster"); Scribe_References.Look(ref target, "target"); Scribe_References.Look(ref map, "map");
            Scribe_Values.Look(ref source, "source", IntVec3.Invalid, true);
            if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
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
                    && (caster == null || target == null || map == null || !source.InBounds(map) || pawnId != caster.GetUniqueLoadID()))) invalid = true;
                // Interrupted callback-stack saves never promote or resume a launch.
                if (status == 2 || (invalid && candidate != null)) { RevokeAndClean(candidate); if (status == 2) status = 5; }
            }
        }
    }
}
#endif
