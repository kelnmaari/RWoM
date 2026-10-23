#if RW17
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml;
using Verse;

namespace TorannMagic.Reforge
{
    internal enum PriestBarrierKind { Ward, Vigil }

    // Finite dormant mechanics ONLY. The future caller must authenticate canonical
    // archive membership, source owner and paid receipt on every invocation. Neither
    // Create, a saved binding nor Candidate establishes production authority.
    internal sealed class PriestBarrierPool : IExposable
    {
        const string Profile = "Priest.tree.v1";
        const int CandidateLimit = 64;
        int schema = 1, kind = -1, rank = -1, sanctuaryRank = -1;
        int casterId = -1, mapId = -1, commitTick = -1, expiryTick = -1, lastObservedTick = -1;
        long castIdentity;
        float originalCapacity, remaining;
        string lineageId, registrationId, familyId, providerId, providerVersion, profile;
        bool invalid, ended, busy, referencesReady = true, parsed = true;
        Pawn caster;
        Map map;
        List<Member> cohort = new List<Member>();
        public PriestBarrierPool() { }
        internal float OriginalCapacity => originalCapacity;
        internal float Remaining => remaining;
        internal bool Ended => ended || !IsValid || remaining <= 0f;
        internal IEnumerable<int> CohortIds => cohort == null ? Enumerable.Empty<int>() : cohort.Select(m => m.patientId).ToArray();
        internal bool MatchesCommit(int sourceId,int sourceMapId,Pawn source,Map sourceMap,long identity,CareerProviderBinding binding,int tick,int paidRank,int doctrine,IEnumerable<int> patients)
            =>IsValid && kind==(int)PriestBarrierKind.Ward && casterId==sourceId && mapId==sourceMapId && caster==source && map==sourceMap
                && castIdentity==identity && Matches(binding) && commitTick==tick && rank==paidRank && sanctuaryRank==doctrine
                && patients!=null && CohortIds.SequenceEqual(patients);
        static bool Identity(string value) => SupportCareHistory.Identity(value);
        internal bool MatchesVigilCommit(int sourceId,int sourceMapId,Pawn source,Map sourceMap,long identity,CareerProviderBinding binding,int tick,IEnumerable<int> patients)
            =>IsValid && kind==(int)PriestBarrierKind.Vigil && casterId==sourceId && mapId==sourceMapId && caster==source && map==sourceMap
                && castIdentity==identity && Matches(binding) && commitTick==tick && rank==1 && sanctuaryRank==0
                && patients!=null && CohortIds.SequenceEqual(patients);
        static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        static float Capacity(int k, int r, int s)
            => k == (int)PriestBarrierKind.Ward && r >= 1 && r <= 3 && s >= 0 && s <= 3 ? 15f + 15f * r
                : k == (int)PriestBarrierKind.Vigil && r == 1 && s == 0 ? 100f : 0f;
        int Duration => kind == (int)PriestBarrierKind.Ward ? 900 + 120 * sanctuaryRank : 1500;
        int MaxMembers => kind == (int)PriestBarrierKind.Ward ? 3 : 4;
        internal bool IsValid
        {
            get
            {
                float cap = Capacity(kind, rank, sanctuaryRank);
                if (invalid || schema != 1 || cap <= 0f || originalCapacity != cap || !Finite(remaining)
                    || remaining < 0f || remaining > cap || casterId <= 0 || mapId < 0 || castIdentity <= 0
                    || familyId != "Priest" || profile != Profile || !Identity(lineageId) || !Identity(registrationId)
                    || !Identity(providerId) || !Identity(providerVersion) || commitTick < 0
                    || commitTick > int.MaxValue - Duration || expiryTick != commitTick + Duration
                    || lastObservedTick < commitTick - 1 || !ended && lastObservedTick >= expiryTick
                    || cohort == null || cohort.Count < 1 || cohort.Count > MaxMembers) return false;
                var ids = new HashSet<int>();
                var refs = new HashSet<Pawn>();
                foreach (var m in cohort)
                {
                    if (m == null || !m.Valid || !ids.Add(m.patientId)) return false;
                    if (referencesReady && (m.patient != null && (m.patient.thingIDNumber != m.patientId || !refs.Add(m.patient))
                        || !m.terminal && m.patient == null)) return false;
                }
                return !referencesReady || (caster == null ? ended : caster.thingIDNumber == casterId)
                    && (map == null ? ended : map.uniqueID == mapId);
            }
        }
        static bool BindingValid(CareerProviderBinding b) => b != null && b.IsValid && b.Schema == 1
            && b.FamilyId == "Priest" && Identity(b.LineageId) && Identity(b.RegistrationId)
            && Identity(b.ProviderId) && Identity(b.ProviderVersion);
        bool Matches(CareerProviderBinding b) => BindingValid(b) && lineageId == b.LineageId
            && registrationId == b.RegistrationId && familyId == b.FamilyId
            && providerId == b.ProviderId && providerVersion == b.ProviderVersion;
        static bool Available(Map value) => value != null && Current.Game?.Maps != null
            && Current.Game.Maps.Any(m => ReferenceEquals(m, value));
        static bool Unique(Pawn pawn, Map value) => pawn != null && value?.mapPawns?.AllPawnsSpawned != null
            && value.mapPawns.AllPawnsSpawned.Count(p => ReferenceEquals(p, pawn)) == 1
            && value.mapPawns.AllPawnsSpawned.Count(p => p != null && p.thingIDNumber == pawn.thingIDNumber) == 1;
        bool SourceCurrent() => Available(map) && map.uniqueID == mapId && caster != null
            && caster.thingIDNumber == casterId && casterId > 0 && Unique(caster, map)
            && !caster.Destroyed && !caster.Dead && !caster.Downed && caster.Spawned && caster.health != null
            && ReferenceEquals(caster.Map, map) && caster.Position.InBounds(map);
        bool PatientCurrent(Member m) => !m.terminal && m.patient != null && m.patient.thingIDNumber == m.patientId
            && Unique(m.patient, map) && SupportPatientPolicy.Valid(caster, m.patient, SupportPatientMode.Allied)
            && ReferenceEquals(m.patient.Map, map);

        // Cohort choice is the caller's responsibility. Copy and validate, never
        // discover/enroll replacement patients or obtain arbitrary potency inputs.
        internal static PriestBarrierPool Create(Pawn caster, Map map, IReadOnlyList<Pawn> fixedPatients,
            PriestBarrierKind kind, int rank, int sanctuaryRank, long castIdentity, CareerProviderBinding binding, int commitTick)
        {
            float cap = Capacity((int)kind, rank, sanctuaryRank);
            int duration = kind == PriestBarrierKind.Ward ? 900 + 120 * sanctuaryRank : 1500;
            int max = kind == PriestBarrierKind.Ward ? 3 : 4;
            if (cap <= 0f || !BindingValid(binding) || castIdentity <= 0 || commitTick < 0
                || commitTick > int.MaxValue - duration || fixedPatients == null || fixedPatients.Count < 1
                || fixedPatients.Count > max || caster == null || caster.thingIDNumber <= 0 || map == null || map.uniqueID < 0) return null;
            var result = new PriestBarrierPool { caster = caster, map = map, casterId = caster.thingIDNumber,
                mapId = map.uniqueID, kind = (int)kind, rank = rank, sanctuaryRank = sanctuaryRank,
                castIdentity = castIdentity, commitTick = commitTick, expiryTick = commitTick + duration,
                lastObservedTick = commitTick - 1, originalCapacity = cap, remaining = cap,
                lineageId = binding.LineageId, registrationId = binding.RegistrationId, familyId = binding.FamilyId,
                providerId = binding.ProviderId, providerVersion = binding.ProviderVersion, profile = Profile };
            int count = fixedPatients.Count;
            if (count < 1 || count > max) return null;
            for (int i = 0; i < count; i++)
            {
                var p = fixedPatients[i];
                if (p == null || p.thingIDNumber < 0) return null;
                var member = new Member { patient = p, patientId = p.thingIDNumber };
                if (!result.PatientCurrent(member)) return null;
                result.cohort.Add(member);
            }
            return fixedPatients.Count == count && result.SourceCurrent() && result.IsValid ? result : null;
        }
        internal void Retire() { ended = true; }

        internal sealed class Candidate
        {
            internal readonly PriestBarrierPool Pool;
            internal readonly Pawn Caster;
            internal readonly Map Map;
            internal readonly long CastIdentity;
            internal readonly CareerProviderBinding Binding;
            internal readonly string Profile;
            internal readonly Func<bool> Authority;
            internal Candidate(PriestBarrierPool pool, Pawn caster, Map map, long castIdentity,
                CareerProviderBinding binding, string profile, Func<bool> authority)
            { Pool = pool; Caster = caster; Map = map; CastIdentity = castIdentity; Binding = binding; Profile = profile; Authority = authority; }
        }
        internal sealed class Result
        {
            internal float Absorbed { get; }
            internal float Remainder { get; }
            internal PriestBarrierPool SelectedPool { get; }
            internal Result(float absorbed, float remainder, PriestBarrierPool pool = null)
            { Absorbed = absorbed; Remainder = remainder; SelectedPool = pool; }
        }
        bool Context(Candidate c) => ReferenceEquals(c.Pool, this) && ReferenceEquals(caster, c.Caster)
            && ReferenceEquals(map, c.Map) && castIdentity == c.CastIdentity && profile == c.Profile
            && Matches(c.Binding) && c.Authority != null;
        bool Observe(Candidate c, Pawn patient, int now)
        {
            if (ended || !referencesReady) return false;
            if (!IsValid) { invalid = true; Retire(); return false; }
            if (!Context(c) || !SourceCurrent() || now < commitTick || now < lastObservedTick)
            { Retire(); return false; }
            lastObservedTick = now;
            if (now >= expiryTick) { Retire(); return false; }
            // Conservative: returning to the map/alliance never revives an observed
            // lost fixed member. No replacement, refill or resurrection inference.
            foreach (var m in cohort) if (!m.terminal && !PatientCurrent(m)) m.terminal = true;
            if (cohort.All(m => m.terminal)) { Retire(); return false; }
            return remaining > 0f && cohort.Any(m => ReferenceEquals(m.patient, patient) && PatientCurrent(m));
        }
        sealed class NativeSnapshot
        {
            readonly Pawn pawn;
            readonly int id;
            readonly object health, set, list, def, race, body, faction;
            readonly Map map;
            readonly IntVec3 position;
            internal NativeSnapshot(Pawn p)
            {
                pawn = p; id = p.thingIDNumber; health = p.health; set = p.health?.hediffSet;
                list = p.health?.hediffSet?.hediffs; def = p.def; race = p.def?.race; body = p.def?.race?.body;
                faction = p.Faction; map = p.Map; position = p.Position;
            }
            internal bool Unchanged() => pawn.thingIDNumber == id && ReferenceEquals(pawn.health, health)
                && ReferenceEquals(pawn.health?.hediffSet, set) && ReferenceEquals(pawn.health?.hediffSet?.hediffs, list)
                && ReferenceEquals(pawn.def, def) && ReferenceEquals(pawn.def?.race, race)
                && ReferenceEquals(pawn.def?.race?.body, body) && ReferenceEquals(pawn.Faction, faction)
                && ReferenceEquals(pawn.Map, map) && pawn.Position == position;
        }
        sealed class Snapshot
        {
            internal readonly Candidate candidate;
            internal readonly PriestBarrierPool pool;
            internal readonly Member member;
            readonly NativeSnapshot source, patient;
            readonly NativeSnapshot[] members;
            readonly Member[] cohort;
            readonly Pawn[] patientRefs;
            readonly int[] patientIds;
            readonly bool[] terminal;
            readonly float remaining;
            readonly int observed;
            readonly TickManager clock;
            readonly int tick;
            internal bool denied, authorized;
            internal Snapshot(Candidate c, Pawn p)
            {
                candidate = c; pool = c.Pool; member = pool.cohort.Single(m => ReferenceEquals(m.patient, p));
                source = new NativeSnapshot(pool.caster); patient = new NativeSnapshot(p);
                cohort = pool.cohort.ToArray(); terminal = cohort.Select(m => m.terminal).ToArray();
                patientRefs = cohort.Select(m => m.patient).ToArray(); patientIds = cohort.Select(m => m.patientId).ToArray();
                members = cohort.Select(m => m.patient == null ? null : new NativeSnapshot(m.patient)).ToArray();
                remaining = pool.remaining; observed = pool.lastObservedTick;
                clock = Find.TickManager; tick = clock == null ? 0 : clock.TicksGame;
            }
            internal bool Validate()
            {
                if (denied) return false;
                bool valid = !pool.ended && pool.IsValid && pool.Context(candidate) && pool.SourceCurrent()
                    && pool.remaining == remaining && pool.lastObservedTick == observed && pool.PatientCurrent(member)
                    && source.Unchanged() && patient.Unchanged() && pool.cohort.Count == cohort.Length
                    && ReferenceEquals(clock, Find.TickManager) && (clock == null || clock.TicksGame == tick);
                for (int i = 0; valid && i < cohort.Length; i++)
                    valid = ReferenceEquals(pool.cohort[i], cohort[i]) && cohort[i].terminal == terminal[i]
                        && ReferenceEquals(cohort[i].patient, patientRefs[i]) && cohort[i].patientId == patientIds[i]
                        && (members[i] == null || members[i].Unchanged())
                        && (terminal[i] || pool.PatientCurrent(cohort[i]));
                if (!valid) { denied = true; pool.Retire(); }
                return valid;
            }
            internal void Deny() { denied = true; pool.Retire(); }
        }

        // Exactly ONE selection, with no native damage calls or downstream effects.
        // The native adapter must supply authenticated per-hit identity; repeated
        // independent calls here are NOT global/native hit deduplication.
        // `now` is trusted caller observation, not an authenticated clock oracle.
        internal static Result AbsorbOne(IReadOnlyList<Candidate> candidates, Pawn patient, float incoming, int now)
        {
            var refused = new Result(0f, Finite(incoming) && incoming > 0f ? incoming : 0f);
            if (!Finite(incoming) || incoming <= 0f || patient == null || now < 0
                || candidates == null || candidates.Count < 1 || candidates.Count > CandidateLimit) return refused;
            // Bound and snapshot the whole envelope before invoking anything supplied
            // by a caller. Never silently truncate a colony's candidate list.
            int count = candidates.Count;
            if (count < 1 || count > CandidateLimit) return refused;
            var batch = new Candidate[count];
            for (int i = 0; i < count; i++) batch[i] = candidates[i];
            if (candidates.Count != count) return refused;
            var pools = new HashSet<PriestBarrierPool>();
            foreach (var c in batch)
            {
                if (c == null || c.Pool == null || !pools.Add(c.Pool) || c.Pool.busy) return refused;
                if (batch.Any(other => other != null && !ReferenceEquals(other, c) && other.Pool != null
                    && (ReferenceEquals(other.Pool.caster, c.Pool.caster) || other.Pool.casterId == c.Pool.casterId)
                    && other.Pool.castIdentity == c.Pool.castIdentity)) return refused;
            }
            foreach (var p in pools) p.busy = true;
            var snapshots = new List<Snapshot>();
            try
            {
                foreach (var c in batch) if (c.Pool.Observe(c, patient, now)) snapshots.Add(new Snapshot(c, patient));
                foreach (var s in snapshots)
                {
                    if (!s.Validate()) continue;
                    if (!s.candidate.Authority()) s.Deny(); else s.authorized = true;
                    // A callback can mutate a previously validated or future candidate.
                    // Record the first observed loss immediately; later repair cannot revive it.
                    foreach (var original in snapshots) original.Validate();
                }
                var selected = snapshots.Where(s => s.authorized && s.Validate())
                    .OrderByDescending(s => s.pool.originalCapacity).ThenBy(s => s.pool.commitTick)
                    .ThenBy(s => s.pool.castIdentity).ThenBy(s => s.pool.casterId).FirstOrDefault();
                if (selected == null || !selected.Validate()) return refused;
                float before = selected.pool.remaining;
                float proposedAfter = before - Math.Min(incoming, before);
                double durableDebit = (double)before - (double)proposedAfter;
                float absorbed = (float)Math.Min((double)incoming, durableDebit);
                // A rounded Single subtraction may spend less than the request, or
                // nothing at all. Never report protection beyond the stored debit;
                // an unrepresentable conservative amount passes through unchanged.
                if (absorbed <= 0f || (double)absorbed > durableDebit || absorbed > incoming) return refused;
                selected.pool.remaining = proposedAfter;
                // All authority callbacks have completed. A caller saving after it
                // receives this immutable result sees the already consumed amount.
                return new Result(absorbed, incoming - absorbed, selected.pool);
            }
            catch
            {
                // Unknown batch outcome never implies authority or successful absorption.
                foreach (var p in pools) p.Retire();
                throw;
            }
            finally { foreach (var p in pools) p.busy = false; }
        }

        static void Flag(ref bool value, string label, ref bool bad)
        {
            string text = value ? "True" : "False";
            ReforgeScalar.Text(ref text, label, false, ref bad);
            if (!bool.TryParse(text, out value)) bad = true;
        }
        static void Float(ref float value, string label, ref bool bad)
        {
            string text = value.ToString("R", CultureInfo.InvariantCulture);
            ReforgeScalar.Text(ref text, label, false, ref bad);
            if (!float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) || !Finite(value)) bad = true;
        }
        static bool Scalar(XmlNode n, bool reference = false) => n != null
            && n.ChildNodes.Cast<XmlNode>().All(x => x.NodeType == XmlNodeType.Text)
            && ((n.Attributes?.Count ?? 0) == 0 || reference && n.Attributes.Count == 1
                && n.Attributes["IsNull"]?.Value == "True" && n.InnerText.Length == 0);
        static bool Closed(XmlNode n, string[] fields) => n != null && (n.Attributes?.Count ?? 0) == 0
            && n.ChildNodes.Cast<XmlNode>().All(x => x.NodeType == XmlNodeType.Element && fields.Contains(x.Name))
            && fields.All(f => n.SelectNodes(f).Count == 1);
        static readonly string[] Fields = { "schema", "invalid", "ended", "kind", "rank", "sanctuaryRank", "casterId", "mapId",
            "commitTick", "expiryTick", "lastObservedTick", "castIdentity", "originalCapacity", "remaining", "lineageId",
            "registrationId", "familyId", "providerId", "providerVersion", "profile", "caster", "map", "cohort" };
        static readonly string[] MemberFields = { "invalid", "patientId", "terminal", "patient" };
        static bool Shape(XmlNode n)
        {
            if (!Closed(n, Fields) || !Fields.Where(f => f != "cohort").All(f => Scalar(n[f], f == "caster" || f == "map"))) return false;
            var members = n["cohort"];
            return (members.Attributes?.Count ?? 0) == 0 && members.ChildNodes.Count >= 1 && members.ChildNodes.Count <= 4
                && members.ChildNodes.Cast<XmlNode>().All(x => x.NodeType == XmlNodeType.Element && x.Name == "li"
                    && Closed(x, MemberFields) && MemberFields.All(f => Scalar(x[f], f == "patient")));
        }
        public void ExposeData()
        {
            if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                referencesReady = false;
                if (!Shape(Scribe.loader.curXmlParent)) { invalid = true; ended = true; parsed = false; return; }
            }
            if (!parsed && Scribe.mode != LoadSaveMode.Saving) return;
            if (Scribe.mode == LoadSaveMode.Saving) invalid |= !IsValid;
            bool bad = false, savedInvalid = invalid;
            ReforgeScalar.Look(ref schema, "schema", 0, ref bad); Flag(ref savedInvalid, "invalid", ref bad); invalid |= savedInvalid;
            Flag(ref ended, "ended", ref bad);
            ReforgeScalar.Look(ref kind, "kind", -1, ref bad); ReforgeScalar.Look(ref rank, "rank", -1, ref bad);
            ReforgeScalar.Look(ref sanctuaryRank, "sanctuaryRank", -1, ref bad);
            ReforgeScalar.Look(ref casterId, "casterId", -1, ref bad); ReforgeScalar.Look(ref mapId, "mapId", -1, ref bad);
            ReforgeScalar.Look(ref commitTick, "commitTick", -1, ref bad); ReforgeScalar.Look(ref expiryTick, "expiryTick", -1, ref bad);
            ReforgeScalar.Look(ref lastObservedTick, "lastObservedTick", -1, ref bad); ReforgeScalar.Look(ref castIdentity, "castIdentity", 0L, ref bad);
            Float(ref originalCapacity, "originalCapacity", ref bad); Float(ref remaining, "remaining", ref bad);
            ReforgeScalar.Text(ref lineageId, "lineageId", false, ref bad); ReforgeScalar.Text(ref registrationId, "registrationId", false, ref bad);
            ReforgeScalar.Text(ref familyId, "familyId", false, ref bad); ReforgeScalar.Text(ref providerId, "providerId", false, ref bad);
            ReforgeScalar.Text(ref providerVersion, "providerVersion", false, ref bad); ReforgeScalar.Text(ref profile, "profile", false, ref bad);
            Scribe_References.Look(ref caster, "caster"); Scribe_References.Look(ref map, "map");
            ReforgeScalar.Collection(ref cohort, "cohort", LookMode.Deep, ref bad); invalid |= bad;
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                referencesReady = true;
                if (cohort != null) foreach (var m in cohort)
                    if (m != null && (m.patient == null || m.patient.Destroyed || m.patient.Dead)) m.terminal = true;
                if (Find.TickManager == null || lastObservedTick > Find.TickManager.TicksGame || commitTick > Find.TickManager.TicksGame) invalid = true;
            }
            if ((Scribe.mode == LoadSaveMode.LoadingVars || Scribe.mode == LoadSaveMode.PostLoadInit) && !IsValid) invalid = true;
        }
        internal sealed class Member : IExposable
        {
            internal int patientId = -1;
            internal Pawn patient;
            internal bool terminal;
            bool invalid;
            public Member() { }
            internal bool Valid => !invalid && patientId >= 0;
            public void ExposeData()
            {
                bool bad = false, savedInvalid = invalid;
                Flag(ref savedInvalid, "invalid", ref bad); invalid |= savedInvalid;
                ReforgeScalar.Look(ref patientId, "patientId", -1, ref bad); Flag(ref terminal, "terminal", ref bad);
                Scribe_References.Look(ref patient, "patient"); invalid |= bad;
            }
        }
    }
}
#endif
