#if RW17
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml;
using Verse;

namespace TorannMagic.Reforge
{
    // Dormant committed mechanics. Task3 must claim paid admission first and provide
    // matching CURRENT trusted identity/authority on every Visit. Serialization is no authority.
    internal sealed class PriestHealingCircle : IExposable
    {
        const string Profile = "Priest.tree.v1";
        int schema = 1, casterId = -1, mapId = -1, rank = -1, handsRank = -1;
        int startTick = -1, expiryTick = -1, lastVisitTick = -1, nextPulse;
        long castIdentity;
        bool invalid, ended, busy, referencesReady = true, parsed = true;
        string lineageId, registrationId, familyId, providerId, providerVersion, profile;
        Pawn caster;
        Map map;
        IntVec3 center = IntVec3.Invalid;
        float arcane;
        List<Member> cohort = new List<Member>();
        PriestEffectLife life;
        public PriestHealingCircle() { }
        internal bool Ended => ended || !IsValid;
        internal int NextPulse => nextPulse;
        internal IEnumerable<int> CohortIds => cohort == null ? Enumerable.Empty<int>() : cohort.Select(m => m.patientId).ToArray();
        PriestCorePolicy Policy => PriestCorePolicy.Create(PriestCoreKind.HealingCircle, rank, handsRank, arcane);
        internal bool IsValid
        {
            get
            {
                var p = Policy;
                if (invalid || schema != 1 && schema != 2 || p == null || castIdentity <= 0 || casterId < 0 || mapId < 0
                    || profile != Profile || familyId != "Priest"
                    || !Identity(lineageId) || !Identity(registrationId) || !Identity(providerId) || !Identity(providerVersion)
                    || startTick < 0 || startTick > int.MaxValue - 2460 || expiryTick != startTick + 2460
                    || lastVisitTick < startTick - 1 || !ended && lastVisitTick >= expiryTick || nextPulse < 0 || nextPulse > 9
                    || nextPulse != (lastVisitTick < startTick ? 0 : Math.Min(9, (lastVisitTick - startTick) / 300 + 1))
                    || !center.IsValid || center.y != 0 || cohort == null || cohort.Count < 1 || cohort.Count > 3) return false;
                var ids = new HashSet<int>();
                for (int i = 0; i < cohort.Count; i++)
                {
                    var m = cohort[i];
                    if (m == null || !m.Valid(p.WoundHpBudgetPerPatient) || m.order != i || !ids.Add(m.patientId)) return false;
                    if (i > 0 && Compare(cohort[i - 1], m) > 0) return false;
                    if (referencesReady && m.patient != null && m.patient.thingIDNumber != m.patientId) return false;
                    if (referencesReady && !m.terminal && m.patient == null) return false;
                }
                return !referencesReady || caster != null && map != null && caster.thingIDNumber == casterId
                    && map.uniqueID == mapId && center.InBounds(map);
            }
        }
        static bool Identity(string s) => SupportCareHistory.Identity(s);
        bool Matches(CareerProviderBinding b) => b != null && b.IsValid && b.Schema == 1 && b.FamilyId == "Priest"
            && lineageId == b.LineageId && registrationId == b.RegistrationId && familyId == b.FamilyId
            && providerId == b.ProviderId && providerVersion == b.ProviderVersion;
        // Structural linkage is usable before Scribe references resolve. Runtime visits still
        // require exact references and the owning archive's canonical object/paid receipt.
        internal bool MatchesCommit(int ownerId,int expectedMapId,Pawn owner,Map expectedMap,IntVec3 expectedCenter,
            long identity,CareerProviderBinding binding,int tick,PriestCorePolicy frozen)
            => IsValid && Matches(binding) && casterId==ownerId && mapId==expectedMapId && center==expectedCenter
                && castIdentity==identity && startTick==tick && profile=="Priest.tree.v1" && frozen!=null
                && frozen.Kind==PriestCoreKind.HealingCircle && Policy.Scalar==frozen.Scalar
                && Policy.OrdinaryWoundMultiplier==frozen.OrdinaryWoundMultiplier && arcane==frozen.ArcaneFactor
                && (!referencesReady || caster==owner && map==expectedMap);
        internal void Retire(){ended=true;life?.Retire();}
        internal bool BindLife(){if(schema!=1 || life!=null)return false;life=PriestEffectLife.Capture(caster,cohort.Select(m=>m.patient));if(life==null)return false;schema=2;return true;}
        internal bool LifeCurrent=>schema==2 && life?.SourceCurrent(caster)==true;
        internal void ReconcileLife(){if(schema!=2 || life?.Valid!=true)Retire();}
        internal static bool CanTarget(Pawn pawn,Map map,IntVec3 center,PriestCorePolicy policy)
            =>policy!=null && policy.Kind==PriestCoreKind.HealingCircle && CenterAllowed(pawn,map,center,policy);
        internal bool ReadyForCommit()
        {
            if(!IsValid || ended || busy || nextPulse!=0 || lastVisitTick!=startTick-1 || !NativeCurrent()
                || !CenterAllowed(caster,map,center,Policy))return false;
            return cohort.Any(m=>!m.terminal && m.patient!=null && m.patient.thingIDNumber==m.patientId
                && (schema==1 || life?.MemberCurrent(m.patient)==true)
                && map.mapPawns?.AllPawnsSpawned.Count(p=>p!=null && p.thingIDNumber==m.patientId)==1
                && map.mapPawns.AllPawnsSpawned.Any(p=>ReferenceEquals(p,m.patient)) && PatientCurrent(m.patient)
                && Snapshot(m.patient)?.Count>0);
        }
        static bool Available(Map m) => m != null && Current.Game?.Maps != null && Current.Game.Maps.Any(x => ReferenceEquals(x, m));
        bool NativeCurrent() => Available(map) && caster != null && caster.thingIDNumber == casterId && map.uniqueID == mapId
            && (schema==1 || life?.SourceCurrent(caster)==true)
            && !caster.Destroyed && caster.Spawned && !caster.Dead && caster.health != null && !caster.Downed
            && ReferenceEquals(caster.Map, map) && caster.Position.InBounds(map);
        sealed class ValidationVerb : Verb { protected override bool TryCastShot() => false; }
        static bool CenterAllowed(Pawn pawn, Map m, IntVec3 c, PriestCorePolicy p)
        {
            if (!Available(m) || pawn == null || pawn.thingIDNumber < 0 || m.uniqueID < 0 || pawn.Destroyed || !pawn.Spawned
                || pawn.health == null || pawn.Dead || pawn.Downed || !ReferenceEquals(pawn.Map, m) || !pawn.Position.InBounds(m)
                || !c.IsValid || c.y != 0 || !c.InBounds(m) || c.Fogged(m) || !c.Walkable(m)
                || (pawn.Position - c).LengthHorizontalSquared >= p.Range * p.Range) return false;
            // Actual pinned native shoot-line method, including pawn lean sources.
            // No offensive/native Circle verb, projectile, cast or Classic payment path.
            var verb = new ValidationVerb { caster = pawn, verbTracker = new VerbTracker(pawn),
                verbProps = new VerbProperties { verbClass = typeof(ValidationVerb), range = p.Range, requireLineOfSight = true } };
            return verb.TryFindShootLineFromTo(pawn.Position, new LocalTargetInfo(c), out _);
        }
        internal static PriestHealingCircle Create(Pawn caster, Map map, IntVec3 center, PriestCorePolicy policy,
            long castIdentity, CareerProviderBinding binding, int commitTick)
        {
            if (policy == null || policy.Kind != PriestCoreKind.HealingCircle || binding == null || !binding.IsValid
                || binding.Schema != 1 || binding.FamilyId != "Priest" || !Identity(binding.LineageId)
                || !Identity(binding.RegistrationId) || !Identity(binding.ProviderId) || !Identity(binding.ProviderVersion)
                || castIdentity <= 0 || commitTick < 0 || commitTick > int.MaxValue - 2460
                || !CenterAllowed(caster, map, center, policy) || map.mapPawns?.AllPawnsSpawned == null) return null;
            int rank = policy.Scalar == .30f ? 0 : policy.Scalar == .60f ? 1 : policy.Scalar == .80f ? 2 : policy.Scalar == 1f ? 3 : -1;
            int hands = -1;
            for (int i = 0; i <= 5; i++) if (policy.OrdinaryWoundMultiplier == 1f + .02f * i) hands = i;
            var expected = PriestCorePolicy.Create(PriestCoreKind.HealingCircle, rank, hands, policy.ArcaneFactor);
            if (expected == null || expected.WoundHpBudgetPerPatient != policy.WoundHpBudgetPerPatient
                || expected.WoundHpPerOperation != policy.WoundHpPerOperation) return null;
            var result = new PriestHealingCircle { caster = caster, map = map, casterId = caster.thingIDNumber, mapId = map.uniqueID,
                center = center, rank = rank, handsRank = hands, arcane = policy.ArcaneFactor, castIdentity = castIdentity,
                lineageId = binding.LineageId, registrationId = binding.RegistrationId, familyId = binding.FamilyId,
                providerId = binding.ProviderId, providerVersion = binding.ProviderVersion, profile = Profile,
                startTick = commitTick, expiryTick = commitTick + 2460, lastVisitTick = commitTick - 1 };
            var spawned = map.mapPawns.AllPawnsSpawned.ToArray();
            foreach (var patient in spawned)
            {
                if (patient == null || patient.thingIDNumber < 0
                    || spawned.Count(p => p != null && p.thingIDNumber == patient.thingIDNumber) != 1
                    || !result.PatientCurrent(patient)) continue;
                var snapshot = Snapshot(patient);
                if (snapshot == null || snapshot.Count == 0) continue;
                double missing = snapshot.Sum(c => (double)c.Severity);
                if (missing <= 0 || double.IsNaN(missing) || double.IsInfinity(missing)) continue;
                result.cohort.Add(new Member { patient = patient, patientId = patient.thingIDNumber,
                    initialMissingHp = missing, initialDistanceSquared = (patient.Position - center).LengthHorizontalSquared,
                    originalBudget = expected.WoundHpBudgetPerPatient, remainingBudget = expected.WoundHpBudgetPerPatient });
            }
            result.cohort.Sort(Compare);
            if (result.cohort.Count > 3) result.cohort.RemoveRange(3, result.cohort.Count - 3);
            for (int i = 0; i < result.cohort.Count; i++) result.cohort[i].order = i;
            return result.IsValid ? result : null;
        }
        static int Compare(Member a, Member b)
        {
            int c = b.initialMissingHp.CompareTo(a.initialMissingHp);
            if (c == 0) c = a.initialDistanceSquared.CompareTo(b.initialDistanceSquared);
            return c == 0 ? a.patientId.CompareTo(b.patientId) : c;
        }
        bool PatientCurrent(Pawn patient) => SupportPatientPolicy.Valid(caster, patient, SupportPatientMode.Ordinary)
            && ReferenceEquals(patient.Map, map) && (patient.Position - center).LengthHorizontalSquared <= 49;
        static List<SupportWoundCandidate> Snapshot(Pawn patient)
        {
            var body = patient.def.race.body; var list = patient.health.hediffSet.hediffs;
            var ids = new HashSet<int>(); var wounds = new List<SupportWoundCandidate>();
            foreach (var h in list)
            {
                if (h == null || h.loadID < 0 || !ids.Add(h.loadID) || h.def == null
                    || !ReferenceEquals(h.pawn, patient) || !SupportWoundHealing.Finite(h.Severity)) return null;
                if (h is Hediff_Injury injury && injury.Severity > 0f && injury.CanHealNaturally())
                {
                    var candidate = SupportWoundCandidate.Capture(h, body);
                    if (candidate == null) return null;
                    if (SupportWoundHealing.Eligible(patient, injury)) wounds.Add(candidate);
                }
            }
            wounds.Sort((a, b) => { int c = b.Severity.CompareTo(a.Severity); return c == 0 ? a.Id.CompareTo(b.Id) : c; });
            return wounds;
        }
        sealed class PatientSnapshot
        {
            internal readonly Member member;
            internal readonly List<SupportWoundCandidate> wounds;
            readonly Pawn_HealthTracker health;
            readonly HediffSet set;
            internal readonly List<Hediff> list;
            readonly ThingDef def;
            readonly RaceProperties race;
            internal readonly BodyDef body;
            internal PatientSnapshot(Member member, List<SupportWoundCandidate> wounds)
            {
                this.member = member; this.wounds = wounds.Take(4).ToList();
                var p = member.patient; health = p.health; set = health.hediffSet; list = set.hediffs;
                def = p.def; race = def.race; body = race.body;
            }
            internal bool Unchanged()
            {
                var p = member.patient;
                return p != null && p.thingIDNumber == member.patientId && ReferenceEquals(p.health, health)
                    && ReferenceEquals(health.hediffSet, set) && ReferenceEquals(set.hediffs, list)
                    && ReferenceEquals(p.def, def) && ReferenceEquals(def.race, race) && ReferenceEquals(race.body, body);
            }
        }
        // The identity arguments are trusted caller comparison context, never payment proof.
        // No serialized callback, ambient authority, automatic tick hook or activation caller.
        internal float Visit(Pawn currentCaster, Map currentMap, long currentCastIdentity, CareerProviderBinding binding,
            string currentProfile, int now, Func<bool> currentAuthority)
        {
            if (busy || ended || !referencesReady) return 0f;
            if (!IsValid) { invalid = true; ended = true; return 0f; }
            busy = true;
            try
            {
                if (!ReferenceEquals(caster, currentCaster) || !ReferenceEquals(map, currentMap)
                    || currentCastIdentity != castIdentity || currentProfile != profile || !Matches(binding)
                    || currentAuthority == null || !NativeCurrent() || now < startTick || now < lastVisitTick)
                { ended = true; return 0f; }
                lastVisitTick = now;
                if (now >= expiryTick) { nextPulse = 9; ended = true; return 0f; }
                int due = Math.Min(8, (now - startTick) / 300);
                bool hasPulse = due >= nextPulse;
                // Claim the WHOLE latest due pulse before ANY caller/native effect callback.
                // Skipped pulses expire. A midcallback save cannot replay unfinished work.
                if (hasPulse) nextPulse = due + 1;
                var patients = new List<PatientSnapshot>();
                // Retirement is monotonic on every valid visit, even between pulses.
                foreach (var member in cohort)
                {
                    if (member.terminal) continue;
                    var p = member.patient;
                    if (p == null || p.thingIDNumber != member.patientId || p.Destroyed || p.Dead || schema==2 && life?.MemberCurrent(p)!=true)
                    { member.terminal = true; continue; }
                    if (!hasPulse || member.remainingBudget <= 0 || !PatientCurrent(p)) continue;
                    var wounds = Snapshot(p);
                    if (wounds != null && wounds.Count > 0) patients.Add(new PatientSnapshot(member, wounds));
                }
                Func<bool> current = () =>
                {
                    if (ended) return false;
                    if (!currentAuthority()) { ended = true; return false; }
                    if (!NativeCurrent()) { ended = true; return false; }
                    return true;
                };
                if (!current() || !hasPulse) return 0f;
                var policy = Policy; float restored = 0f;
                foreach (var snapshot in patients)
                {
                    var member = snapshot.member;
                    Func<bool> context = () =>
                    {
                        if (!current()) return false;
                        if (!snapshot.Unchanged() || !PatientCurrent(member.patient) || schema==2 && life?.MemberCurrent(member.patient)!=true) { ended = true; return false; }
                        return true;
                    };
                    foreach (var candidate in snapshot.wounds)
                    {
                        if (member.remainingBudget <= 0f) break;
                        if (!context()) return restored;
                        if (!candidate.Unchanged(snapshot.list, snapshot.body)
                            || !SupportWoundHealing.Eligible(member.patient, candidate.Hediff as Hediff_Injury)) continue;
                        // One actual native roll for each selected still-current original wound.
                        if (!Rand.Chance(.8f)) continue;
                        if (!context()) return restored;
                        if (!candidate.Unchanged(snapshot.list, snapshot.body)) continue;
                        float request = Math.Min(member.remainingBudget, Math.Min(policy.WoundHpPerOperation, candidate.Severity));
                        if (!SupportWoundHealing.Finite(request) || request <= 0f) { ended = true; return restored; }
                        var prepared = SupportWoundHealing.Prepare(member.patient, (Hediff_Injury)candidate.Hediff, request, context);
                        if (prepared == null) { if (ended) return restored; continue; }
                        // A save during Apply spends unresolved requested HP conservatively.
                        member.remainingBudget -= request;
                        var result = prepared.Apply();
                        if (result.NativeCallCompleted && !result.ObservationTrusted)
                        {
                            // Preserve requested-HP consumption after an unprovable
                            // native effect and stop the whole owned Circle permanently.
                            ended = true; return restored;
                        }
                        if (result.NativeCallCompleted)
                        {
                            member.remainingBudget += request - result.RestoredHp;
                            restored += result.RestoredHp;
                        }
                        if (!result.AuthorityCurrent || !context()) { ended = true; return restored; }
                    }
                }
                current();
                return restored;
            }
            catch { ended = true; throw; }
            finally { busy = false; }
        }
        static void Float(ref float value, string name, ref bool bad)
        {
            string text = value.ToString("R", CultureInfo.InvariantCulture);
            ReforgeScalar.Text(ref text, name, false, ref bad);
            if (!float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) || !SupportWoundHealing.Finite(value)) bad = true;
        }
        static void Float(ref double value, string name, ref bool bad)
        {
            string text = value.ToString("R", CultureInfo.InvariantCulture);
            ReforgeScalar.Text(ref text, name, false, ref bad);
            if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                || double.IsNaN(value) || double.IsInfinity(value)) bad = true;
        }
        static void Flag(ref bool value, string name, ref bool bad)
        {
            string text = value ? "True" : "False";
            ReforgeScalar.Text(ref text, name, false, ref bad);
            if (!bool.TryParse(text, out value)) bad = true;
        }
        static bool Scalar(XmlNode n, bool reference = false) => n != null
            && n.ChildNodes.Cast<XmlNode>().All(x => x.NodeType == XmlNodeType.Text)
            && ((n.Attributes?.Count ?? 0) == 0 || reference && n.Attributes.Count == 1
                && n.Attributes["IsNull"]?.Value == "True" && n.InnerText.Length == 0);
        static bool Closed(XmlNode n, string[] fields) => n != null && (n.Attributes?.Count ?? 0) == 0
            && n.ChildNodes.Cast<XmlNode>().All(x => x.NodeType == XmlNodeType.Element && fields.Contains(x.Name))
            && fields.All(f => n.SelectNodes(f).Count == 1);
        static readonly string[] Fields = { "schema", "invalid", "ended", "casterId", "mapId", "rank", "handsRank", "startTick", "expiryTick", "lastVisitTick", "nextPulse", "castIdentity", "lineageId", "registrationId", "familyId", "providerId", "providerVersion", "profile", "arcane", "centerX", "centerZ", "caster", "map", "cohort" };
        static readonly string[] MemberFields = { "invalid", "patientId", "order", "terminal", "initialMissingHp", "initialDistanceSquared", "originalBudget", "remainingBudget", "patient" };
        static bool Shape(XmlNode n)
        {
            n=PriestEffectLife.KernelNode(n);
            if (!Closed(n, Fields) || !Fields.Where(f => f != "cohort").All(f => Scalar(n[f], f == "caster" || f == "map"))) return false;
            var members = n["cohort"];
            return (members.Attributes?.Count ?? 0) == 0 && members.ChildNodes.Count <= 3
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
            ReforgeScalar.Look(ref schema, "schema", 0, ref bad);
            Flag(ref savedInvalid, "invalid", ref bad); invalid |= savedInvalid;
            Flag(ref ended, "ended", ref bad);
            ReforgeScalar.Look(ref casterId, "casterId", -1, ref bad); ReforgeScalar.Look(ref mapId, "mapId", -1, ref bad);
            ReforgeScalar.Look(ref rank, "rank", -1, ref bad); ReforgeScalar.Look(ref handsRank, "handsRank", -1, ref bad);
            ReforgeScalar.Look(ref startTick, "startTick", -1, ref bad); ReforgeScalar.Look(ref expiryTick, "expiryTick", -1, ref bad);
            ReforgeScalar.Look(ref lastVisitTick, "lastVisitTick", -1, ref bad); ReforgeScalar.Look(ref nextPulse, "nextPulse", -1, ref bad);
            ReforgeScalar.Look(ref castIdentity, "castIdentity", 0L, ref bad);
            ReforgeScalar.Text(ref lineageId, "lineageId", false, ref bad); ReforgeScalar.Text(ref registrationId, "registrationId", false, ref bad);
            ReforgeScalar.Text(ref familyId, "familyId", false, ref bad); ReforgeScalar.Text(ref providerId, "providerId", false, ref bad);
            ReforgeScalar.Text(ref providerVersion, "providerVersion", false, ref bad); ReforgeScalar.Text(ref profile, "profile", false, ref bad);
            Float(ref arcane, "arcane", ref bad);
            int x = center.x, z = center.z;
            ReforgeScalar.Look(ref x, "centerX", int.MinValue, ref bad); ReforgeScalar.Look(ref z, "centerZ", int.MinValue, ref bad);
            if (Scribe.mode == LoadSaveMode.LoadingVars) center = new IntVec3(x, 0, z);
            Scribe_References.Look(ref caster, "caster"); Scribe_References.Look(ref map, "map");
            ReforgeScalar.Collection(ref cohort, "cohort", LookMode.Deep, ref bad);
            if(schema==2)PriestEffectLife.Look(ref life);
            invalid |= bad;
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                referencesReady = true;
                if(schema==2 && life?.Valid!=true)Retire();
                if (cohort != null)
                    foreach (var member in cohort)
                        if (member != null && (member.patient == null || member.patient.Destroyed || member.patient.Dead)) member.terminal = true;
                if (Find.TickManager == null || lastVisitTick > Find.TickManager.TicksGame || startTick > Find.TickManager.TicksGame) invalid = true;
            }
            if ((Scribe.mode == LoadSaveMode.LoadingVars || Scribe.mode == LoadSaveMode.PostLoadInit) && !IsValid) invalid = true;
        }
        internal sealed class Member : IExposable
        {
            internal Pawn patient;
            internal int patientId = -1, order = -1, initialDistanceSquared = -1;
            internal double initialMissingHp;
            internal float originalBudget, remainingBudget;
            internal bool terminal;
            bool invalid;
            public Member() { }
            internal bool Valid(float cap) => !invalid && patientId >= 0 && order >= 0 && order < 3
                && initialDistanceSquared >= 0 && initialDistanceSquared <= 49
                && !double.IsNaN(initialMissingHp) && !double.IsInfinity(initialMissingHp) && initialMissingHp > 0d
                && SupportWoundHealing.Finite(originalBudget) && originalBudget == cap
                && SupportWoundHealing.Finite(remainingBudget) && remainingBudget >= 0f && remainingBudget <= originalBudget;
            public void ExposeData()
            {
                bool bad = false, savedInvalid = invalid;
                Flag(ref savedInvalid, "invalid", ref bad); invalid |= savedInvalid;
                ReforgeScalar.Look(ref patientId, "patientId", -1, ref bad); ReforgeScalar.Look(ref order, "order", -1, ref bad);
                Flag(ref terminal, "terminal", ref bad);
                ReforgeScalar.Look(ref initialDistanceSquared, "initialDistanceSquared", -1, ref bad);
                Float(ref initialMissingHp, "initialMissingHp", ref bad); Float(ref originalBudget, "originalBudget", ref bad);
                Float(ref remainingBudget, "remainingBudget", ref bad);
                Scribe_References.Look(ref patient, "patient"); invalid |= bad;
            }
        }
    }
}
#endif
