using System.Reflection;
using System.Runtime.CompilerServices;
using RimWorld;
using TorannMagic;
using Verse;

namespace RWoM.RegressionTests;

internal static class ReforgeSupportWoundTests
{
    const BindingFlags F = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    static Type T(string name) => Check.NotNull(typeof(MagicAbility).Assembly.GetType("TorannMagic.Reforge." + name), "bounded Priest " + name);
    static V Get<V>(object value, string name) => (V)value.GetType().GetProperty(name, F)!.GetValue(value)!;
    static object? Policy(int kind = 0, int rank = 3, int hands = 0, float arcane = 1)
        => T("PriestCorePolicy").GetMethod("Create", F)!.Invoke(null, [Enum.ToObject(T("PriestCoreKind"), kind), rank, hands, arcane]);
    static object? Prepare(Pawn? pawn, Hediff_Injury? injury, float amount = 3, Func<bool>? authority = null)
        => T("SupportWoundHealing").GetMethod("Prepare", F)!.Invoke(null, [pawn, injury, amount, authority]);
    static object Apply(object operation) => operation.GetType().GetMethod("Apply", F)!.Invoke(operation, null)!;
    static void Near(float expected, float actual, string reason) => FleshStatTests.Near(expected, actual, reason);
    static void Hp(float expected, object result, bool completed = true, bool authorized = true, bool? trusted = null)
    {
        Near(expected, Get<float>(result, "RestoredHp"), "bounded actual native HP");
        Check.Equal(completed, Get<bool>(result, "NativeCallCompleted"), "native completion distinct from effect");
        Check.Equal(authorized, Get<bool>(result, "AuthorityCurrent"), "current caller authority distinct from completion");
        if(trusted.HasValue)Check.Equal(trusted.Value,Get<bool>(result,"ObservationTrusted"),"exact postnative observation trusted separately from zero/net effect");
    }
    static object Ready(World w, float amount = 3, Func<bool>? authority = null)
        => Check.NotNull(Prepare(w.Patient, w.Injury, amount, authority ?? (() => true)), "selected existing wound prepared");
    static void Immutable(object value)
    {
        Check.Equal(true, value.GetType().GetFields(F).Where(x => !x.IsStatic).All(x => x.IsInitOnly), "readonly storage");
        Check.Equal(false, value.GetType().GetProperties(F).Any(x => x.GetSetMethod(true) != null), "no setters");
        Check.Equal(false, value is IExposable, "derived ephemeral value is unsaved");
    }
    public static IEnumerable<TestCase> Cases() => CasesCore().Select(test => new TestCase(test.Name, f =>
    {
        T("PriestCorePolicy"); T("SupportWoundHealing"); test.Body(f);
    }));
    static IEnumerable<TestCase> CasesCore()
    {
        foreach (var vector in new[] { (0, .30f, 12.6f, 5.4f, 10.8f), (1, .60f, 25.2f, 10.8f, 21.6f), (2, .80f, 33.6f, 14.4f, 28.8f), (3, 1f, 42f, 18f, 36f) })
            yield return new("ReforgeSupportWound.AuthoredRank." + vector.Item1, _ =>
            {
                var a = Policy(rank: vector.Item1)!; var c = Policy(1, vector.Item1)!; var p = Policy(2, vector.Item1)!;
                Near(vector.Item2, Get<float>(a, "Scalar"), "closed core scalar");
                Near(vector.Item3, Get<float>(a, "WoundHpPerOperation"), "AH per injury");
                Near(vector.Item3, Get<float>(a, "WoundHpBudgetPerPatient"), "AH shared cast ceiling");
                Near(vector.Item4, Get<float>(c, "WoundHpPerOperation"), "Circle per wound");
                Near(vector.Item5, Get<float>(c, "WoundHpBudgetPerPatient"), "Circle lifetime per patient");
                Near(vector.Item2, Get<float>(p, "Scalar"), "Purify rank scales lawful later branches");
                Near(0, Get<float>(p, "WoundHpPerOperation"), "Purify does not manufacture wound HP");
            });
        yield return new("ReforgeSupportWound.ClosedGatesAndStructuralCaps", _ =>
        {
            Check.Equal("AdvancedHeal,HealingCircle,Purify", string.Join(',', Enum.GetNames(T("PriestCoreKind"))), "closed three core identities");
            foreach (int rank in new[] { 0, 3 })
            {
                var a = Policy(rank: rank)!; var c = Policy(1, rank)!; var p = Policy(2, rank)!;
                foreach (var v in new[] { (a, .28f, 150, 480, 25f, false), (c, .60f, 240, 3600, 45f, true), (p, .80f, 360, 36000, 16f, true) })
                {
                    Near(v.Item2, Get<float>(v.Item1, "ManaFraction"), "native authored mana");
                    Check.Equal(v.Item3, Get<int>(v.Item1, "PreparationTicks"), "preparation");
                    Check.Equal(v.Item4, Get<int>(v.Item1, "CooldownTicks"), "cooldown");
                    Near(v.Item5, Get<float>(v.Item1, "Range"), "range");
                    Check.Equal(true, Get<bool>(v.Item1, "StrictDistance"), "strict range boundary");
                    Check.Equal(v.Item6, Get<bool>(v.Item1, "RequiresLineOfSight"), "native LOS contract");
                }
                Check.Equal(true, Get<bool>(a, "AllowsSelfSupport"), "AH self care permitted");
                Check.Equal(true, Get<bool>(p, "AllowsSelfSupport"), "Purify self care permitted");
                Check.Equal(1, Get<int>(a, "PatientLimit"), "AH exact selected patient");
                Check.Equal(7, Get<int>(a, "SharedInjuryOrSealLimit"), "shared wound/seal operations");
                Check.Equal(5, Get<int>(a, "InjuriesPerPartLimit"), "AH per-part structural count");
                Check.Equal(3, Get<int>(c, "PatientLimit"), "Circle fixed cohort");
                Check.Equal(4, Get<int>(c, "WoundsPerPatientPulseLimit"), "Circle per pulse count");
                Near(.8f, Get<float>(c, "WoundSuccessChance"), "Circle independent native chance");
                Near(7, Get<float>(c, "Radius"), "Circle fixed radius");
                Check.Equal(2460, Get<int>(c, "DurationTicks"), "fixed lifetime");
                Check.Equal(9, Get<int>(c, "ScheduledPulseCount"), "nine authored pulses");
                Check.Equal(0, Get<int>(c, "FirstPulseTick"), "first pulse");
                Check.Equal(300, Get<int>(c, "PulseIntervalTicks"), "fixed spacing");
                Check.Equal(2400, Get<int>(c, "LastPulseTick"), "last pulse before expiry");
                Check.Equal(1, Get<int>(p, "PatientLimit"), "Purify one patient");
                Check.Equal(2, Get<int>(p, "SharedPositiveOperationLimit"), "Purify scars/conditions/addictions share count");
            }
        });
        yield return new("ReforgeSupportWound.InnateHalfPaidAndOrdinaryHandsOnly", _ =>
        {
            Near(2 * Get<float>(Policy(rank: 0)!, "Scalar"), Get<float>(Policy(rank: 1)!, "Scalar"), "rank0 half paid1");
            var a = Policy(hands: 5, arcane: 99)!; var c = Policy(1, hands: 5, arcane: 10)!; var p = Policy(2, hands: 5, arcane: 2)!;
            Near(46.2f, Get<float>(a, "WoundHpPerOperation"), "AH Hands10%, no arcane potency");
            Near(46.2f, Get<float>(a, "WoundHpBudgetPerPatient"), "AH Hands bounded cast");
            Near(198, Get<float>(c, "WoundHpPerOperation"), "Circle Hands and arcane amount");
            Near(39.6f, Get<float>(c, "WoundHpBudgetPerPatient"), "Circle A cannot raise lifetime cap");
            Near(1, Get<float>(p, "OrdinaryWoundMultiplier"), "Hands never amplifies Purify branches");
            Near(2, Get<float>(p, "ArcaneFactor"), "validated A for later lawful branch adapter");
            Near(0, Get<float>(p, "WoundHpBudgetPerPatient"), "no generic Purify HP budget");
        });
        yield return new("ReforgeSupportWound.InvalidPolicyRefuses", _ =>
        {
            foreach (var v in new[] { (-1, 0, 0), (3, 0, 0), (int.MaxValue, 3, 0), (0, -1, 0), (0, 4, 0), (1, 0, -1), (2, 0, 6) })
                Check.Equal<object?>(null, Policy(v.Item1, v.Item2, v.Item3), "invalid closed identity/rank");
            foreach (float a in new[] { 0f, -1f, float.NaN, float.PositiveInfinity, float.NegativeInfinity })
                foreach (int kind in new[] { 0, 1, 2 }) Check.Equal<object?>(null, Policy(kind, arcane: a), "positive finite arcane required");
            Check.Equal<object?>(null, Policy(1, arcane: float.MaxValue), "nonfinite derived Circle amount refuses");
        });
        yield return new("ReforgeSupportWound.ImmutableClosedDescriptors", _ =>
        {
            foreach (int kind in new[] { 0, 1, 2 }) Immutable(Policy(kind)!);
            Check.Equal(false, T("PriestCorePolicy").GetConstructors(F).Any(x => !x.IsPrivate), "only closed factory constructs descriptor");
        });
        yield return new("ReforgeSupportWound.SharedPrimitiveConsumesAuthoredAHAndCircleAmounts", _ =>
        {
            using var w = new World(100);
            var ah = Policy(rank: 0)!; Hp(12.6f, Apply(Ready(w, Get<float>(ah, "WoundHpPerOperation"))));
            var circle = Policy(1, rank: 0)!; Hp(5.4f, Apply(Ready(w, Get<float>(circle, "WoundHpPerOperation"))));
            Near(82, w.Injury.Severity, "same actual native wound algorithm used twice with distinct authored descriptors");
            Check.Equal(2, w.Callback.Calls, "native comp callback for each native Heal");
        });
        yield return new("ReforgeSupportWound.NativePartialHealAndImmutableResult", _ =>
        {
            using var w = new World(); var result = Apply(Ready(w));
            Hp(3, result, trusted:true); Near(7, w.Injury.Severity, "real native severity setter ran"); Immutable(result);
            Check.Equal(1, w.Callback.Calls, "actual native Heal invoked comp once");
            Near(3, w.Callback.LastAmount, "native call received bounded request");
        });
        yield return new("ReforgeSupportWound.NativeFullRemovalAndRequestCap", _ =>
        {
            using (var w = new World(2))
            {
                w.Callback.After = () => { if (w.Injury.Severity == 0) w.Patient.health.RemoveHediff(w.Injury); };
                Hp(2, Apply(Ready(w, 100)), trusted:true); Near(2, w.Callback.LastAmount, "request capped at actual selected wound severity");
                Near(0, w.Injury.Severity, "native severity reaches zero");
                Check.Equal(false, w.Patient.health.hediffSet.hediffs.Contains(w.Injury), "actual native RemoveHediff executes");
            }
            using var swapped = new World(2); swapped.Callback.After = () => swapped.Mutate("replacedInjury");
            Hp(0, Apply(Ready(swapped, 100)), trusted:false); // A replacement reusing the captured identity is unprovable.
        });
        yield return new("ReforgeSupportWound.NativeZeroSeverityStillPresent", _ =>
        {
            using var w = new World(2); Hp(2, Apply(Ready(w, 2)),trusted:true);
            Near(0, w.Injury.Severity, "full native healing may precede periodic removal");
            Check.Equal<object?>(null, Prepare(w.Patient, w.Injury, 1, () => true), "zero severity cannot prepare another operation");
        });
        yield return new("ReforgeSupportWound.InvalidInputsRefuseWithoutNativeCall", _ =>
        {
            using var w = new World();
            Check.Equal<object?>(null, Prepare(null, w.Injury, 1, () => true), "null patient");
            Check.Equal<object?>(null, Prepare(w.Patient, null, 1, () => true), "null injury");
            Check.Equal<object?>(null, Prepare(w.Patient, w.Injury), "null required authority");
            Check.Equal<object?>(null, Prepare(w.Patient, w.Injury, 1, () => false), "current preparation authority required");
            w.Patient.health.hediffSet.hediffs.Add(null!);
            Check.Equal<object?>(null, Prepare(w.Patient, w.Injury, 1, () => true), "null unrelated health entry refuses before native anatomy traversal");
            w.Patient.health.hediffSet.hediffs.Remove(null!);
            foreach (float amount in new[] { 0f, -1, float.NaN, float.PositiveInfinity, float.NegativeInfinity })
                Check.Equal<object?>(null, Prepare(w.Patient, w.Injury, amount, () => true), "finite positive request");
            foreach (float severity in new[] { 0f, -1, float.NaN, float.PositiveInfinity })
            {
                FleshStatTests.Set(w.Injury, "severityInt", severity);
                Check.Equal<object?>(null, Prepare(w.Patient, w.Injury, 1, () => true), "finite positive wound");
            }
            Check.Equal(0, w.Callback.Calls, "invalid input never reached native Heal");
        });
        yield return new("ReforgeSupportWound.IneligibleSelectedWoundsRefuse", _ =>
        {
            foreach (string why in new[] { "dead", "destroyed", "health", "wrongPatient", "removed", "scar", "missing", "missingAncestor", "foreignPart", "nullPart" })
            {
                using var w = new World(); w.Mutate(why);
                Check.Equal<object?>(null, Prepare(w.Patient, w.Injury, 3, () => true), "refuses " + why);
                Check.Equal(0, w.Callback.Calls, "no native heal on " + why);
            }
        });
        yield return new("ReforgeSupportWound.StalePreparedOperationNeverRetargets", _ =>
        {
            foreach (string why in new[] { "dead", "destroyed", "health", "wrongPatient", "removed", "scar", "missing", "missingAncestor", "foreignPart", "nullPart", "severity", "body", "partDef", "partParent", "ancestorDef", "ancestorParent", "pawnId", "injuryId", "replacedInjury" })
            {
                using var w = new World(); var op = Ready(w); w.Mutate(why);
                Hp(0, Apply(op), completed: false); Hp(0, Apply(op), completed: false, authorized: false);
                Check.Equal(0, w.Callback.Calls, "stale exact selection refuses " + why);
            }
        });
        yield return new("ReforgeSupportWound.PostNativeRecipientMutationCannotCountHP", _ =>
        {
            foreach (string why in new[] { "dead", "destroyed", "health", "wrongPatient", "scar", "missing", "missingAncestor", "foreignPart", "nullPart", "body", "partDef", "partParent", "ancestorDef", "ancestorParent", "pawnId", "injuryId", "nonfinite" })
            {
                using var w = new World(); var op = Ready(w); w.Callback.After = () => w.Mutate(why);
                Hp(0, Apply(op),trusted:false); Check.Equal(1, w.Callback.Calls, "native call completed before unprovable result " + why);
            }
        });
        yield return new("ReforgeSupportWound.LatchPrecedesReentrantGuardAndNativeCallbacks", _ =>
        {
            using var w = new World(); object? op = null; object? nestedGuard = null; object? nestedNative = null;
            op = Ready(w, authority: () => { if (op != null) nestedGuard = Apply(op); return true; });
            w.Callback.After = () => nestedNative = Apply(op);
            Hp(3, Apply(op),trusted:true); Hp(0, nestedGuard!, false, false,trusted:false); Hp(0, nestedNative!, false, false,trusted:false);
            Hp(0, Apply(op), false, false); Check.Equal(1, w.Callback.Calls, "single use includes guard and native reentrancy plus replay");
        });
        yield return new("ReforgeSupportWound.ExecutionAuthorityLossSpendsLatch", _ =>
        {
            using var w = new World(); bool authority = true; var op = Ready(w, authority: () => authority);
            authority = false; Hp(0, Apply(op), false, false); authority = true;
            Hp(0, Apply(op), false, false); Near(10, w.Injury.Severity, "authority failure never healed and cannot retry");
        });
        yield return new("ReforgeSupportWound.GuardMutationCannotSlipStaleSelection", _ =>
        {
            using (var w = new World())
            {
                int calls = 0;
                var op = Ready(w, authority: () => { if (++calls == 2) w.Mutate("severity"); return true; });
                Hp(0, Apply(op), false); Check.Equal(0, w.Callback.Calls, "revalidate after authorization callback");
            }
            foreach (int guardCall in new[] { 1, 2, 3 })
            {
                using var w = new World(); int calls = 0;
                Func<bool> guard = () => { if (++calls == guardCall) w.Patient.health.hediffSet.hediffs.Add(null!); return true; };
                if (guardCall == 1)
                    Check.Equal<object?>(null, Prepare(w.Patient, w.Injury, 3, guard), "Prepare guard null mutation refuses without native traversal");
                else
                {
                    var op = Ready(w, authority: guard);
                    Hp(0, Apply(op), completed: guardCall == 3);
                    w.Patient.health.hediffSet.hediffs.Remove(null!);
                    Hp(0, Apply(op), false, false);
                }
                Check.Equal(guardCall == 3 ? 1 : 0, w.Callback.Calls, "null mutation counts no HP and permits no repeated native Heal");
            }
        });
        yield return new("ReforgeSupportWound.NativeCompletionAndLostAuthorityAreSeparate", _ =>
        {
            using var w = new World(); bool authority = true;
            var op = Ready(w, authority: () => authority); w.Callback.After = () => authority = false;
            Hp(3, Apply(op), true, false); Near(7, w.Injury.Severity, "actual bounded HP remains visible after callback-owned loss");
            Hp(0, Apply(op), false, false);
        });
        yield return new("ReforgeSupportWound.ObservedNetEffectBoundsCallbackRecoveryAndReinjury", _ =>
        {
            foreach (var v in new[] { (2f, 1f), (-5f, 3f), (5f, 0f) })
            {
                using var w = new World(); w.Callback.After = () => w.Injury.Severity += v.Item1;
                Hp(v.Item2, Apply(Ready(w)),trusted:true); // Extra nested recovery is NOT exclusive attribution or XP proof.
            }
            using var removed = new World(); removed.Callback.After = () => removed.Patient.health.RemoveHediff(removed.Injury);
            Hp(0, Apply(Ready(removed)),trusted:false); // Removed while positive: disappearance is not a proved full heal.
        });
        yield return new("ReforgeSupportWound.NativeExceptionPropagatesWithoutRetry", _ =>
        {
            using var w = new World(); var op = Ready(w); var expected = new InvalidOperationException("native comp failure");
            w.Callback.After = () => throw expected;
            try { Apply(op); throw new Exception("native exception swallowed"); }
            catch (TargetInvocationException e) when (ReferenceEquals(e.InnerException, expected)) { }
            Near(7, w.Injury.Severity, "native partial mutation preserved, no rollback");
            Hp(0, Apply(op), false, false); Check.Equal(1, w.Callback.Calls, "exception left operation spent");
        });
        yield return new("ReforgeSupportWound.GuardExceptionAlsoSpendsLatch", _ =>
        {
            using var w = new World(); bool fail = false; var expected = new InvalidOperationException("guard failure");
            var op = Ready(w, authority: () => fail ? throw expected : true); fail = true;
            try { Apply(op); throw new Exception("guard exception swallowed"); }
            catch (TargetInvocationException e) when (ReferenceEquals(e.InnerException, expected)) { }
            fail = false; Hp(0, Apply(op), false, false); Check.Equal(0, w.Callback.Calls, "guard exception cannot retry native");
        });
    }
    public sealed class CallbackComp : HediffComp
    {
        public int Calls;
        public float LastAmount;
        public Action? After;
        public override void CompPostInjuryHeal(float amount) { Calls++; LastAmount = amount; After?.Invoke(); }
    }
    // Plain native Hediff_Injury.Heal, Severity, CanHealNaturally and RemoveHediff run.
    // Only renderer cache invalidation and unrelated health/death/job scheduling are suppressed.
    static World? active;
    static bool Cache(HediffSet __instance) => active == null || !(ReferenceEquals(__instance, active.OriginalHealth.hediffSet)
        || ReferenceEquals(__instance, active.Patient.health?.hediffSet) || ReferenceEquals(__instance, active.OtherPatient.health.hediffSet));
    static bool State(Pawn_HealthTracker __instance) => active == null || !(ReferenceEquals(__instance, active.OriginalHealth)
        || ReferenceEquals(__instance, active.Patient.health) || ReferenceEquals(__instance, active.OtherPatient.health));
    static bool Removed(Hediff_Injury __instance) => active == null || !ReferenceEquals(__instance, active.Injury);
    sealed class World : IDisposable
    {
        internal readonly Pawn Patient;
        internal readonly Pawn OtherPatient;
        internal readonly Pawn_HealthTracker OriginalHealth;
        internal readonly Hediff_Injury Injury;
        internal readonly CallbackComp Callback;
        internal readonly BodyPartRecord Root, Part;
        readonly Type harmonyType = Assembly.Load("0Harmony").GetType("HarmonyLib.Harmony")!;
        readonly object harmony;
        readonly string id = "rwom.support-wound.fixture." + Guid.NewGuid();
        internal World(float severity = 10)
        {
            var race = (ThingDef)RuntimeHelpers.GetUninitializedObject(typeof(ThingDef)); race.race = new RaceProperties();
            Root = new BodyPartRecord { def = new BodyPartDef { defName = "WoundRoot" } };
            Part = new BodyPartRecord { def = new BodyPartDef { defName = "WoundPart" }, parent = Root };
            Root.parts.Add(Part); var body = new BodyDef { corePart = Root }; body.AllParts.AddRange([Root, Part]); race.race.body = body;
            Patient = new Pawn { def = race, thingIDNumber = 251 }; OriginalHealth = Patient.health = new Pawn_HealthTracker(Patient);
            OtherPatient = new Pawn { def = race, thingIDNumber = 252 }; OtherPatient.health = new Pawn_HealthTracker(OtherPatient);
            Patient.needs = new Pawn_NeedsTracker(Patient); OtherPatient.needs = new Pawn_NeedsTracker(OtherPatient);
            Injury = new Hediff_Injury { pawn = Patient, Part = Part, loadID = 701, def = new HediffDef { defName = "NaturalWound", maxSeverity = 10000 } };
            Callback = new CallbackComp { parent = Injury, props = new HediffCompProperties() };
            Injury.comps = [Callback]; Injury.Severity = severity; Patient.health.hediffSet.hediffs.Add(Injury);
            harmony = Activator.CreateInstance(harmonyType, id)!; active = this;
            Patch(typeof(HediffSet).GetMethod("DirtyCache")!, nameof(Cache));
            Patch(typeof(Pawn_HealthTracker).GetMethod("CheckForStateChange")!, nameof(State));
            Patch(typeof(Hediff_Injury).GetMethod("PostRemoved")!, nameof(Removed));
        }
        void Patch(MethodBase method, string name)
        {
            var hm = harmonyType.Assembly.GetType("HarmonyLib.HarmonyMethod")!;
            var prefix = Activator.CreateInstance(hm, typeof(ReforgeSupportWoundTests).GetMethod(name, F)!)!;
            harmonyType.GetMethod("Patch")!.Invoke(harmony, [method, prefix, null, null, null]);
        }
        internal void Mutate(string why)
        {
            switch (why)
            {
                case "dead": FleshStatTests.Set(Patient.health, "healthState", PawnHealthState.Dead); break;
                case "destroyed": FleshStatTests.Set(Patient, "mapIndexOrState", (sbyte)-2); break;
                case "health": Patient.health = new Pawn_HealthTracker(Patient); break;
                case "wrongPatient": Injury.pawn = OtherPatient; break;
                case "removed": Patient.health.hediffSet.hediffs.Remove(Injury); break;
                case "scar": var scar = new HediffComp_GetsPermanent { parent = Injury, props = new HediffCompProperties_GetsPermanent() }; Injury.comps.Add(scar); scar.IsPermanent = true; break;
                case "missing": Patient.health.hediffSet.hediffs.Add(new Hediff_MissingPart { pawn = Patient, Part = Part }); break;
                case "missingAncestor": Patient.health.hediffSet.hediffs.Add(new Hediff_MissingPart { pawn = Patient, Part = Root }); break;
                case "foreignPart": Injury.Part = new BodyPartRecord { def = Part.def }; break;
                case "nullPart": Injury.Part = null; break;
                case "severity": Injury.Severity = 9; break;
                case "body": Patient.def.race.body = new BodyDef { corePart = Root }; break;
                case "partDef": Part.def = new BodyPartDef(); break;
                case "partParent": Part.parent = null; break;
                case "ancestorDef": Root.def = new BodyPartDef(); break;
                case "ancestorParent": Root.parent = new BodyPartRecord { def = Root.def }; break;
                case "pawnId": Patient.thingIDNumber++; break;
                case "injuryId": Injury.loadID++; break;
                case "replacedInjury": Patient.health.hediffSet.hediffs.Remove(Injury); Patient.health.hediffSet.hediffs.Add(new Hediff_Injury { pawn = Patient, Part = Part, def = Injury.def, loadID = Injury.loadID }); break;
                case "nonfinite": FleshStatTests.Set(Injury, "severityInt", float.NaN); break;
                default: throw new ArgumentException(why);
            }
        }
        public void Dispose() { active = null; harmonyType.GetMethod("UnpatchAll")!.Invoke(harmony, [id]); }
    }
}
