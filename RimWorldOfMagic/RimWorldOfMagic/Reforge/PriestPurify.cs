#if RW17
using System;
using System.Collections.Generic;
using RimWorld;
using TorannMagic.TMDefs;
using Verse;

namespace TorannMagic.Reforge
{
    internal enum PriestPurifyGroup { Scar, Ailment, Addiction, LuciferiumHigh }

    internal sealed class PriestPurifyOutcome
    {
        internal int ConditionId { get; }
        internal PriestPurifyGroup Group { get; }
        internal float SeverityReduction { get; }
        internal bool ConditionRemoved { get; }
        internal PriestPurifyOutcome(int id, PriestPurifyGroup group, float reduction, bool removed)
        { ConditionId = id; Group = group; SeverityReduction = reduction; ConditionRemoved = removed; }
    }

    internal sealed class PriestPurifyResult
    {
        internal int PositiveOperations { get; }
        internal float ScarSeverityReduced { get; }
        internal float AilmentSeverityReduced { get; }
        internal float AddictionSeverityReduced { get; }
        internal int RemovedConditions { get; }
        internal bool AuthorityCurrent { get; }
        internal bool NativeOperationsCompleted { get; }
        internal IReadOnlyList<PriestPurifyOutcome> Outcomes { get; }
        internal PriestPurifyResult(int count, float scars, float ailments, float addictions, int removed,
            bool authority, bool completed, List<PriestPurifyOutcome> outcomes)
        {
            PositiveOperations = count; ScarSeverityReduced = scars; AilmentSeverityReduced = ailments;
            AddictionSeverityReduced = addictions; RemovedConditions = removed;
            AuthorityCurrent = authority; NativeOperationsCompleted = completed;
            Outcomes = Array.AsReadOnly(outcomes.ToArray());
        }
    }

    // Unsaved, dormant mechanics. Task3 must claim the durable paid cast before
    // Execute; the required caller guard does not itself authenticate ownership.
    internal sealed class PriestPurify
    {
        readonly Pawn caster, patient;
        readonly PriestCorePolicy policy;
        readonly Func<bool> authority;
        bool used;
        private PriestPurify(Pawn caster, Pawn patient, PriestCorePolicy policy, Func<bool> authority)
        { this.caster = caster; this.patient = patient; this.policy = policy; this.authority = authority; }

        sealed class TargetVerb : Verb { protected override bool TryCastShot() => false; }
        private static bool Target(Pawn caster, Pawn patient, PriestCorePolicy policy)
        {
            if (policy == null || policy.Kind != PriestCoreKind.Purify
                || !SupportPatientPolicy.Valid(caster, patient, SupportPatientMode.Ordinary)) return false;
            if (ReferenceEquals(caster, patient)) return true;
            var target = new LocalTargetInfo(patient);
            if ((caster.Position - patient.Position).LengthHorizontalSquared >= policy.Range * policy.Range
                || patient.Position.Fogged(caster.Map) || !patient.Position.Walkable(caster.Map)) return false;
            var verb = new TargetVerb { caster = caster, verbTracker = new VerbTracker(caster), verbProps = new VerbProperties {
                verbClass = typeof(TargetVerb), range = policy.Range, requireLineOfSight = true,
                targetParams = new TargetingParameters { canTargetPawns = true, canTargetSelf = true }
            } };
            return verb.TryFindShootLineFromTo(caster.Position, target, out _);
        }

        internal static PriestPurify Create(Pawn caster, Pawn patient, PriestCorePolicy policy, Func<bool> currentAuthority)
            => currentAuthority != null && Target(caster, patient, policy)
                ? new PriestPurify(caster, patient, policy, currentAuthority) : null;

        internal PriestPurifyResult Execute()
        {
            var outcomes = new List<PriestPurifyOutcome>();
            if (used) return new PriestPurifyResult(0, 0, 0, 0, 0, false, false, outcomes);
            used = true; // Before caller/native/RNG callbacks, including admission.
            if (!authority() || !Target(caster, patient, policy)) return new PriestPurifyResult(0, 0, 0, 0, 0, false, false, outcomes);
            var health = patient.health; var set = health.hediffSet; var list = set.hediffs;
            var def = patient.def; var race = def.race; var body = race.body;
            var map = patient.Map; var casterMap = caster.Map;
            int patientId = patient.thingIDNumber, casterId = caster.thingIDNumber;
            bool refused = false;
            Func<bool> current = () => {
                if (refused) return false;
                bool valid = authority() && Target(caster, patient, policy)
                    && ReferenceEquals(patient.health, health) && ReferenceEquals(health.hediffSet, set) && ReferenceEquals(set.hediffs, list)
                    && ReferenceEquals(patient.def, def) && ReferenceEquals(def.race, race) && ReferenceEquals(race.body, body)
                    && ReferenceEquals(patient.Map, map) && ReferenceEquals(caster.Map, casterMap)
                    && patient.thingIDNumber == patientId && caster.thingIDNumber == casterId;
                if (!valid) refused = true;
                return valid;
            };
            var candidates = new List<Candidate>(); var ids = new HashSet<int>(); Candidate luciferiumHigh = null;
            var highDef = Unique<HediffDef>("LuciferiumHigh"); bool ambiguousHigh = false;
            foreach (var h in list)
            {
                if (h == null || h.loadID < 0 || !ids.Add(h.loadID) || h.def == null || !ReferenceEquals(h.pawn, patient)
                    || !Finite(h.Severity) || h.Severity < 0f)
                    return new PriestPurifyResult(0, 0, 0, 0, 0, true, false, outcomes);
                if (h.Severity <= 0f) continue;
                var branch = Branch.Resolve(h);
                if (branch != null)
                {
                    var candidate = Candidate.Capture(h, body, branch);
                    if (candidate == null) return new PriestPurifyResult(0, 0, 0, 0, 0, true, false, outcomes);
                    if (candidate.ExistingPart(set)) candidates.Add(candidate);
                }
                if (highDef != null && ReferenceEquals(h.def, highDef))
                {
                    if (luciferiumHigh != null) ambiguousHigh = true;
                    luciferiumHigh = Candidate.Capture(h, body, null);
                }
            }
            if (ambiguousHigh) luciferiumHigh = null;
            candidates.Sort((a, b) => { int c = a.Branch.Group.CompareTo(b.Branch.Group); if (c == 0) c = a.AnatomyIndex.CompareTo(b.AnatomyIndex); return c != 0 ? c : a.Id.CompareTo(b.Id); });
            int count = 0, removed = 0; float scars = 0, ailments = 0, addictions = 0; bool completed = true;
            foreach (var candidate in candidates)
            {
                if (count >= policy.SharedPositiveOperationLimit) break;
                if (!current()) break;
                if (!candidate.Unchanged(list, body, true) || !candidate.ExistingPart(set) || !candidate.Branch.Same(Branch.Resolve(candidate.Hediff))) continue;
                var branch = candidate.Branch;
                float value = branch.Discrete ? Math.Min(1f, Math.Max(0f, branch.Amount * policy.ArcaneFactor)) * policy.Scalar
                    : branch.Amount * policy.Scalar * policy.ArcaneFactor;
                if (!Finite(value) || value <= 0f) continue;
                float request = branch.Discrete ? 0f : Math.Min(value, candidate.Severity);
                float prior = branch.Group == PriestPurifyGroup.Scar ? scars : branch.Group == PriestPurifyGroup.Ailment ? ailments : addictions;
                if (!branch.Discrete && !Finite(prior + request)) continue;
                // Recheck immediately before the first native/RNG operation. A
                // transient refusal here is terminal, even if later calls recover.
                if (!current()) break;
                if (!candidate.Unchanged(list, body, true) || !candidate.ExistingPart(set) || !branch.Same(Branch.Resolve(candidate.Hediff))) continue;
                if (branch.Discrete)
                {
                    bool succeeds = Rand.Chance(value); // Native roll; failed selection is never retried.
                    if (!current()) break;
                    if (!succeeds || !candidate.Unchanged(list, body, true) || !candidate.ExistingPart(set) || !branch.Same(Branch.Resolve(candidate.Hediff))) continue;
                    patient.health.RemoveHediff(candidate.Hediff);
                }
                else if (branch.Group == PriestPurifyGroup.Addiction) candidate.Hediff.Severity -= request;
                else candidate.Hediff.Heal(request); // Actual scar or supported ailment Heal.

                bool observed = candidate.Unchanged(list, body, false);
                // Native work may already have happened. An unprovable result
                // cannot refund a success slot and permit additional effects.
                // A stale candidate before mutation may skip; uncertainty after
                // mutation ends this cast without inventing an outcome.
                if (!observed) { completed = false; break; }
                bool absent = observed && candidate.Membership(list) == 0;
                float reduction = observed && !branch.Discrete ? Math.Min(request, Math.Max(0f, candidate.Severity - candidate.Hediff.Severity)) : 0f;
                if (!Finite(reduction)) reduction = 0f;
                bool positive = reduction > 0f || absent;
                if (positive)
                {
                    count++; if (absent) removed++;
                    if (branch.Group == PriestPurifyGroup.Scar) scars += reduction;
                    else if (branch.Group == PriestPurifyGroup.Ailment) ailments += reduction;
                    else addictions += reduction;
                    outcomes.Add(new PriestPurifyOutcome(candidate.Id, branch.Group, reduction, absent));
                }
                if (!current()) break;
                // No requested-cure inference: replacement requires this exact
                // original's observed removal or positive crossing to native zero.
                bool cured = positive && (absent || candidate.Hediff.Severity <= 0f);
                if (cured && branch.Replacement != null && branch.Same(Branch.Resolve(candidate.Hediff)))
                {
                    if (!current()) break;
                    // A true caller guard may annul an earlier observed cure.
                    // Preserve that historical primary outcome, but authorize
                    // this auxiliary mutation only from the current exact cure.
                    if (CurrentCure(candidate, list, body))
                        HealthUtility.AdjustSeverity(patient, branch.Replacement, branch.ReplacementSeverity);
                    if (!current()) break;
                }
                if (positive && branch.LuciferiumFallback && candidate.Severity - value < 0f && luciferiumHigh != null
                    && luciferiumHigh.Unchanged(list, body, true) && ReferenceEquals(Unique<HediffDef>("LuciferiumHigh"), highDef))
                {
                    if (!current()) break;
                    if (!CurrentCure(candidate, list, body) || !luciferiumHigh.Unchanged(list, body, true)
                        || !ReferenceEquals(Unique<HediffDef>("LuciferiumHigh"), highDef)) continue;
                    patient.health.RemoveHediff(luciferiumHigh.Hediff);
                    if (!luciferiumHigh.Unchanged(list, body, false)) { completed = false; break; }
                    if (luciferiumHigh.Membership(list) == 0)
                    { removed++; outcomes.Add(new PriestPurifyOutcome(luciferiumHigh.Id, PriestPurifyGroup.LuciferiumHigh, 0, true)); }
                    if (!current()) break;
                }
            }
            return new PriestPurifyResult(count, scars, ailments, addictions, removed, current(), completed, outcomes);
        }

        private static bool CurrentCure(Candidate candidate, List<Hediff> list, BodyDef body)
            => candidate.Unchanged(list, body, false) && candidate.Branch.Same(Branch.Resolve(candidate.Hediff))
                && (candidate.Membership(list) == 0 || !candidate.Branch.Discrete && candidate.Hediff.Severity <= 0f);

        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        private static D Unique<D>(string name) where D : Def, new()
        {
            D found = null;
            foreach (var d in DefDatabase<D>.AllDefsListForReading)
                if (d != null && d.defName == name) { if (found != null) return null; found = d; }
            return found;
        }

        private sealed class Branch
        {
            internal readonly PriestPurifyGroup Group;
            internal readonly float Amount, ReplacementSeverity;
            internal readonly bool Discrete, LuciferiumFallback;
            internal readonly HediffDef Replacement;
            readonly ChemicalDef chemical;
            readonly TM_CategoryHediff configured;
            readonly int gate;
            private Branch(PriestPurifyGroup group, float amount, bool discrete = false, ChemicalDef chemical = null,
                TM_CategoryHediff configured = null, HediffDef replacement = null, float replacementSeverity = 0, bool luciferium = false)
            {
                Group = group; Amount = amount; Discrete = discrete; this.chemical = chemical; this.configured = configured;
                Replacement = replacement; ReplacementSeverity = replacementSeverity; LuciferiumFallback = luciferium;
                gate = configured?.requiredSkillLevel ?? -1;
            }
            internal bool Same(Branch other) => other != null && other.Group == Group && other.Amount == Amount && other.Discrete == Discrete
                && ReferenceEquals(other.chemical, chemical) && ReferenceEquals(other.configured, configured) && other.gate == gate
                && ReferenceEquals(other.Replacement, Replacement) && other.ReplacementSeverity == ReplacementSeverity && other.LuciferiumFallback == LuciferiumFallback;

            internal static Branch Resolve(Hediff h)
            {
                if (h.GetType() == typeof(Hediff_Injury))
                {
                    if (((Hediff_Injury)h).CanHealNaturally() || h.Part?.def?.tags == null) return null;
                    return new Branch(PriestPurifyGroup.Scar, h.Part.def.tags.Contains(BodyPartTagDefOf.ConsciousnessSource) ? 3f : 8f);
                }
                if (!ReferenceEquals(Unique<HediffDef>(h.def.defName), h.def)) return null;
                var category = Unique<HediffCategoryList>("TM_Category_Hediffs");
                if (category == null) return null; // Unavailable config cannot prove absence of membership.
                ChemicalDef chemical = null; bool addiction = h.GetType() == typeof(Hediff_Addiction);
                float table; bool discrete = false;
                if (addiction)
                {
                    chemical = Chemical(h.def);
                    if (chemical == null) return null;
                    table = chemical.defName == "Alcohol" || chemical.defName == "Smokeleaf" ? 1.2f
                        : chemical.defName == "GoJuice" || chemical.defName == "WakeUp" || chemical.defName == "Psychite" ? 1f : .6f;
                }
                else if ((h.GetType() != typeof(Hediff) && h.GetType() != typeof(HediffWithComps)) || !Ailment(h.def.defName, out table, out discrete)) return null;
                var entries = addiction ? category.addictions : category.ailments;
                if (entries == null) return null;
                TM_CategoryHediff match = null; string key = addiction ? chemical.defName : h.def.defName;
                foreach (var entry in entries)
                {
                    if (entry == null || string.IsNullOrEmpty(entry.hediffDefname)) return null;
                    bool membership = entry.hediffDefname == key || entry.hediffDefname == h.def.defName || entry.hediffDefname == "*"
                        || entry.containsDefnameString && (key.IndexOf(entry.hediffDefname, StringComparison.Ordinal) >= 0 || h.def.defName.IndexOf(entry.hediffDefname, StringComparison.Ordinal) >= 0);
                    if (!membership) continue;
                    if (match != null || entry.hediffDefname != key || entry.containsDefnameString) return null;
                    match = entry;
                }
                if (match == null) return new Branch(addiction ? PriestPurifyGroup.Addiction : PriestPurifyGroup.Ailment, table, discrete, chemical, luciferium: addiction && key == "Luciferium");
                if (addiction && (key == "Luciferium" || key == "Ambrosia")) return null; // No configured adapter for these in the first pilot.
                if (match.requiredSkillName != "TM_Purify_ver" || match.powerSkillName != "TM_Purify_pwr"
                    || match.requiredSkillLevel < 0 || match.requiredSkillLevel > 3 || match.removeOnCure != discrete
                    || !Finite(match.severityReduction) || !Finite(match.chanceToRemove) || !Finite(match.powerSkillAdjustment)) return null;
                float authored = (discrete ? match.chanceToRemove : match.severityReduction) + 3f * match.powerSkillAdjustment;
                if (!Finite(authored) || Math.Abs(authored - table) > .00001f) return null;
                HediffDef replacement = null; float replacementSeverity = 0f;
                if (match.replacementHediffDefname == null) return null;
                if (match.replacementHediffDefname.Length > 0)
                {
                    replacement = Unique<HediffDef>(match.replacementHediffDefname); replacementSeverity = match.replacementHediffSeverity;
                    if (!ReplacementAllowed(replacement) || !Finite(replacementSeverity) || replacementSeverity <= 0f) return null;
                }
                return new Branch(addiction ? PriestPurifyGroup.Addiction : PriestPurifyGroup.Ailment, table, discrete, chemical, match, replacement, replacementSeverity);
            }

            private static bool Ailment(string name, out float amount, out bool discrete)
            {
                discrete = false;
                switch (name)
                {
                    case "Cataract": case "HearingLoss": case "ToxicBuildup": amount = 1.3f; return true;
                    case "Blindness": case "Cirrhosis": case "ChemicalDamageModerate": amount = .9f; return true;
                    case "Asthma": amount = 1f; discrete = true; return true;
                    case "Frail": case "BadBack": case "Carcinoma": case "ChemicalDamageSevere": amount = .85f; return true;
                    case "Alzheimers": case "Dementia": case "HeartArteryBlockage": case "PsychicShock": case "CatatonicBreakdown": amount = .6f; return true;
                    case "Abasia": amount = .4f; discrete = true; return true;
                    default: amount = 0f; return false;
                }
            }
            private static ChemicalDef Chemical(HediffDef def)
            {
                ChemicalDef chemical = null;
                foreach (var c in DefDatabase<ChemicalDef>.AllDefsListForReading)
                    if (c != null && ReferenceEquals(c.addictionHediff, def)) { if (chemical != null) return null; chemical = c; }
                if (chemical == null || !ReferenceEquals(Unique<ChemicalDef>(chemical.defName), chemical)
                    || def.defName != chemical.defName + "Addiction" || def.hediffClass != typeof(Hediff_Addiction)) return null;
                switch (chemical.defName) { case "Alcohol": case "Smokeleaf": case "GoJuice": case "WakeUp": case "Psychite": case "Ambrosia": case "Luciferium": return chemical; default: return null; }
            }
            private static bool ReplacementAllowed(HediffDef def)
            {
                if (def == null) return false;
                return Ailment(def.defName, out _, out _) && (def.hediffClass == typeof(Hediff) || def.hediffClass == typeof(HediffWithComps))
                    || ReferenceEquals(Unique<HediffDef>(def.defName), def) && Chemical(def) != null;
            }
        }

        private sealed class Candidate
        {
            internal readonly Hediff Hediff;
            internal readonly Branch Branch;
            internal readonly int Id, AnatomyIndex;
            internal readonly float Severity;
            readonly Pawn pawn; readonly HediffDef def;
            readonly BodyPartRecord part;
            readonly BodyPartRecord[] chain; readonly BodyPartDef[] definitions;
            private Candidate(Hediff h, BodyDef body, Branch branch, List<BodyPartRecord> anatomy, int index)
            {
                Hediff = h; Branch = branch; Id = h.loadID; Severity = h.Severity; part = h.Part; pawn = h.pawn; def = h.def; AnatomyIndex = index;
                chain = anatomy.ToArray(); definitions = new BodyPartDef[chain.Length]; for (int i = 0; i < chain.Length; i++) definitions[i] = chain[i].def;
            }
            internal static Candidate Capture(Hediff h, BodyDef body, Branch branch)
            {
                var chain = new List<BodyPartRecord>(); var seen = new HashSet<BodyPartRecord>(); int index = -1;
                if (h.Part != null)
                {
                    index = body.AllParts.FindIndex(p => ReferenceEquals(p, h.Part)); if (index < 0) return null;
                    for (var p = h.Part; p != null; p = p.parent)
                    { if (!seen.Add(p) || p.def == null || !body.AllParts.Exists(x => ReferenceEquals(x, p))) return null; chain.Add(p); }
                    if (!ReferenceEquals(chain[chain.Count - 1], body.corePart)) return null;
                }
                else if (branch?.Group == PriestPurifyGroup.Scar) return null;
                return new Candidate(h, body, branch, chain, index);
            }
            internal bool ExistingPart(HediffSet set)
            { foreach (var p in chain) if (set.PartIsMissing(p)) return false; return true; }
            internal int Membership(List<Hediff> list)
            {
                int count = 0;
                foreach (var h in list) { if (ReferenceEquals(h, Hediff)) count++; else if (h == null || h.loadID == Id) return -1; }
                return count;
            }
            internal bool Unchanged(List<Hediff> list, BodyDef body, bool originalSeverity)
            {
                if (Hediff.loadID != Id || !ReferenceEquals(Hediff.pawn, pawn) || !ReferenceEquals(Hediff.def, def) || !ReferenceEquals(Hediff.Part, part)
                    || !Finite(Hediff.Severity) || Hediff.Severity < 0f || originalSeverity && Hediff.Severity != Severity) return false;
                int membership = Membership(list); if (membership < 0 || membership > 1 || originalSeverity && membership != 1) return false;
                if (part != null && (body.AllParts.FindIndex(p => ReferenceEquals(p, part)) != AnatomyIndex || !ReferenceEquals(body.corePart, chain[chain.Length - 1]))) return false;
                for (int i = 0; i < chain.Length; i++)
                    if (!ReferenceEquals(chain[i].def, definitions[i]) || !body.AllParts.Exists(p => ReferenceEquals(p, chain[i]))
                        || !ReferenceEquals(chain[i].parent, i + 1 < chain.Length ? chain[i + 1] : null)) return false;
                return true;
            }
        }
    }
}
#endif
