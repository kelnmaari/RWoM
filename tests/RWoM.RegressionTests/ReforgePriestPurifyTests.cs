using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Xml;
using RimWorld;
using TorannMagic;
using TorannMagic.TMDefs;
using Verse;
using Verse.AI;

namespace RWoM.RegressionTests;

internal static class ReforgePriestPurifyTests
{
    const BindingFlags F = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    static Type T(string name) => Check.NotNull(typeof(MagicAbility).Assembly.GetType("TorannMagic.Reforge." + name), "owned Priest " + name);
    static object? Call(string type, string method, params object?[] args) => T(type).GetMethod(method, F)!.Invoke(null, args);
    static V Get<V>(object value, string name) => (V)value.GetType().GetProperty(name, F)!.GetValue(value)!;
    static object Policy(int rank = 3, float arcane = 1, int hands = 0, int kind = 2) => Call("PriestCorePolicy", "Create", Enum.ToObject(T("PriestCoreKind"), kind), rank, hands, arcane)!;
    static object? Create(World w, Func<bool>? authority, object? policy = null, Pawn? patient = null) => Call("PriestPurify", "Create", w.Caster, patient ?? w.Patient, policy ?? Policy(), authority);
    static object Ready(World w, Func<bool>? authority = null, object? policy = null, Pawn? patient = null) => Check.NotNull(Create(w, authority ?? (() => true), policy, patient), "closed Purify prepared");
    static object Execute(object op) => op.GetType().GetMethod("Execute", F)!.Invoke(op, null)!;
    static void Near(float x, float y, string why) => FleshStatTests.Near(x, y, why);
    static void Result(object r, int operations, float scars = 0, float ailments = 0, float addictions = 0, int removed = 0, bool authority = true, bool completed = true)
    {
        Check.Equal(operations, Get<int>(r, "PositiveOperations"), "strict shared positive operations");
        Near(scars, Get<float>(r, "ScarSeverityReduced"), "scar reduction is not natural wound HP");
        Near(ailments, Get<float>(r, "AilmentSeverityReduced"), "native ailment reduction");
        Near(addictions, Get<float>(r, "AddictionSeverityReduced"), "native chemical severity reduction");
        Check.Equal(removed, Get<int>(r, "RemovedConditions"), "exact native removal separate from numerical reduction");
        Check.Equal(authority, Get<bool>(r, "AuthorityCurrent"), "combined current authority");
        Check.Equal(completed, Get<bool>(r, "NativeOperationsCompleted"), "native completion");
    }
    public static IEnumerable<TestCase> Cases()
    {
        RuntimeHelpers.RunClassConstructor(typeof(BodyPartTagDefOf).TypeHandle);
        RuntimeLog.AcceptHeadlessDefOfInitialization("BodyPartTagDefOf");
        return CasesCore().Select(test => new TestCase(test.Name, f => { T("PriestPurify"); test.Body(f); }));
    }
    static IEnumerable<TestCase> CasesCore()
    {
        yield return new("ReforgePriestPurify.ScarBranchesRankArcaneAndHands", f =>
        {
            foreach (var v in new[] { (0, 1f, 5, .9f, 2.4f), (1, 1f, 0, 1.8f, 4.8f), (2, 2f, 5, 4.8f, 12.8f), (3, 1f, 0, 3f, 8f) })
            {
                using var w = new World(f); var a = w.Scar(20, w.Parts[0]); var b = w.Scar(20, w.Parts[1]); var natural = w.Scar(5, w.Parts[2], natural: true);
                Result(Execute(Ready(w, policy: Policy(v.Item1, v.Item2, v.Item3))), 2, scars: v.Item4 + v.Item5);
                Near(20 - v.Item4, a.Severity, "consciousness source native scar"); Near(20 - v.Item5, b.Severity, "other native scar"); Near(5, natural.Severity, "natural injuries excluded");
            }
        });
        yield return new("ReforgePriestPurify.StrictTwoSamePartAndAnatomyIdOrder", f =>
        {
            using var w = new World(f); var a = w.Scar(20, w.Parts[1], id: 40); var b = w.Scar(20, w.Parts[1], id: 10); var c = w.Scar(20, w.Parts[1], id: 30); var d = w.Scar(20, w.Parts[2], id: 0);
            Result(Execute(Ready(w)), 2, scars: 16); Check.Equal("10,30", string.Join(',', w.HealOrder), "actual anatomy then native ID, including strict same-part cap"); Near(20, a.Severity, "third same-part denied"); Near(20, d.Severity, "later anatomy denied despite lower ID"); Near(12, b.Severity, "native scar Heal"); Near(12, c.Severity, "second native scar Heal");
        });
        yield return new("ReforgePriestPurify.PartialAndSharedCrossGroupCap", f =>
        {
            using var w = new World(f); var scar = w.Scar(.4f); var ailment = w.Ailment("Cataract", 5); var addiction = w.Addiction("Alcohol", 5);
            Result(Execute(Ready(w)), 2, scars: .4f, ailments: 1.3f); Near(0, scar.Severity, "partial native scar reduction"); Near(3.7f, ailment.Severity, "configured ailment second"); Near(5, addiction.Severity, "addiction denied by shared cap");
        });
        yield return new("ReforgePriestPurify.ActualConfiguredAilmentTable", f =>
        {
            foreach (var v in new[] { ("Cataract", 1.3f), ("HearingLoss", 1.3f), ("ToxicBuildup", 1.3f), ("Blindness", .9f), ("Cirrhosis", .9f), ("ChemicalDamageModerate", .9f), ("Frail", .85f), ("BadBack", .85f), ("Carcinoma", .85f), ("ChemicalDamageSevere", .85f), ("Alzheimers", .6f), ("Dementia", .6f), ("HeartArteryBlockage", .6f), ("PsychicShock", .6f), ("CatatonicBreakdown", .6f) })
            {
                using var w = new World(f); var h = w.Ailment(v.Item1, 5); Result(Execute(Ready(w, policy: Policy(0))), 1, ailments: v.Item2 * .3f); Near(5 - v.Item2 * .3f, h.Severity, "actual configured table " + v.Item1); Check.Equal(0, w.Chances.Count, "numeric table never rolls");
            }
        });
        yield return new("ReforgePriestPurify.DiscreteChanceClampBeforeScalarAndFailureContinues", f =>
        {
            foreach (var v in new[] { ("Asthma", 0, 1f, .3f), ("Asthma", 1, 100f, .6f), ("Abasia", 0, 1f, .12f), ("Abasia", 1, 2f, .48f), ("Abasia", 3, 1f, .4f) })
            foreach (bool success in new[] { false, true })
            {
                using var w = new World(f); var h = w.Ailment(v.Item1, .8f, part: w.Parts[0]); var next = w.Ailment("Cataract", 5, part: w.Parts[1]);
                Rand.PushState(Seed(v.Item4, success)); object r; try { r = Execute(Ready(w, policy: Policy(v.Item2, v.Item3))); } finally { Rand.PopState(); }
                Check.Equal(1, w.Chances.Count, "one native Rand.Chance per selected condition"); Near(v.Item4, w.Chances[0], "clamp native chance times A before scalar");
                Check.Equal(!success, w.Contains(h), "actual discrete RemoveHediff result"); Check.Equal(success ? 2 : 1, Get<int>(r, "PositiveOperations"), "failed chance continues without slot"); Check.Equal(success ? 1 : 0, Get<int>(r, "RemovedConditions"), "discrete result"); Check.Equal(true, next.Severity < 5, "later numerical operation continues");
            }
        });
        yield return new("ReforgePriestPurify.ConfiguredGatesAndMalformedPowerRefuseBeforeRoll", f =>
        {
            foreach (string bad in new[] { "skill", "power", "negativegate", "highgate", "substring", "duplicate", "powernumber", "nan", "replacement", "replacementseverity" })
            {
                using var w = new World(f); var h = w.Ailment("Asthma", 1); var entry = w.Entry("Asthma");
                switch (bad) { case "skill": entry.requiredSkillName = "TM_CureDisease_ver"; break; case "power": entry.powerSkillName = "Arbitrary"; break; case "negativegate": entry.requiredSkillLevel = -1; break; case "highgate": entry.requiredSkillLevel = 4; break; case "substring": entry.containsDefnameString = true; break; case "duplicate": w.Category.ailments.Add(entry); break; case "powernumber": entry.chanceToRemove = 10; break; case "nan": entry.powerSkillAdjustment = float.NaN; break; case "replacement": entry.replacementHediffDefname = "ROM_Undead"; break; case "replacementseverity": entry.replacementHediffDefname = "Cataract"; entry.replacementHediffSeverity = float.NaN; break; }
                Result(Execute(Ready(w)), 0); Near(1, h.Severity, bad + " untouched"); Check.Equal(true, w.Contains(h), bad + " remains"); Check.Equal(0, w.Chances.Count, bad + " refused before RNG, no fallback");
            }
        });
        yield return new("ReforgePriestPurify.ClosedIdentityNoDiseaseOrSubstringCures", f =>
        {
            using var w = new World(f); foreach (string name in new[] { "Infection", "Flu", "AddonAsthma", "AddonToxicBuildup", "ROM_UndeadAdapter" }) { w.Def(name); w.Ailment(name, 2); }
            w.Category.ailments.Add(new TM_CategoryHediff { hediffDefname = "AddonAsthma", removeOnCure = true });
            Result(Execute(Ready(w)), 0); Check.Equal(0, w.Chances.Count, "unknown configured and Druid disease never rolled");
            var canonical = w.Ailment("Cataract", 2); canonical.def = new HediffDef { defName = "Cataract", maxSeverity = 10 }; Result(Execute(Ready(w)), 0); Near(2, canonical.Severity, "same name foreign Def object refused");
            w.Patient.health.hediffSet.hediffs.Clear(); w.Category.ailments.Clear(); var fallback = w.Ailment("Cataract", 2); Result(Execute(Ready(w)), 1, ailments: 1.3f); Near(.7f, fallback.Severity, "canonical unconfigured native ailment uses same closed fallback table");
        });
        yield return new("ReforgePriestPurify.ValidConfiguredReplacementNativeAdjustOnce", f =>
        {
            foreach (bool discrete in new[] { true, false })
            {
                using var w = new World(f); var original = w.Ailment(discrete ? "Asthma" : "Cataract", .5f); var destination = w.Ailment("HearingLoss", .1f, part: w.Parts[2]);
                var entry = w.Entry(original.def.defName); entry.replacementHediffDefname = "HearingLoss"; entry.replacementHediffSeverity = .25f;
                Result(Execute(Ready(w)), 1, ailments: discrete ? 0 : .5f, removed: discrete ? 1 : 0); Near(.35f, destination.Severity, "native AdjustSeverity adds configured replacement exactly once"); Check.Equal(!discrete, w.Contains(original), "numerical crossing is not fabricated native removal");
            }
        });
        yield return new("ReforgePriestPurify.ReplacementRequiresObservedCureAndCurrentContext", f =>
        {
            foreach (bool stale in new[] { false, true })
            {
                using var w = new World(f); var h = w.Ailment("Asthma", .8f); var destination = w.Ailment("HearingLoss", 0, part: w.Parts[2]); var e = w.Entry("Asthma"); e.replacementHediffDefname = "HearingLoss"; e.replacementHediffSeverity = .25f;
                w.Removed(h).AfterRemove = () => { if (stale) w.Patient.health.hediffSet.hediffs.Add(h); else w.Relationship(FactionRelationKind.Hostile); };
                var r = Execute(Ready(w)); Near(0, destination.Severity, "uncertain removal or lost context cannot add replacement"); Check.Equal(0, Get<int>(r, "RemovedConditions") + (stale ? 0 : -1), "only proven exact removal counted"); Check.Equal(stale, Get<bool>(r, "AuthorityCurrent"), "actual native context loss terminal");
            }
            void LastGuardReplacement(bool discrete)
            {
                using var w = new World(f); var original = w.Ailment(discrete ? "Asthma" : "Cataract", .5f); var destination = w.Ailment("HearingLoss", 0); var later = w.Ailment("Blindness", 5);
                var entry = w.Entry(original.def.defName); entry.replacementHediffDefname = "HearingLoss"; entry.replacementHediffSeverity = .25f;
                int postCureGuards = 0;
                var op = Ready(w, () =>
                {
                    bool curedNow = discrete ? !w.Contains(original) : original.Severity == 0;
                    if (curedNow && ++postCureGuards == 2)
                    { if (discrete) w.Patient.health.hediffSet.hediffs.Add(original); else original.Severity = .5f; }
                    return true;
                });
                var r = Execute(op);
                Check.Equal(true, w.Contains(original), "same original is present after the final true replacement guard"); Near(.5f, original.Severity, "true guard annulled the current cure without identity tampering");
                Near(0, destination.Severity, "actual native replacement adjustment refused after last-guard reinsertion/restoration"); Near(4.1f, later.Severity, "valid later original uses remaining primary slot");
                Result(r, 2, ailments: discrete ? .9f : 1.4f, removed: discrete ? 1 : 0); // Earlier observed primary outcome is historical, never rolled back.
            }
            VerifyVectors(() => LastGuardReplacement(true), () => LastGuardReplacement(false));
        });
        yield return new("ReforgePriestPurify.ChemicalAliasesSingleReductionAndFallback", f =>
        {
            foreach (bool configured in new[] { true, false })
            foreach (var v in new[] { ("Alcohol", 1.2f), ("Smokeleaf", 1.2f), ("GoJuice", 1f), ("WakeUp", 1f), ("Psychite", 1f), ("Ambrosia", .6f), ("Luciferium", .6f) })
            {
                using var w = new World(f); if (!configured) w.Category.addictions.Clear(); var h = w.Addiction(v.Item1, 5);
                Result(Execute(Ready(w)), 1, addictions: v.Item2); Near(5 - v.Item2, h.Severity, "one exact chemical branch, never native overlapping generic fallback"); Check.Equal(0, w.Chances.Count, "numerical addictions don't roll");
            }
        });
        yield return new("ReforgePriestPurify.ChemicalConfiguredRefusalCannotLaunderThroughFallback", f =>
        {
            foreach (string bad in new[] { "gate", "unknown", "duplicatechemical", "foreigndef", "actualhediffkey", "customluci" })
            {
                using var w = new World(f); var h = w.Addiction(bad == "customluci" ? "Luciferium" : "Alcohol", 5);
                switch (bad) { case "gate": w.Category.addictions[0].requiredSkillName = "Arbitrary"; break; case "unknown": var custom = new ChemicalDef { defName = "CustomAlcohol", addictionHediff = h.def }; DefDatabase<ChemicalDef>.Clear(); DefDatabase<ChemicalDef>.Add(custom); break; case "duplicatechemical": DefDatabase<ChemicalDef>.Add(new ChemicalDef { defName = "Foreign", addictionHediff = h.def }); break; case "foreigndef": h.def = new HediffDef { defName = h.def.defName, maxSeverity = 10 }; break; case "actualhediffkey": w.Category.addictions.Add(new TM_CategoryHediff { hediffDefname = "AlcoholAddiction" }); break; case "customluci": w.Category.addictions.Add(new TM_CategoryHediff { hediffDefname = "Luciferium", removeOnCure = false, severityReduction = .15f, powerSkillAdjustment = .15f, requiredSkillLevel = 3 }); break; }
                Result(Execute(Ready(w)), 0); Near(5, h.Severity, bad + " exact chemical refusal");
            }
        });
        yield return new("ReforgePriestPurify.LuciferiumStrictBelowZeroOnly", f =>
        {
            foreach (var v in new[] { ("Luciferium", .5f, true), ("Luciferium", .6f, false), ("Luciferium", .7f, false), ("Alcohol", .5f, false) })
            {
                using var w = new World(f); var h = w.Addiction(v.Item1, v.Item2); var high = w.Ailment("LuciferiumHigh", 1);
                var r = Execute(Ready(w)); Check.Equal(!v.Item3, w.Contains(high), "only actual Luciferium fallback strictly below zero removes native high"); Check.Equal(1, Get<int>(r, "PositiveOperations"), "high cleanup belongs to same operation"); Near(Math.Max(0, v.Item2 - (v.Item1 == "Alcohol" ? 1.2f : .6f)), h.Severity, "actual severity setter");
            }
            VerifyVectors(() =>
            {
                using var w = new World(f);
                var addiction = w.Addiction("Luciferium", .5f); var high = w.Ailment("LuciferiumHigh", 1); var later = w.Addiction("Ambrosia", 5); int guardsAfterPrimary = 0;
                var r = Execute(Ready(w, () => { if (addiction.Severity == 0 && ++guardsAfterPrimary == 2) high.Severity = 2; return true; }));
                Check.Equal(true, w.Contains(high), "native cleanup cannot remove High changed during its last true guard"); Near(2, high.Severity, "stale High remains unchanged by cleanup"); Near(4.4f, later.Severity, "pre-auxiliary stale selection may skip while context remains valid");
                Result(r, 2, addictions: 1.1f);
            }, () =>
            {
                using var w = new World(f);
                var addiction = w.Addiction("Luciferium", .5f); var high = w.Ailment("LuciferiumHigh", 1); var later = w.Addiction("Ambrosia", 5); int guardsAfterPrimary = 0;
                var r = Execute(Ready(w, () => { if (addiction.Severity == 0 && ++guardsAfterPrimary == 2) addiction.Severity = .5f; return true; }));
                Near(.5f, addiction.Severity, "final true cleanup guard restored the primary addiction"); Check.Equal(true, w.Contains(high), "annulled primary cure cannot authorize actual High removal"); Near(1, high.Severity, "High remains while primary addiction is positive again"); Near(4.4f, later.Severity, "pre-auxiliary current-cure refusal preserves lawful remaining primary slot");
                Result(r, 2, addictions: 1.1f);
            }, () =>
            {
                using var w = new World(f);
                w.Addiction("Luciferium", .5f); var high = w.Ailment("LuciferiumHigh", 1); var later = w.Addiction("Ambrosia", 5);
                w.Removed(high).AfterRemove = () => high.def = new HediffDef { defName = "PurifyChangedDuringHighRemoval", maxSeverity = 10000 };
                var r = Execute(Ready(w));
                Check.Equal(false, w.Contains(high), "actual native High removal happened before callback identity uncertainty"); Near(5, later.Severity, "unprovable native cleanup cannot continue to a later original addiction");
                Result(r, 1, addictions: .5f, completed: false); Check.Equal(1, ((IEnumerable)Get<object>(r, "Outcomes")).Cast<object>().Count(), "only earlier proved primary outcome retained, no invented High result");
            });
        });
        yield return new("ReforgePriestPurify.NativeGeometryStrictRangeShootlineAndSelf", f =>
        {
            using var w = new World(f); w.Scar(5); w.Position(w.Patient, new(26, 0, 10)); Check.Equal<object?>(null, Create(w, () => true), "distance exactly16 refused");
            w.Position(w.Patient, new(25, 0, 10)); Check.NotNull(Create(w, () => true), "distance15 native clear shootline"); w.Block(w.Patient.Position, 10000); Check.Equal<object?>(null, Create(w, () => true), "native unwalkable target refused"); w.Block(w.Patient.Position, 0); w.Fog(w.Patient.Position, true); Check.Equal<object?>(null, Create(w, () => true), "native fogged target refused"); w.Fog(w.Patient.Position, false); w.Wall(); Check.Equal<object?>(null, Create(w, () => true), "native full wall blocks LOS and lean");
            w.Scar(5, patient: w.Caster); Result(Execute(Ready(w, patient: w.Caster)), 1, scars: 5); // Native self support bypasses external shootline.
        });
        yield return new("ReforgePriestPurify.RevalidateCurrentGeometryAndOrdinaryPatient", f =>
        {
            foreach (string mutation in new[] { "hostile", "range", "wall", "undead", "map" })
            {
                using var w = new World(f); var scar = w.Scar(5); var op = Ready(w);
                switch (mutation) { case "hostile": w.Relationship(FactionRelationKind.Hostile); break; case "range": w.Position(w.Patient, new(26, 0, 10)); break; case "wall": w.Position(w.Patient, new(25, 0, 10)); w.Wall(); break; case "undead": w.Patient.health.hediffSet.hediffs.Add(new Hediff { pawn = w.Patient, def = new HediffDef { defName = "ROM_VampFixture" }, loadID = 10000 }); break; case "map": FleshStatTests.Set(w.Patient, "mapIndexOrState", (sbyte)1); break; }
                Result(Execute(op), 0, authority: false, completed: false); Near(5, scar.Severity, mutation + " zero native harm"); Check.Equal(0, w.HealOrder.Count, mutation + " never calls old native offensive spell");
            }
        });
        yield return new("ReforgePriestPurify.ImmutableSnapshotStaleReplacedAndLateExcluded", f =>
        {
            using (var w = new World(f))
            {
                var first = w.Scar(1); var stale = w.Scar(2); var replaced = w.Ailment("Cataract", 3); var chemical = w.Addiction("Alcohol", 3);
                w.Callback(first).AfterHeal = () => { stale.Severity = 7; w.Patient.health.hediffSet.hediffs.Remove(replaced); w.Ailment("Cataract", 9, id: replaced.loadID); w.Patient.health.hediffSet.hediffs.Remove(chemical); w.Addiction("Alcohol", 9, id: chemical.loadID); w.Scar(99); };
                Result(Execute(Ready(w)), 1, scars: 1); Near(7, stale.Severity, "mutated original skipped while context valid"); Check.Equal(1, w.HealOrder.Count, "late conditions excluded");
            }
            using (var w = new World(f))
            {
                var uncertain = w.Scar(5); var later = w.Scar(5); var ailment = w.Ailment("Cataract", 5);
                w.Callback(uncertain).AfterHeal = () => uncertain.def = new HediffDef { defName = "PurifyChangedDuringNativeHeal", maxSeverity = 10000 };
                var result = Execute(Ready(w));
                Near(0, uncertain.Severity, "first actual native Heal occurred before identity uncertainty");
                Near(5, later.Severity, "post-native identity uncertainty cannot resume later original scar"); Near(5, ailment.Severity, "uncertain first owned effect cannot permit a third actual mutation");
                Result(result, 0, completed: false); Check.Equal(1, w.HealOrder.Count, "uncertain observation terminates whole cast without inventing a useful outcome");
            }
        });
        yield return new("ReforgePriestPurify.NoOpDoesNotSpendSlot", f =>
        {
            using var w = new World(f); var noOp = w.Scar(5); w.Callback(noOp).AfterHeal = () => noOp.Severity = 5; var scar = w.Scar(2); var ailment = w.Ailment("Cataract", 5);
            Result(Execute(Ready(w)), 2, scars: 2, ailments: 1.3f); Near(5, noOp.Severity, "observed no-op not counted"); Near(0, scar.Severity, "later scar gets slot"); Near(3.7f, ailment.Severity, "later ailment gets slot");
        });
        yield return new("ReforgePriestPurify.GuardAndNativeReentrySpent", f =>
        {
            using var w = new World(f); var scar = w.Scar(2); w.Ailment("Cataract", 5); object? op = null;
            op = Ready(w, () => { if (op != null) Result(Execute(op), 0, authority: false, completed: false); return true; }); w.Callback(scar).AfterHeal = () => Result(Execute(op!), 0, authority: false, completed: false);
            Result(Execute(op), 2, scars: 2, ailments: 1.3f); Check.Equal(1, w.HealOrder.Count, "only actual single selected scar Heal");
        });
        yield return new("ReforgePriestPurify.FirstTransientAuthorityDenialTerminal", f =>
        {
            foreach (bool denied in new[] { false, true })
            {
                using var w = new World(f); var a = w.Scar(2); var b = w.Scar(3); int calls = 0;
                var op = Ready(w, () => ++calls != 3 || !denied); var r = Execute(op);
                Check.Equal(!denied, Get<bool>(r, "AuthorityCurrent"), "first inner operation refusal is sticky");
                Near(denied ? 2 : 0, a.Severity, "guard revalidated directly before first native mutation"); Near(denied ? 3 : 0, b.Severity, "later condition cannot resume after transient refusal"); if (denied) Check.Equal(3, calls, "no authority callback after first refusal");
                int saved = calls; Result(Execute(op), 0, authority: false, completed: false); Check.Equal(saved, calls, "spent replay has no callback");
            }
        });
        yield return new("ReforgePriestPurify.NativeCallbackContextLossStopsRemainingGroups", f =>
        {
            using var w = new World(f); var scar = w.Scar(2); var ailment = w.Ailment("Asthma", 1); var addiction = w.Addiction("Alcohol", 3);
            w.Callback(scar).AfterHeal = () => w.Relationship(FactionRelationKind.Hostile); Result(Execute(Ready(w)), 1, scars: 2, authority: false); Near(1, ailment.Severity, "later ailment untouched"); Near(3, addiction.Severity, "later addiction untouched"); Check.Equal(0, w.Chances.Count, "no chance after native context lost");
        });
        yield return new("ReforgePriestPurify.ExceptionsLeaveWholeOperationSpent", f =>
        {
            foreach (bool native in new[] { false, true })
            {
                using var w = new World(f); var scar = w.Scar(2); bool throwing = false; var expected = new InvalidOperationException("Purify callback uncertainty"); var op = Ready(w, () => throwing && !native ? throw expected : true); throwing = true; if (native) w.Callback(scar).AfterHeal = () => throw expected;
                try { Execute(op); throw new Exception("callback exception swallowed"); } catch (TargetInvocationException e) when (ReferenceEquals(e.InnerException, expected)) { }
                throwing = false; Result(Execute(op), 0, authority: false, completed: false); Check.Equal(native ? 1 : 0, w.HealOrder.Count, "no retry after uncertain native mutation");
            }
        });
        yield return new("ReforgePriestPurify.ClosedFactoryIdsAndFiniteDerivedAmount", f =>
        {
            using var w = new World(f); Check.Equal<object?>(null, Create(w, null), "authority required"); Check.Equal<object?>(null, Create(w, () => true, Policy(kind: 0)), "actual Purify policy only"); int guards = 0; Check.NotNull(Create(w, () => { guards++; return true; }), "closed factory"); Check.Equal(0, guards, "factory cannot callback before cast latch"); Check.Equal(false, T("PriestPurify").GetConstructors(F).Any(c => !c.IsPrivate), "closed constructor");
            var a = w.Scar(5, id: 0); var b = w.Scar(5, id: 1); b.loadID = a.loadID; Result(Execute(Ready(w)), 0, completed: false); b.loadID = -1; Result(Execute(Ready(w)), 0, completed: false); b.loadID = 1; Result(Execute(Ready(w, policy: Policy(3, float.MaxValue))), 0); Near(5, a.Severity, "nonfinite derived numerical amount refused");
            Result(Execute(Ready(w)), 2, scars: 10); Near(0, a.Severity, "native ID zero supported");
            var finiteScaled = w.Scar(5, w.Parts[0], id: 2); Result(Execute(Ready(w, policy: Policy(0, float.MaxValue))), 1, scars: 5); Near(0, finiteScaled.Severity, "finite table*s*A survives overflow of unused table*A intermediate");
        });
        yield return new("ReforgePriestPurify.ImmutableActualOutcomesAndDormant", f =>
        {
            using var w = new World(f); var scar = w.Scar(2, id: 0); var asthma = w.Ailment("Asthma", .8f); var op = Ready(w); var r = Execute(op); Result(r, 2, scars: 2, removed: 1);
            Check.Equal(false, op is IExposable || r is IExposable, "unsaved dormant mechanics"); Check.Equal(false, r.GetType().GetProperties(F).Any(p => p.GetSetMethod(true) != null), "result has no setters"); Check.Equal(true, r.GetType().GetFields(F).Where(x => !x.IsStatic).All(x => x.IsInitOnly), "result readonly");
            var outcomes = ((IEnumerable)Get<object>(r, "Outcomes")).Cast<object>().ToArray(); Check.Equal(2, outcomes.Length, "immutable per-condition outcomes"); Check.Equal(0, Get<int>(outcomes[0], "ConditionId"), "stable original native identity"); Near(2, Get<float>(outcomes[0], "SeverityReduction"), "scar numerical result"); Check.Equal(true, Get<bool>(outcomes[1], "ConditionRemoved"), "whole actual native removal distinct"); Check.Equal(asthma.loadID, Get<int>(outcomes[1], "ConditionId"), "exact removed original");
        });
    }
    static int Seed(float chance, bool success)
    {
        for (int i = 1; i < 10000; i++) { Rand.PushState(i); bool actual; try { actual = Rand.Value < chance; } finally { Rand.PopState(); } if (actual == success) return i; }
        throw new Exception("no native seed for chance branch");
    }
    static void VerifyVectors(params Action[] vectors)
    {
        var failures = new List<Exception>();
        foreach (var vector in vectors) { try { vector(); } catch (Exception e) { failures.Add(e); } }
        if (failures.Count > 0) throw new AggregateException("Purify auxiliary native boundary controls", failures);
    }
    static World? active;
    static bool Cache(HediffSet __instance) => active == null || !active.Own(__instance);
    static bool State(Pawn_HealthTracker __instance) => active == null || !active.Own(__instance);
    static void Chance(float chance) { active?.Chances.Add(chance); } // Observer only; native RNG/result never replaced.
    public sealed class CallbackComp : HediffComp
    {
        public Action? AfterHeal, AfterRemove;
        public override void CompPostInjuryHeal(float amount) { active!.HealOrder.Add(parent.loadID); AfterHeal?.Invoke(); }
        public override void CompPostPostRemoved() => AfterRemove?.Invoke();
    }
    sealed class World : IDisposable
    {
        internal readonly Pawn Caster, Patient;
        internal readonly Map Map;
        internal readonly Faction Faction = new() { def = new FactionDef { defName = "PurifyFaction" } }, OtherFaction = new() { def = new FactionDef { defName = "PurifyOtherFaction" } };
        internal readonly List<BodyPartRecord> Parts = new();
        internal readonly List<int> HealOrder = new(); internal readonly List<float> Chances = new();
        internal readonly HediffCategoryList Category;
        readonly Game? previous = Current.Game;
        readonly HediffDef[] oldHediffs = DefDatabase<HediffDef>.AllDefsListForReading.ToArray();
        readonly ChemicalDef[] oldChemicals = DefDatabase<ChemicalDef>.AllDefsListForReading.ToArray();
        readonly HediffCategoryList[] oldCategories = DefDatabase<HediffCategoryList>.AllDefsListForReading.ToArray();
        readonly BodyPartTagDef previousTag = BodyPartTagDefOf.ConsciousnessSource;
        readonly Type ht = Assembly.Load("0Harmony").GetType("HarmonyLib.Harmony")!;
        readonly object harmony; readonly string id = "rwom.priest-purify.fixture." + Guid.NewGuid(); int next = 100;
        readonly List<PathGrid> grids = new();
        static V Blank<V>() => (V)RuntimeHelpers.GetUninitializedObject(typeof(V));
        internal World(RuntimeFixture f)
        {
            DefDatabase<HediffDef>.Clear(); DefDatabase<ChemicalDef>.Clear(); DefDatabase<HediffCategoryList>.Clear();
            var xml = new XmlDocument(); xml.Load(Path.Combine(f.Repository, "v1.7/Defs/CustomDefs/TM_HediffCategoryDef.xml"));
            Category = new HediffCategoryList { defName = "TM_Category_Hediffs" };
            foreach (var field in typeof(HediffCategoryList).GetFields().Where(x => x.FieldType == typeof(List<TM_CategoryHediff>)))
            {
                var entries = new List<TM_CategoryHediff>();
                foreach (XmlNode node in xml.SelectNodes("Defs/TorannMagic.HediffCategoryList/" + field.Name + "/li")!)
                {
                    var entry = new TM_CategoryHediff();
                    foreach (var valueField in typeof(TM_CategoryHediff).GetFields())
                    { var value = node[valueField.Name]?.InnerText; if (!string.IsNullOrWhiteSpace(value)) valueField.SetValue(entry, Convert.ChangeType(value, valueField.FieldType, CultureInfo.InvariantCulture)); }
                    entries.Add(entry);
                }
                field.SetValue(Category, entries);
            }
            DefDatabase<HediffCategoryList>.Add(Category);
            BodyPartTagDefOf.ConsciousnessSource = new BodyPartTagDef { defName = "ConsciousnessSource" };
            foreach (var e in Category.ailments) Def(e.hediffDefname); Def("LuciferiumHigh");
            foreach (string chemical in new[] { "Alcohol", "Smokeleaf", "GoJuice", "WakeUp", "Psychite", "Ambrosia", "Luciferium" }) { var d = Def(chemical + "Addiction", typeof(Hediff_Addiction)); DefDatabase<ChemicalDef>.Add(new ChemicalDef { defName = chemical, addictionHediff = d }); }
            Current.Game = Blank<Game>(); FleshStatTests.Set(Current.Game, "tickManager", new TickManager());
            Map = NewMap(); var foreign = NewMap(); FleshStatTests.Set(Current.Game, "maps", new List<Map> { Map, foreign });
            var root = new BodyPartRecord { def = new BodyPartDef { defName = "PurifyRoot" } }; var body = new BodyDef { corePart = root }; body.AllParts.Add(root);
            for (int i = 0; i < 4; i++) { var part = new BodyPartRecord { def = new BodyPartDef { defName = "PurifyPart" + i }, parent = root }; part.def.tags = i == 0 ? [BodyPartTagDefOf.ConsciousnessSource] : []; root.parts.Add(part); Parts.Add(part); body.AllParts.Add(part); }
            Caster = Pawn(51, body); Patient = Pawn(52, body); Position(Caster, new(10, 0, 10)); Position(Patient, new(12, 0, 10));
            active = this; harmony = Activator.CreateInstance(ht, id)!; Patch(typeof(HediffSet).GetMethod("DirtyCache")!, nameof(Cache)); Patch(typeof(Pawn_HealthTracker).GetMethod("CheckForStateChange")!, nameof(State)); Patch(typeof(Rand).GetMethod("Chance")!, nameof(Chance));
        }
        Map NewMap() { var map = Blank<Map>(); map.info = new MapInfo { Size = new(100, 1, 100) }; map.cellIndices = new CellIndices(map); map.thingGrid = new ThingGrid(map); map.edificeGrid = new EdificeGrid(map); map.coverGrid = new CoverGrid(map); map.fogGrid = new FogGrid(map); map.weatherManager = Blank<WeatherManager>(); map.weatherManager.map = map; map.weatherManager.curWeather = map.weatherManager.lastWeather = new WeatherDef { defName = "PurifyClear", maxRangeCap = -1f, accuracyMultiplier = 1f }; var grid = new PathGrid(map, new PathGridDef()); grids.Add(grid); var pathing = Blank<Pathing>(); FleshStatTests.Set(pathing, "map", map); FleshStatTests.Set(pathing, "normal", new PathingContext(map, grid)); FleshStatTests.Set(pathing, "fenceBlocked", new PathingContext(map, grid)); map.pathing = pathing; return map; }
        Pawn Pawn(int id, BodyDef body)
        {
            var def = Blank<ThingDef>(); def.defName = "PurifyHuman"; def.category = ThingCategory.Pawn; def.size = new(1, 1); def.race = new RaceProperties { intelligence = Intelligence.Humanlike, body = body }; FleshStatTests.Set(def.race, "fleshType", new FleshTypeDef { isOrganic = true });
            var p = new Pawn { def = def, thingIDNumber = id, kindDef = new PawnKindDef { defName = "PurifyPawnKind" } }; p.health = new Pawn_HealthTracker(p); p.health.hediffSet = new HediffSet(p); p.needs = new Pawn_NeedsTracker(p); p.mindState = new Pawn_MindState(p); FleshStatTests.Set(p, "comps", new List<ThingComp> { new CompForbiddable { parent = p } }); FleshStatTests.Set(p, "factionInt", Faction); FleshStatTests.Set(p, "mapIndexOrState", (sbyte)0); return p;
        }
        internal HediffDef Def(string name, Type? type = null) { var d = new HediffDef { defName = name, maxSeverity = 10000, hediffClass = type ?? typeof(HediffWithComps) }; DefDatabase<HediffDef>.Add(d); return d; }
        internal TM_CategoryHediff Entry(string name) => Category.ailments.Single(e => e.hediffDefname == name);
        internal void Position(Pawn p, IntVec3 position) => FleshStatTests.Set(p, "positionInt", position);
        internal Hediff_Injury Scar(float hp, BodyPartRecord? part = null, int? id = null, bool natural = false, Pawn? patient = null)
        {
            var p = patient ?? Patient; var h = new Hediff_Injury { pawn = p, Part = part ?? Parts[1], loadID = id ?? next++, def = new HediffDef { defName = "PurifyScar", maxSeverity = 10000 } }; h.comps = [new CallbackComp { parent = h, props = new HediffCompProperties() }]; if (!natural) h.comps.Add(new HediffComp_GetsPermanent { parent = h, props = new HediffCompProperties_GetsPermanent(), IsPermanent = true }); h.Severity = hp; p.health.hediffSet.hediffs.Add(h); return h;
        }
        internal CallbackComp Callback(Hediff_Injury h) => (CallbackComp)h.comps[0];
        internal HediffWithComps Ailment(string name, float severity, BodyPartRecord? part = null, int? id = null)
        { var h = new HediffWithComps { pawn = Patient, def = DefDatabase<HediffDef>.GetNamed(name), Part = part, loadID = id ?? next++ }; h.Severity = severity; Patient.health.hediffSet.hediffs.Add(h); return h; }
        internal Hediff_Addiction Addiction(string chemical, float severity, int? id = null)
        { var h = new Hediff_Addiction { pawn = Patient, def = DefDatabase<ChemicalDef>.GetNamed(chemical).addictionHediff, loadID = id ?? next++ }; h.Severity = severity; Patient.health.hediffSet.hediffs.Add(h); return h; }
        internal CallbackComp Removed(HediffWithComps h) { var comp = new CallbackComp { parent = h, props = new HediffCompProperties() }; h.comps.Add(comp); return comp; }
        internal bool Contains(Hediff h) => Patient.health.hediffSet.hediffs.Contains(h);
        internal bool Own(HediffSet set) => ReferenceEquals(set, Patient.health.hediffSet) || ReferenceEquals(set, Caster.health.hediffSet);
        internal bool Own(Pawn_HealthTracker health) => ReferenceEquals(health, Patient.health) || ReferenceEquals(health, Caster.health);
        internal void Relationship(FactionRelationKind kind) { FleshStatTests.Set(Patient, "factionInt", OtherFaction); FleshStatTests.Set(Faction, "relations", new List<FactionRelation> { new() { other = OtherFaction, kind = kind } }); FleshStatTests.Set(OtherFaction, "relations", new List<FactionRelation> { new() { other = Faction, kind = kind } }); }
        internal void Block(IntVec3 cell, int cost) { var a = typeof(PathGrid).GetField("pathGrid", F)!.GetValue(grids[0])!; a.GetType().GetProperty("Item")!.SetValue(a, cost, [Map.cellIndices.CellToIndex(cell)]); }
        internal void Fog(IntVec3 cell, bool fog) { var a = typeof(FogGrid).GetField("fogGrid", F)!.GetValue(Map.fogGrid)!; a.GetType().GetMethod("Set", [typeof(int), typeof(bool)])!.Invoke(a, [Map.cellIndices.CellToIndex(cell), fog]); }
        internal void Wall()
        {
            var def = Blank<ThingDef>(); def.defName = "PurifyWall"; def.size = new(1, 1); def.fillPercent = 1; def.blockLight = true; def.category = ThingCategory.Building;
            for (int z = 0; z < 100; z++) { var wall = new Building { def = def }; FleshStatTests.Set(wall, "positionInt", new IntVec3(11, 0, z)); FleshStatTests.Set(wall, "mapIndexOrState", (sbyte)0); Map.edificeGrid.Register(wall); }
        }
        void Patch(MethodBase method, string name) { var hm = ht.Assembly.GetType("HarmonyLib.HarmonyMethod")!; var prefix = Activator.CreateInstance(hm, typeof(ReforgePriestPurifyTests).GetMethod(name, F)!)!; ht.GetMethod("Patch")!.Invoke(harmony, [method, prefix, null, null, null]); }
        public void Dispose()
        {
            foreach (var grid in grids) grid.Dispose(); active = null; ht.GetMethod("UnpatchAll")!.Invoke(harmony, [id]); Current.Game = previous;
            BodyPartTagDefOf.ConsciousnessSource = previousTag;
            DefDatabase<HediffDef>.Clear(); foreach (var d in oldHediffs) DefDatabase<HediffDef>.Add(d); DefDatabase<ChemicalDef>.Clear(); foreach (var d in oldChemicals) DefDatabase<ChemicalDef>.Add(d); DefDatabase<HediffCategoryList>.Clear(); foreach (var d in oldCategories) DefDatabase<HediffCategoryList>.Add(d);
        }
    }
}
