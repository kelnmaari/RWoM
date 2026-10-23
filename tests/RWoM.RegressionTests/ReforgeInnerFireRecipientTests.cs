using System.Reflection;
using System.Runtime.CompilerServices;
using System.Xml;
using System.Xml.Linq;
using RimWorld;
using TorannMagic;
using Verse;

namespace RWoM.RegressionTests;

internal static class ReforgeInnerFireRecipientTests
{
    const BindingFlags Flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    const string DefName = "TM_ReforgeInnerFireRecipientV1";
    const string Node = "TM_ReforgeInnerFireRecipient";
    static Type T(string n) => Check.NotNull(typeof(MagicAbility).Assembly.GetType("TorannMagic.Reforge." + n), n);
    static object? Static(string t, string method, params object?[] args) => T(t).GetMethod(method, Flags)!.Invoke(null, args);
    static object? Helper(Type t, string method, params object?[] args) => t.GetMethod(method, Flags)!.Invoke(null, args);
    static void Set(object o, string field, object? value) => FleshStatTests.Set(o, field, value!);
    static X Blank<X>() => (X)RuntimeHelpers.GetUninitializedObject(typeof(X));
    static HediffStage Stage(int core, int passive) => (HediffStage)Static("InnerFireAuraStages", "Create", core, passive)!;
    static object Descriptor(Hediff h) => h.GetType().GetField("descriptor", Flags)!.GetValue(h)!;
    static bool Matches(Hediff h, Pawn p, int tick = 100) => (bool)Descriptor(h).GetType().GetMethod("OwnerMatchesNecessary", Flags)!.Invoke(Descriptor(h), [p, tick])!;
    static void Near(float expected, float actual, string message) => FleshStatTests.Near(expected, actual, message);

    public static IEnumerable<TestCase> Cases() => CasesCore().Select(test => new TestCase(test.Name, f =>
    {
        using var stats = new StatScope(); test.Body(f);
    }));
    static IEnumerable<TestCase> CasesCore()
    {
        yield return new("ReforgeInnerFireRecipient.DefinitionContract", f =>
        {
            var defs = Directory.EnumerateFiles(Path.Combine(f.Repository, "v1.7/Defs/HediffDefs"), "*.xml")
                .SelectMany(path => XDocument.Load(path).Root!.Elements("HediffDef"));
            var matches = defs.Where(x => (string?)x.Element("defName") == "TM_ReforgeInnerFireRecipientV1").ToArray();
            Check.Equal(1, matches.Length, "exactly one namespaced inert recipient definition");
            Check.Equal("TorannMagic.Reforge.Hediff_InnerFireRecipient", matches.Single().Element("hediffClass")?.Value, "owned native stage boundary");
            var xml = new XmlDocument(); xml.LoadXml(matches.Single().ToString());
            var def = DirectXmlToObject.ObjectFromXml<HediffDef>(xml.DocumentElement!, false);
            Check.Same(T("Hediff_InnerFireRecipient"), def.hediffClass, "Verse resolves exact class");
            Check.Equal(false, def.isBad, "beneficial intent");
            Check.Equal(true, def.comps == null || def.comps.Count == 0, "no duration restarting or immunity comp");
            Check.Equal(true, def.stages == null || def.stages.Count == 0, "no authored shared Def stages");
            foreach (string lang in new[] { "English", "Russian", "Ukrainian", "ChineseSimplified", "Spanish", "Portuguese", "PortugueseBrazilian" })
            {
                var text = XDocument.Load(Path.Combine(f.Repository, "Languages", lang, "DefInjected/HediffDef/TM_ReforgeInnerFire.xml"));
                foreach (string field in new[] { "label", "description" })
                    Check.Equal(false, string.IsNullOrWhiteSpace(text.Root!.Element(DefName + "." + field)?.Value), "localized " + lang + " " + field);
            }
        });
        foreach (int core in new[] { 0, 1, 2, 3 })
        foreach (int passive in new[] { 0, 1, 2, 3, 4, 5 })
            yield return new($"ReforgeInnerFireRecipient.Authored.{core}.{passive}", _ =>
            {
                var s = Stage(core, passive);
                Near(new[] { .93f, .86f, .83f, .80f }[core], s.restFallFactor, "rest");
                Near(s.restFallFactor, s.hungerRateFactor, "hunger");
                Near(new[] { 1.125f, 1.25f, 1.28f, 1.30f }[core] * (1 + .02f * passive), s.naturalHealingFactor, "natural-only relative passive");
                Check.Equal(2, s.statOffsets.Count, "only mental and cold offsets");
                Near(new[] { -.02f, -.04f, -.04f, -.05f }[core], s.statOffsets.Single(x => x.stat == StatDefOf.MentalBreakThreshold).value, "mental");
                Near(new[] { -4f, -8f, -9f, -10f }[core], s.statOffsets.Single(x => x.stat == StatDefOf.ComfyTemperatureMin).value, "cold");
                Check.Equal(true, s.statFactors == null || s.statFactors.Count == 0, "no global InjuryHealingFactor or tending multiplier");
                Check.Equal(-1f, s.regeneration, "no missing-part restoration");
            });
        foreach (var ranks in new[] { (-1, 0), (4, 0), (0, -1), (0, 6), (int.MinValue, int.MaxValue) })
            yield return new($"ReforgeInnerFireRecipient.InvalidRanks.{ranks.Item1}.{ranks.Item2}", _ =>
            {
                try { Stage(ranks.Item1, ranks.Item2); throw new Exception("invalid ranks accepted"); }
                catch (TargetInvocationException e) when (e.InnerException is ArgumentOutOfRangeException) { }
            });
        yield return new("ReforgeInnerFireRecipient.HalfDeltaAndIsolation", _ =>
        {
            var baseline = Stage(0, 0); var paid = Stage(1, 0);
            Near((1 - paid.restFallFactor) / 2, 1 - baseline.restFallFactor, "half rest delta");
            Near((paid.naturalHealingFactor - 1) / 2, baseline.naturalHealingFactor - 1, "half natural delta");
            Near(paid.statOffsets[0].value / 2, baseline.statOffsets[0].value, "half mental delta");
            Near(paid.statOffsets[1].value / 2, baseline.statOffsets[1].value, "half cold delta");
            Near(1.43f, Stage(3, 5).naturalHealingFactor, "mastered Hearthkeeper");
            var a = Stage(3, 5); a.restFallFactor = 0; a.statOffsets[0].value = 999; a.capMods.Clear();
            Near(.8f, Stage(3, 5).restFallFactor, "fresh scalar"); Near(-.05f, Stage(3, 5).statOffsets[0].value, "fresh modifier and list");
        });
        yield return new("ReforgeInnerFireRecipient.InertNativeRestHungerStats", f => Run(f, w =>
        {
            var h = w.Create(); w.Target.health.hediffSet.hediffs.Add(h);
            Check.Equal(true, Matches(h, w.Target), "valid necessary owner/recipient envelope");
            Neutral(h); Near(1, w.Target.health.hediffSet.RestFallFactor, "real HediffSet rest"); Near(1, w.Target.health.hediffSet.GetHungerRateFactor(), "real HediffSet hunger");
            foreach (var stat in new[] { StatDefOf.MentalBreakThreshold, StatDefOf.ComfyTemperatureMin })
                Near(0, HediffStatsUtility.GetStatOffsetForSeverity(stat, h.CurStage, w.Target, h.Severity), "real native stage-stat helper");
            h.CurStage.restFallFactor = 0; h.CurStage.naturalHealingFactor = 9; Neutral(h);
            Check.Equal(true, h.def.stages == null || h.def.stages.Count == 0, "no shared Def mutation");
            var loaded = Load(f, w, Save(f, w, h)); Check.Equal(true, Matches(loaded, w.Target), "valid real Scribe roundtrip"); Neutral(loaded);
            loaded = Load(f, w, Save(f, w, loaded)); Check.Equal(true, Matches(loaded, w.Target), "valid after re-save"); Neutral(loaded);
        }));
        foreach (int core in new[] { 0, 1, 2, 3 })
            yield return new($"ReforgeInnerFireRecipient.ExactExpiry.{core}", f => Run(f, w =>
            {
                var h = w.Create(core); int end = core < 2 ? 13100 : 33100;
                Check.Equal(false, Matches(h, w.Target, 99), "application lower bound");
                Check.Equal(true, Matches(h, w.Target, 100), "inclusive application");
                Check.Equal(true, Matches(h, w.Target, end - 1), "last valid tick");
                Check.Equal(false, Matches(h, w.Target, end), "exclusive expiry"); Neutral(h);
                var loaded = Load(f, w, Save(f, w, h)); Check.Equal(false, Matches(loaded, w.Target, end), "load never restarts expiry");
                try { w.Create(core, tick: int.MaxValue - (core < 2 ? 13000 : 33000) + 1); throw new Exception("overflow accepted"); }
                catch (TargetInvocationException e) when (e.InnerException is ArgumentException) { }
                Check.Equal(true, Matches(w.Create(core, tick: int.MaxValue - (core < 2 ? 13000 : 33000)), w.Target, int.MaxValue - 1), "maximum exact expiry is legal");
            }));
        foreach (string why in new[] { "sourceId", "recipientId", "swappedSource", "swappedRecipient", "lineageId", "registrationId", "familyId", "providerId", "providerVersion", "generation", "self", "deadSource", "deadRecipient", "downedSource", "downedRecipient", "unspawnedSource", "unspawnedRecipient", "otherMap", "otherFaction", "nullFaction", "range", "animalSource", "animalRecipient", "nonColonist", "archive" })
            yield return new("ReforgeInnerFireRecipient.NecessaryIdentity." + why, f => Run(f, w =>
            {
                var h = w.Create(); Check.Equal(true, Matches(h, w.Target), "valid baseline");
                switch (why)
                {
                    case "sourceId": w.Source.thingIDNumber++; break;
                    case "recipientId": w.Target.thingIDNumber++; break;
                    case "swappedSource": Set(Descriptor(h), "source", w.Other); break;
                    case "swappedRecipient": Check.Equal(false, Matches(h, w.Other), "exact recipient reference required"); return;
                    case "lineageId": case "registrationId": case "familyId": case "providerId": case "providerVersion": Set(Descriptor(h), why, "changed"); break;
                    case "generation": Set(Descriptor(h), "generation", 0L); break;
                    case "self": Set(Descriptor(h), "recipient", w.Source); Set(Descriptor(h), "recipientId", w.Source.GetUniqueLoadID()); h.pawn = w.Source; break;
                    case "deadSource": Set(w.Source.health, "healthState", PawnHealthState.Dead); break;
                    case "deadRecipient": Set(w.Target.health, "healthState", PawnHealthState.Dead); break;
                    case "downedSource": Set(w.Source.health, "healthState", PawnHealthState.Down); break;
                    case "downedRecipient": Set(w.Target.health, "healthState", PawnHealthState.Down); break;
                    case "unspawnedSource": Set(w.Source, "mapIndexOrState", (sbyte)-1); break;
                    case "unspawnedRecipient": Set(w.Target, "mapIndexOrState", (sbyte)-1); break;
                    case "otherMap": Set(w.Target, "mapIndexOrState", (sbyte)1); break;
                    case "otherFaction": Set(w.Target, "factionInt", new Faction { def = new FactionDef() }); break;
                    case "nullFaction": Set(w.Target, "factionInt", null); break;
                    case "range": Set(w.Target, "positionInt", new IntVec3(106, 0, 5)); break;
                    case "animalSource": w.Source.def.race.intelligence = Intelligence.Animal; break;
                    case "animalRecipient": w.Target.def.race.intelligence = Intelligence.Animal; break;
                    case "nonColonist": w.Source.Faction.def.isPlayer = false; break;
                    case "archive": w.Archive.GetType().GetMethod("Reject", Flags)!.Invoke(w.Archive, null); break;
                }
                Check.Equal(false, Matches(h, h.pawn), "necessary predicate rejects " + why); Neutral(h);
            }));
        foreach (string actor in new[] { "source", "recipient" })
            yield return new("ReforgeInnerFireRecipient.LyingNonDowned." + actor, f => Run(f, w =>
            {
                var h = w.Create(); var pawn = actor == "source" ? w.Source : w.Target;
                pawn.jobs = new Verse.AI.Pawn_JobTracker(pawn);
                pawn.jobs.posture = PawnPosture.LayingOnGroundNormal;
                Check.Equal(false, pawn.Downed, "ordinary lying fixture remains non-downed");
                Check.Equal(PawnPosture.LayingOnGroundNormal, pawn.GetPosture(), "native posture getter sees lying job");
                Check.Equal(true, Matches(h, w.Target), "ordinary lying posture preserves necessary eligibility");
                Neutral(h);
            }));
        yield return new("ReforgeInnerFireRecipient.RangeEdgeAndNonstacking", f => Run(f, w =>
        {
            var first = w.Create(); var second = w.Create(3, 5, 200); Set(w.Target, "positionInt", new IntVec3(105, 0, 5));
            Check.Equal(true, Matches(first, w.Target), "range100 inclusive with no LOS query");
            Check.Equal(true, first.TryMergeWith(second), "native same-Def merge prevents a second owned contribution");
            Check.Equal(false, Matches(first, w.Target, 13100), "merge cannot replace first expiry"); Neutral(first);
            Check.Equal(false, first.TryMergeWith(new Hediff { def = new HediffDef { defName = "InnerFireHD" } }), "Classic remains separate");
        }));
        yield return new("ReforgeInnerFireRecipient.NonAnimalRecipient", f => Run(f, w =>
        {
            w.Target.def.race.intelligence = Intelligence.ToolUser; Set(w.Target.def.race, "fleshType", new FleshTypeDef { isOrganic = false });
            Check.Equal(false, w.Target.RaceProps.Humanlike, "non-humanlike fixture"); Check.Equal(false, w.Target.RaceProps.Animal, "non-animal fixture");
            Check.Equal(true, Matches(w.Create(), w.Target), "allied non-animal eligibility retained");
        }));
        yield return new("ReforgeInnerFireRecipient.NativeDownstreamNeutralConsumers", f => Run(f, w =>
        {
            var h = w.Create(3, 5); w.Target.health.hediffSet.hediffs.Add(h);
            var breaker = new Verse.AI.MentalBreaker(w.Target);
            // Native StatWorker, GetStatValue, MentalBreaker and both thermal callers run.
            // Empty race/life-stage/apparel fixtures bound all unrelated contributions.
            Near(.35f, StatDefOf.MentalBreakThreshold.Worker.GetValueUnfinalized(StatRequest.For(w.Target)), "native StatWorker offsets and factors");
            Near(.35f, breaker.BreakThresholdMinor, "native minor threshold including five-tick cache");
            Near(.35f * .5714286f, breaker.BreakThresholdMajor, "native major threshold");
            Near(.05f, breaker.BreakThresholdExtreme, "native extreme threshold");
            Near(16, w.Target.ComfortableTemperatureRange().min, "native comfortable minimum including one-tick cache");
            Near(26, w.Target.ComfortableTemperatureRange().max, "native comfortable maximum");
            Near(16, w.Target.ComfortableTemperatureRange(new List<ThingStuffPair>()).min, "native apparel overload with empty apparel");
            // Positive control uses a plain test Hediff, never an activation path on the owned class.
            var control = new Hediff { pawn = w.Target, def = new HediffDef { stages = [Stage(3, 5)] } };
            w.Target.health.hediffSet.hediffs.Add(control);
            Near(.30f, StatDefOf.MentalBreakThreshold.Worker.GetValueUnfinalized(StatRequest.For(w.Target)), "real worker sees control mental offset");
            Near(6, StatDefOf.ComfyTemperatureMin.Worker.GetValueUnfinalized(StatRequest.For(w.Target)), "real worker sees control cold offset");
            Near(.8f, w.Target.health.hediffSet.RestFallFactor, "real rest sees control once");
            Near(.8f, w.Target.health.hediffSet.GetHungerRateFactor(), "real hunger sees control once");
            Neutral(h);
        }));
        foreach (string scenario in new[] { "baseline", "ownedNeutral", "authoredControl" })
            yield return new("ReforgeInnerFireRecipient.NativeNaturalAndTendedHealing." + scenario, f => Run(f, w =>
            {
                using var boundary = new HealingBoundary();
                w.Target.needs = new Pawn_NeedsTracker(w.Target);
                // The injury eligibility and terminal Heal callbacks are bounded test seams;
                // the native natural-stage multiplication and separate tending branch run.
                var injury = new FixtureInjury { pawn = w.Target, def = new HediffDef { defName = "InnerFireFixtureInjury" } };
                Set(injury, "severityInt", 10f);
                var tend = new HediffComp_TendDuration { parent = injury, props = new HediffCompProperties_TendDuration(), tendQuality = .5f };
                Set(injury, "comps", new List<HediffComp> { tend });
                w.Target.health.hediffSet.hediffs.Add(injury);
                if (scenario == "ownedNeutral") w.Target.health.hediffSet.hediffs.Add(w.Create(3, 5));
                if (scenario == "authoredControl")
                {
                    var control = new Hediff { pawn = w.Target, def = new HediffDef { stages = [Stage(3, 5)] } };
                    Set(control, "severityInt", 1f); w.Target.health.hediffSet.hediffs.Add(control);
                }
                w.Target.health.HealthTickInterval(600);
                Check.Equal(2, injury.Heals.Count, "native natural and tended branches each reached terminal Heal");
                Near(.16f * (scenario == "authoredControl" ? 1.43f : 1), injury.Heals[0], "natural-only stage multiplier; healthScale1 and fixed generic factor2");
                Near(.16f, injury.Heals[1], "tended branch receives no aura multiplier");
            }));
        foreach (string bad in new[] { "missing", "duplicate", "null", "unknownSchema", "missingSource", "missingRecipient", "nullSource", "nullRecipient", "duplicateSource", "nestedSource", "swappedRefs", "sourceId", "recipientId", "binding", "generation", "expiry", "overflow", "core", "passive", "invalid", "missingInvalid", "malformedInvalid" })
            yield return new("ReforgeInnerFireRecipient.CorruptEnvelope." + bad, f => Run(f, w =>
            {
                var doc = XDocument.Parse(Save(f, w, w.Create())); var node = doc.Root!.Element("data")!.Element(Node)!;
                switch (bad)
                {
                    case "missing": node.Remove(); break;
                    case "duplicate": node.Parent!.Add(new XElement(node)); break;
                    case "null": node.RemoveAll(); node.SetAttributeValue("IsNull", "True"); break;
                    case "unknownSchema": node.Element("schema")!.Value = "99"; break;
                    case "missingSource": node.Element("source")!.Remove(); break;
                    case "missingRecipient": node.Element("recipient")!.Remove(); break;
                    case "nullSource": node.Element("source")!.Value = "null"; break;
                    case "nullRecipient": node.Element("recipient")!.Value = "null"; break;
                    case "duplicateSource": node.Add(new XElement(node.Element("source")!)); break;
                    case "nestedSource": node.Element("source")!.ReplaceNodes(new XElement("v", w.Source.GetUniqueLoadID())); break;
                    case "swappedRefs": node.Element("source")!.Value = w.Target.GetUniqueLoadID(); node.Element("recipient")!.Value = w.Source.GetUniqueLoadID(); break;
                    case "sourceId": node.Element("sourceId")!.Value = w.Other.GetUniqueLoadID(); break;
                    case "recipientId": node.Element("recipientId")!.Value = w.Other.GetUniqueLoadID(); break;
                    case "binding": node.Element("providerVersion")!.Value = "changed"; break;
                    case "generation": node.Element("generation")!.Value = "0"; break;
                    case "expiry": node.Element("expiry")!.Value = "13101"; break;
                    case "overflow": node.Element("application")!.Value = int.MaxValue.ToString(); node.Element("expiry")!.Value = "12999"; break;
                    case "core": node.Element("core")!.Value = "4"; break;
                    case "passive": node.Element("passive")!.Value = "6"; break;
                    case "invalid": node.Element("invalid")!.Value = "1"; break;
                    case "missingInvalid": node.Element("invalid")!.Remove(); break;
                    case "malformedInvalid": node.Element("invalid")!.Value = "nonsense"; break;
                }
                var loaded = Load(f, w, doc.ToString()); Check.Equal(false, Matches(loaded, w.Target), "reject corrupt envelope"); Neutral(loaded);
                loaded = Load(f, w, Save(f, w, loaded)); Check.Equal(false, Matches(loaded, w.Target), "fail closed after re-save"); Neutral(loaded);
                Check.Equal(true, (bool)w.Archive.GetType().GetProperty("IsValid")!.GetValue(w.Archive)!, "corruption stays effect local");
            }));
        foreach (string field in new[] { "schema", "invalid", "generation", "core", "passive", "application", "expiry", "sourceId", "recipientId", "lineageId", "registrationId", "familyId", "providerId", "providerVersion" })
        foreach (string shape in new[] { "missing", "duplicate", "null", "nested", "malformed" })
            yield return new($"ReforgeInnerFireRecipient.StrictScalar.{field}.{shape}", f => Run(f, w =>
            {
                var doc = XDocument.Parse(Save(f, w, w.Create())); var n = doc.Descendants(Node).Single().Element(field)!;
                switch (shape) { case "missing": n.Remove(); break; case "duplicate": n.Parent!.Add(new XElement(n)); break; case "null": n.SetAttributeValue("IsNull", "True"); break; case "nested": n.ReplaceNodes(new XElement("v", n.Value)); break; case "malformed": n.Value = field.EndsWith("Id") || field == "providerVersion" ? " " : "NaN"; break; }
                var loaded = Load(f, w, doc.ToString()); Check.Equal(false, Matches(loaded, w.Target), "strict scalar rejection"); Neutral(loaded);
                loaded = Load(f, w, Save(f, w, loaded)); Check.Equal(false, Matches(loaded, w.Target), "strict invalidity survives re-save");
            }));
        foreach (string missing in new[] { "source", "recipient" })
            yield return new("ReforgeInnerFireRecipient.MissingResolvedReference." + missing, f => Run(f, w =>
            {
                var loaded = Load(f, w, Save(f, w, w.Create()), missing);
                var problems = (List<string>)typeof(RuntimeLog).GetField("Problems", Flags)!.GetValue(null)!;
                Check.Equal(1, problems.Count, "one genuine unresolved Scribe reference");
                Check.Equal(true, problems[0].StartsWith("Could not resolve reference to object with loadID Thing_InnerFirePawn"), "bounded engine diagnostic"); RuntimeLog.Clear();
                Check.Equal(false, Matches(loaded, w.Target), "missing resolved reference is invalid"); Neutral(loaded);
                loaded = Load(f, w, Save(f, w, loaded)); Check.Equal(false, Matches(loaded, w.Target), "late return cannot restore invalid descriptor");
            }));
        yield return new("ReforgeInnerFireRecipient.LateCrossReferences", f => Run(f, w =>
        {
            var loaded = Load(f, w, Save(f, w, w.Create()), provisionalClock: true);
            Check.Equal(true, Matches(loaded, w.Target), "LoadingVars does not discard references or rely on provisional clock"); Neutral(loaded);
        }));
        foreach (string shape in new[] { "class", "unknownAttribute", "unknownElement" })
            yield return new("ReforgeInnerFireRecipient.StrictEnvelopeShape." + shape, f => Run(f, w =>
            {
                var doc = XDocument.Parse(Save(f, w, w.Create())); var node = doc.Descendants(Node).Single();
                if (shape == "class") node.SetAttributeValue("Class", typeof(Hediff).FullName);
                if (shape == "unknownAttribute") node.SetAttributeValue("invalid", "1");
                if (shape == "unknownElement") node.Add(new XElement("installedUpkeep", "true"));
                var loaded = Load(f, w, doc.ToString()); Check.Equal(false, Matches(loaded, w.Target), "unexpected envelope shape stays invalid"); Neutral(loaded);
                loaded = Load(f, w, Save(f, w, loaded)); Check.Equal(false, Matches(loaded, w.Target), "unexpected shape stays invalid after re-save");
            }));
        yield return new("ReforgeInnerFireRecipient.ExactRecipientReferenceAndPersistedFields", f => Run(f, w =>
        {
            var h = w.Create(); w.Other.thingIDNumber = w.Target.thingIDNumber;
            Check.Equal(w.Target.GetUniqueLoadID(), w.Other.GetUniqueLoadID(), "same stable ID fixture");
            Check.Equal(false, Matches(h, w.Other), "stable ID cannot substitute an actual recipient object");
            var descriptor = XDocument.Parse(Save(f, w, h)).Descendants(Node).Single();
            var expected = new[] { "schema", "invalid", "generation", "core", "passive", "application", "expiry", "sourceId", "recipientId", "lineageId", "registrationId", "familyId", "providerId", "providerVersion", "source", "recipient" };
            Check.Equal(string.Join(",", expected.Order()), string.Join(",", descriptor.Elements().Select(x => x.Name.LocalName).Order()), "only strict identity, rank snapshots and absolute timing persisted; no stage floats or upkeep receipt");
        }));
        yield return new("ReforgeInnerFireRecipient.NoProductionEnrollment", f => Run(f, w =>
        {
            Check.Equal(true, T("InnerFireRecipientDescriptor").IsNotPublic, "descriptor internal");
            Check.Equal(true, T("InnerFireAuraStages").IsNotPublic, "authored values internal");
            var before = SaveArchive(f, w.Archive); var h = w.Create(); Neutral(h); Load(f, w, Save(f, w, h));
            Check.Equal(before, SaveArchive(f, w.Archive), "recipient create/read/load never alters career");
            Check.Equal(false, before.Contains("InnerFireRecipient"), "no new archive slot");
            var classic = XDocument.Load(Path.Combine(f.Repository, "v1.7/Defs/HediffDefs/Hediffs_TMagic_Buffs.xml"));
            Check.Equal(true, classic.Descendants("defName").Any(x => x.Value == "InnerFireHD"), "Classic definition preserved");
            Check.Equal(false, classic.ToString().Contains("Reforge"), "no Classic parent edits");
        }));
    }

    static void Neutral(Hediff h)
    {
        var s = h.CurStage; Near(1, s.restFallFactor, "neutral rest"); Near(1, s.hungerRateFactor, "neutral hunger");
        Near(-1, s.naturalHealingFactor, "native natural-healing sentinel");
        Check.Equal(true, s.statOffsets == null || s.statOffsets.Count == 0, "neutral mental/temperature");
    }
    sealed class StatScope : IDisposable
    {
        readonly StatDef mental = StatDefOf.MentalBreakThreshold, cold = StatDefOf.ComfyTemperatureMin, hot = StatDefOf.ComfyTemperatureMax, healing = StatDefOf.InjuryHealingFactor;
        internal StatScope()
        {
            StatDefOf.MentalBreakThreshold = Stat("InnerFireMental", .35f);
            StatDefOf.ComfyTemperatureMin = Stat("InnerFireCold", 16);
            StatDefOf.ComfyTemperatureMax = Stat("InnerFireHot", 26);
            StatDefOf.InjuryHealingFactor = Stat("InnerFireHealing", 2); StatDefOf.InjuryHealingFactor.workerClass = typeof(FleshStatTests.FixedBaseWorker);
        }
        static StatDef Stat(string name, float value) => new() { defName = name, label = name, defaultBaseValue = value, minValue = -999, maxValue = 999, workerClass = typeof(StatWorker), cacheable = true };
        public void Dispose() { StatDefOf.MentalBreakThreshold = mental; StatDefOf.ComfyTemperatureMin = cold; StatDefOf.ComfyTemperatureMax = hot; StatDefOf.InjuryHealingFactor = healing; }
    }
    public sealed class FixtureInjury : Hediff_Injury
    {
        internal readonly List<float> Heals = [];
        public override bool ShouldRemove => false;
        public override void TickInterval(int delta) { }
        public override void PostTickInterval(int delta) { }
        public override void Heal(float amount) => Heals.Add(amount);
    }
    static bool Eligible(Hediff_Injury __0, ref bool __result)
    { if (__0 is not FixtureInjury) return true; __result = true; return false; }
    static bool NoImmunity() => false;
    static bool NeedsTend(ref bool __result) { __result = true; return false; }
    static bool NoBleeding(ref bool __result) { __result = false; return false; }
    sealed class HealingBoundary : IDisposable
    {
        readonly Type ht = Assembly.Load("0Harmony").GetType("HarmonyLib.Harmony")!;
        readonly object harmony;
        readonly string id = "rwom.inner-fire-healing-fixture." + Guid.NewGuid();
        internal HealingBoundary()
        {
            harmony = Activator.CreateInstance(ht, id)!;
            Patch(Check.NotNull(typeof(ImmunityHandler).GetMethod("ImmunityHandlerTickInterval", Flags), "native immunity interval"), nameof(NoImmunity));
            Patch(typeof(Pawn_HealthTracker).GetMethod("HasHediffsNeedingTendByPlayer", Flags)!, nameof(NeedsTend));
            Patch(typeof(Pawn_HealthTracker).GetProperty("CanBleed")!.GetMethod!, nameof(NoBleeding));
            Patch(Check.NotNull(typeof(HediffUtility).GetMethod("CanHealNaturally", Flags), "native natural eligibility"), nameof(Eligible));
            Patch(Check.NotNull(typeof(HediffUtility).GetMethod("CanHealFromTending", Flags), "native tended eligibility"), nameof(Eligible));
        }
        void Patch(MethodBase method, string name)
        {
            var hm = ht.Assembly.GetType("HarmonyLib.HarmonyMethod")!;
            var prefix = Activator.CreateInstance(hm, typeof(ReforgeInnerFireRecipientTests).GetMethod(name, Flags)!)!;
            ht.GetMethod("Patch")!.Invoke(harmony, [method, prefix, null, null, null]);
        }
        public void Dispose() => ht.GetMethod("UnpatchAll")!.Invoke(harmony, [id]);
    }
    public sealed class Envelope : IExposable
    {
        readonly Hediff effect;
        public Envelope(Hediff effect) => this.effect = effect;
        public void ExposeData() => effect.ExposeData();
    }
    static string Save(RuntimeFixture f, World w, Hediff h)
    {
        var e = new Envelope(h); string path = Path.Combine(f.WorkingDirectory, "recipient-save.xml");
        try { Scribe.saver.InitSaving(path, "root"); Scribe_Deep.Look(ref e, "data", h); Scribe.saver.loadIDsErrorsChecker.RegisterDeepSaved(w.Source, "source"); Scribe.saver.loadIDsErrorsChecker.RegisterDeepSaved(w.Target, "recipient"); Scribe.saver.FinalizeSaving(); }
        finally { Scribe.ForceStop(); }
        return File.ReadAllText(path);
    }
    static Hediff Load(RuntimeFixture f, World w, string xml, string? missing = null, bool provisionalClock = false)
    {
        string path = Path.Combine(f.WorkingDirectory, "recipient-load.xml"); File.WriteAllText(path, xml);
        Hediff h = w.Empty(); Envelope? e = null;
        try
        {
            Scribe.loader.InitLoading(path); if (provisionalClock) Set(Find.TickManager, "ticksGameInt", 0);
            Scribe_Deep.Look(ref e, "data", h); Neutral(h); Check.Equal(false, Matches(h, w.Target), "unresolved during LoadingVars stays unready");
            var dir = typeof(CrossRefHandler).GetField("loadedObjectDirectory", Flags)!.GetValue(Scribe.loader.crossRefs)!;
            foreach (var p in new[] { w.Source, w.Target, w.Other })
                if (p != (missing == "source" ? w.Source : missing == "recipient" ? w.Target : null)) dir.GetType().GetMethod("RegisterLoaded")!.Invoke(dir, [p]);
            if (provisionalClock) Set(Find.TickManager, "ticksGameInt", 100);
            Scribe.loader.FinalizeLoading();
        }
        finally { Scribe.ForceStop(); }
        return h;
    }
    static string SaveArchive(RuntimeFixture f, object archive)
    {
        string path = Path.Combine(f.WorkingDirectory, "archive.xml");
        try { Scribe.saver.InitSaving(path, "root"); ((IExposable)archive).ExposeData(); Scribe.saver.FinalizeSaving(); }
        finally { Scribe.ForceStop(); }
        return File.ReadAllText(path);
    }
    static void Run(RuntimeFixture f, Action<World> action)
    {
        var game = Current.Game; var defs = DefDatabase<HediffDef>.AllDefsListForReading.ToArray();
        try { action(new World(f)); }
        finally { Current.Game = game; DefDatabase<HediffDef>.Clear(); foreach (var d in defs) DefDatabase<HediffDef>.Add(d); }
    }
    sealed class World
    {
        internal readonly Pawn Source, Target, Other;
        internal readonly HediffDef Def;
        internal readonly object Archive, Binding;
        internal World(RuntimeFixture f)
        {
            Current.Game = Blank<Game>(); Set(Current.Game, "tickManager", new TickManager()); Set(Find.TickManager, "ticksGameInt", 100); Current.Game.Scenario = new Scenario();
            var world = Blank<RimWorld.Planet.World>(); world.factionManager = new FactionManager(); Set(Current.Game, "worldInt", world);
            var map = Blank<Map>(); map.info = new MapInfo { Size = new(250, 1, 250) };
            Set(Current.Game, "maps", new List<Map> { map, Blank<Map>() });
            var faction = new Faction { def = new FactionDef { defName = "InnerFirePlayer", isPlayer = true } };
            Source = Pawn(1, faction, new(5, 0, 5)); Target = Pawn(2, faction, new(6, 0, 5)); Other = Pawn(3, faction, new(7, 0, 5));
            var ledger = Helper(typeof(ReforgeTreeTests), "Earn", 44, "InnerFire")!;
            Archive = Static("PawnCareerRepository", "Attach", Source, ledger)!;
            var entry = Helper(typeof(ReforgeAuthorityTests), "Entry", "fire", "InnerFire", "fire.reforge", "v1", "Ready", null)!;
            var registry = Helper(typeof(ReforgeAuthorityTests), "Registry", (object)new[] { entry })!;
            Archive.GetType().GetMethod("AttachBinding", Flags)!.Invoke(Archive, [Helper(typeof(ReforgeAuthorityTests), "Resolution", registry, "Reforge")]);
            Binding = Archive.GetType().GetProperty("Binding")!.GetValue(Archive)!;
            Def = new HediffDef { defName = DefName, hediffClass = T("Hediff_InnerFireRecipient"), initialSeverity = 1, maxSeverity = 1 };
            DefDatabase<HediffDef>.Add(Def);
        }
        Pawn Pawn(int id, Faction faction, IntVec3 position)
        {
            var def = Blank<ThingDef>(); def.defName = "InnerFirePawn"; def.category = ThingCategory.Pawn; def.race = new RaceProperties { intelligence = Intelligence.Humanlike }; def.size = new(1, 1);
            Set(def.race, "fleshType", new FleshTypeDef { isOrganic = true });
            def.race.lifeStageAges = [new LifeStageAge { minAge = 0, def = new LifeStageDef() }];
            var p = new Pawn { def = def, thingIDNumber = id, kindDef = new PawnKindDef() }; p.health = new Pawn_HealthTracker(p); p.mindState = new Verse.AI.Pawn_MindState(p); p.ageTracker = new Pawn_AgeTracker(p);
            Set(p.ageTracker, "cachedLifeStageIndex", 0);
            Set(p, "comps", new List<ThingComp>());
            Set(p, "factionInt", faction); Set(p, "mapIndexOrState", (sbyte)0); Set(p, "positionInt", position); return p;
        }
        internal Hediff Empty() { var h = (Hediff)Activator.CreateInstance(T("Hediff_InnerFireRecipient"))!; h.def = Def; h.pawn = Target; Set(h, "severityInt", 1f); return h; }
        internal Hediff Create(int core = 1, int passive = 0, int tick = 100)
        {
            var h = Empty(); var descriptor = Static("InnerFireRecipientDescriptor", "Create", Source, Target, Binding, 1L, core, passive, tick)!;
            Set(h, "descriptor", descriptor); return h;
        }
    }
}
