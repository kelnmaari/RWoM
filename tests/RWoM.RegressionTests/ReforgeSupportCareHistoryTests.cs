using System.Reflection;
using System.Xml;
using TorannMagic;
using Verse;

namespace RWoM.RegressionTests;

internal static class ReforgeSupportCareHistoryTests
{
    const BindingFlags F = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    static Type T => Check.NotNull(typeof(MagicAbility).Assembly.GetType("TorannMagic.Reforge.SupportCareHistory"), "finite shared patient care history type");
    static object New(string? patient = "patient-1") => T.GetMethod("Create", F)!.Invoke(null, [patient])!;
    static V Get<V>(object value, string name) => (V)value.GetType().GetProperty(name, F)!.GetValue(value)!;
    static bool Loss(object h, long sequence, string? injury = "injury-1", string? episode = "episode-1", double before = 0, double after = 10, bool eligible = true)
        => (bool)T.GetMethod("ObserveLoss", F)!.Invoke(h, [sequence, injury, episode, before, after, eligible])!;
    static object? Heal(object h, long sequence, string? injury = "injury-1", double before = 10, double after = 0)
        => T.GetMethod("ConsumeHealing", F)!.Invoke(h, [sequence, injury, before, after]);
    static long Units(object? result) => result == null ? 0 : Get<long>(result, "RestoredUnits");
    static void Credit(long expected, object? result, string reason) => Check.Equal(expected, Units(result), reason);
    static int saveIndex;
    static object Round(RuntimeFixture f, object history, Action<XmlDocument>? edit = null)
    {
        string path = Path.Combine(f.WorkingDirectory, "care-" + ++saveIndex + ".xml");
        try { Scribe.saver.InitSaving(path, "care"); ((IExposable)history).ExposeData(); Scribe.saver.FinalizeSaving(); }
        finally { Scribe.ForceStop(); }
        if (edit != null) { var xml = new XmlDocument(); xml.Load(path); edit(xml); xml.Save(path); }
        var copy = Activator.CreateInstance(T)!;
        try { Scribe.loader.InitLoading(path); ((IExposable)copy).ExposeData(); Scribe.loader.FinalizeLoading(); }
        finally { Scribe.ForceStop(); }
        return copy;
    }
    static object Seed() { var h = New(); Check.Equal(true, Loss(h, 1), "seed observed ten actual HP"); return h; }
    static void Closed(RuntimeFixture f, object h, string reason)
    {
        for (int round = 0; round < 2; round++)
        {
            Check.Equal(false, Get<bool>(h, "IsValid"), reason + " invalid round " + round);
            Check.Equal(false, Loss(h, 100), reason + " refuses new budget");
            Credit(0, Heal(h, 101), reason + " refuses reward accounting");
            if (round == 0) h = Round(f, h);
        }
    }
    static void Change(XmlDocument xml, string path, string kind)
    {
        var n = (XmlElement)xml.SelectSingleNode("/care/" + path)!;
        if (kind == "duplicate") n.ParentNode!.AppendChild(n.CloneNode(true));
        else if (kind == "missing") n.ParentNode!.RemoveChild(n);
        else if (kind == "attribute") n.SetAttribute("extra", "1");
        else if (kind == "child") n.InnerXml = "<value>1</value>";
        else if (kind == "null") { n.RemoveAll(); n.SetAttribute("IsNull", "True"); }
        else n.InnerText = kind;
    }
    public static IEnumerable<TestCase> Cases()
    {
        yield return new("ReforgeSupportCare.PartialRepeatedConsumption", _ => {
            var h = Seed(); var first = Heal(h, 2, before: 10, after: 7.5);
            Credit(2500, first, "actual partial restoration");
            Check.Equal("episode-1", Get<string>(first!, "EpisodeId"), "episode provenance");
            Check.Equal("injury-1", Get<string>(first!, "InjuryId"), "injury provenance");
            Check.Equal(2L, Get<long>(first!, "EventSequence"), "observation provenance");
            Credit(0, Heal(h, 2), "same healing cannot replay");
            Credit(7500, Heal(h, 3, before: 100), "bounded by remaining observed loss");
            Credit(0, Heal(h, 4), "budget exhausted");
            Credit(2500, first, "previous immutable result survives later consumption");
            Check.Equal(true, first!.GetType().GetFields(F).Where(x => !x.IsStatic).All(x => x.IsInitOnly), "result fields immutable");
            Check.Equal(false, first.GetType().GetProperties(F).Any(x => x.GetSetMethod(true) != null), "no result setters");
        });
        yield return new("ReforgeSupportCare.TwoHealersAndRejectedAwardSpendSharedBudget", _ => {
            var h = Seed();
            Credit(3000, Heal(h, 2, before: 10, after: 7), "first healer spends shared history");
            Heal(h, 3, before: 7, after: 3); // Later XP layer rejects this result; it must stay consumed.
            Credit(3000, Heal(h, 4, before: 10), "second healer sees only remaining actual loss");
            Credit(0, Heal(h, 5), "rejected XP was not banked");
        });
        yield return new("ReforgeSupportCare.ExactInjuryIsolation", _ => {
            var h = Seed(); Loss(h, 2, "injury-2", "episode-2", after: 2);
            Credit(0, Heal(h, 3, "unknown"), "unknown wound cannot borrow");
            Credit(2000, Heal(h, 4, "injury-2"), "small unrelated wound has own budget");
            Credit(10000, Heal(h, 5), "first wound retained its exact budget");
        });
        yield return new("ReforgeSupportCare.EpisodeReplacementRetiresOldBudget", _ => {
            var h = Seed(); Loss(h, 2, episode: "episode-new", before: 10, after: 12);
            var r = Heal(h, 3, before: 12);
            Credit(2000, r, "new episode gets only its actual delta");
            Check.Equal("episode-new", Get<string>(r!, "EpisodeId"), "old provenance retired");
            Credit(0, Heal(h, 4), "old episode cannot launder remaining HP");
            var tiny = Seed(); Loss(tiny, 2, episode: "third", after: .0001);
            Credit(0, Heal(tiny, 3), "subunit new episode retires outstanding earlier budget");
        });
        yield return new("ReforgeSupportCare.IneligiblePositiveReopeningRevokesBudget", _ => {
            foreach (double delta in new[] { .00001, 2d }) {
                var h = Seed(); Check.Equal(true, Loss(h, 2, before: 0, after: delta, eligible: false), "observe self or friendly loss");
                Credit(0, Heal(h, 3), "any positive ineligible reopening revokes previous eligible HP");
                Loss(h, 4, before: 3, after: 4); Credit(1000, Heal(h, 5), "only newly observed eligible loss returns");
            }
        });
        yield return new("ReforgeSupportCare.FloorActualDeltasAndNoOverheal", _ => {
            var h = New(); Loss(h, 1, after: 1.2349);
            Credit(1234, Heal(h, 2, before: 10), "finite positive delta floors rather than rounds up");
            Loss(h, 3, after: .0009); Loss(h, 4, after: .0009);
            Credit(0, Heal(h, 5), "subunit losses are not reserved or accumulated");
            Loss(h, 6, after: .0019); Credit(0, Heal(h, 7, before: .0009), "subunit healing has no credit");
            Credit(1, Heal(h, 8, before: 1), "remaining wound budget survives subunit no-op");
            Loss(h, 9, after: 2);
            Credit(0, Heal(h, 10, before: 0, after: 0), "healthy equality");
            Credit(0, Heal(h, 11, before: 1, after: 2), "severity increase is not healing");
            Credit(2000, Heal(h, 12, before: 3), "healing capped by loss, not nominal severity");
        });
        yield return new("ReforgeSupportCare.InvalidObservationsCannotMintOrRevoke", _ => {
            var h = Seed();
            foreach (double bad in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity, -1d }) {
                Check.Equal(false, Loss(h, 2, before: bad, eligible: false), "bad before severity rejected");
                Check.Equal(false, Loss(h, 2, after: bad, eligible: false), "bad after severity rejected");
                Credit(0, Heal(h, 2, before: bad), "bad healing before");
                Credit(0, Heal(h, 2, after: bad), "bad healing after");
            }
            foreach (string? bad in new string?[] { null, "", " ", " injury-1", "injury-1 ", "injury\n1", new('a', 161) }) {
                Check.Equal(false, Loss(h, 2, injury: bad, eligible: false), "invalid wound identity");
                Check.Equal(false, Loss(h, 2, episode: bad), "invalid episode identity");
                Credit(0, Heal(h, 2, injury: bad), "invalid healing identity");
            }
            Check.Equal(false, Loss(h, 0), "zero sequence"); Check.Equal(false, Loss(h, -1), "negative sequence");
            Credit(0, Heal(h, 0), "zero healing identity"); Credit(0, Heal(h, -1), "negative healing identity");
            Credit(10000, Heal(h, 2), "rejected arguments did not poison valid history or spend sequence");
        });
        yield return new("ReforgeSupportCare.SharedSequenceAcceptsNoopsButRejectsReplay", _ => {
            var h = Seed();
            Credit(0, Heal(h, 3, "unknown"), "unknown valid observation accepted");
            Check.Equal(false, Loss(h, 3, after: 100), "healing and loss share sequence");
            Check.Equal(false, Loss(h, 2, after: 100), "older loss cannot replay");
            Credit(0, Heal(h, 1), "older healing cannot consume");
            Check.Equal(true, Loss(h, 4, before: 1, after: 1, eligible: false), "equal loss is accepted no-op");
            Check.Equal(false, Loss(h, 4, after: 100), "equal loss cannot be reinterpreted");
            Credit(10000, Heal(h, 5), "replay cannot inflate or revoke original budget");
        });
        yield return new("ReforgeSupportCare.RecordCapacityDoesNotDiscardValidHistory", _ => {
            var h = New(); for (int i = 1; i <= 256; i++) Check.Equal(true, Loss(h, i, "w" + i, after: 1), "fill live wound " + i);
            Check.Equal(false, Loss(h, 257, "overflow", after: 100), "capacity refuses new record");
            Check.Equal(false, Loss(h, 257, "w1", after: 100), "capacity refusal cannot be reinterpreted against an existing wound");
            Check.Equal(true, Get<bool>(h, "IsValid"), "capacity does not poison history");
            Check.Equal(true, Loss(h, 258, "w1", before: 1, after: 2), "existing wound still accepts delta at capacity");
            Credit(0, Heal(h, 259, "overflow"), "overflow wound never earned budget");
            Credit(2000, Heal(h, 260, "w1"), "existing data retained and zero budget pruned");
            Check.Equal(true, Loss(h, 261, "new-wound", after: 3), "freed live slot reusable");
            Credit(3000, Heal(h, 262, "new-wound"), "only newly accepted record credited");
            Credit(1000, Heal(h, 263, "w256"), "capacity never discarded another injury");
        });
        yield return new("ReforgeSupportCare.IntegerBoundsRemainFinite", _ => {
            var h = New(); Loss(h, 1, after: double.MaxValue); Loss(h, 2, after: double.MaxValue);
            Credit(1000000000, Heal(h, 3, before: double.MaxValue), "large finite observations saturate per-wound budget without overflow");
            Loss(h, long.MaxValue, after: 1); Credit(0, Heal(h, long.MaxValue), "terminal positive sequence cannot replay");
            Check.Equal(false, Loss(h, long.MinValue, after: 100), "overflowed sequence cannot wrap");
            Check.Equal(true, Get<bool>(h, "IsValid"), "terminal monotonic sequence remains valid");
        });
        yield return new("ReforgeSupportCare.InvalidPatientHasLocalPersistentRefusal", f => {
            foreach (string? id in new string?[] { null, "", " ", " patient", "patient ", "patient\t1", new('p', 161) }) Closed(f, New(id), "invalid patient identity");
            Closed(f, Activator.CreateInstance(T)!, "uninitialized explicit history is distinct from absence");
        });
        yield return new("ReforgeSupportCare.CanonicalScribeRoundtrip", f => {
            var h = New("stable-patient"); Loss(h, 1, "z-terminal", "z-episode", after: 3); Loss(h, 2, "a-terminal", "a-episode", after: 4);
            Credit(1000, Heal(h, 3, "a-terminal", before: 4, after: 3), "partial consumption before saving");
            h = Round(f, h, xml => {
                Check.Equal("a-terminal", xml.SelectSingleNode("/care/wounds/li[1]/injuryId")!.InnerText, "canonical ordinal record order");
                Check.Equal("3000", xml.SelectSingleNode("/care/wounds/li[1]/units")!.InnerText, "actual remaining budget saved");
            });
            Check.Equal(true, Get<bool>(h, "IsValid"), "strict actual Scribe load");
            Check.Equal("stable-patient", Get<string>(h, "PatientId"), "patient identity survives");
            Credit(0, Heal(h, 3, "a-terminal"), "saved shared clock blocks replay");
            Credit(3000, Heal(h, 4, "a-terminal"), "remaining exact budget survives");
            Credit(3000, Heal(h, 5, "z-terminal"), "second terminal identity survives without native injury");
            h = Round(f, h, xml => Check.Equal(0, xml.SelectNodes("/care/wounds/li")!.Count, "zero budget records pruned"));
            Check.Equal(false, Loss(h, 2, "z-terminal", after: 100), "empty saved history retains replay protection");
        });
        yield return new("ReforgeSupportCare.TerminalIdentityRequiresNoNativeReferences", f => {
            var h = Seed(); h = Round(f, h, xml => {
                Check.Equal(0, xml.SelectNodes("//*[@Class or @Ref or @IsNull]")!.Count, "no native deep-save or terminal reference envelope");
            });
            Credit(10000, Heal(h, 2), "removed or dead patient's stable wound identity retains finite budget");
        });
        foreach (string kind in new[] { "duplicate", "missing", "null", "attribute", "child", "garbage", "9223372036854775808" }) {
            string k = kind;
            yield return new("ReforgeSupportCare.CorruptScalarShape." + k, f => {
                foreach (string field in new[] { "schema", "lastSequence", "wounds/li/units" }) Closed(f, Round(f, Seed(), xml => Change(xml, field, k)), field + " " + k);
            });
        }
        yield return new("ReforgeSupportCare.CorruptIdentityAndEnvelope", f => {
            foreach (string field in new[] { "patientId", "wounds/li/injuryId", "wounds/li/episodeId" })
                foreach (string kind in new[] { "duplicate", "missing", "null", "attribute", "child", " ", " padded ", "bad\tidentity" })
                    Closed(f, Round(f, Seed(), xml => Change(xml, field, kind)), field + " " + kind);
            foreach (string kind in new[] { "duplicate", "missing", "null", "attribute", "garbage", "child" })
                Closed(f, Round(f, Seed(), xml => Change(xml, "wounds", kind)), "wound list " + kind);
            Closed(f, Round(f, Seed(), xml => xml.DocumentElement!.AppendChild(xml.CreateElement("unknown"))), "unknown root field");
            Closed(f, Round(f, Seed(), xml => xml.SelectSingleNode("/care/wounds/li")!.AppendChild(xml.CreateElement("unknown"))), "unknown record field");
        });
        yield return new("ReforgeSupportCare.CorruptBoundsAndContradictions", f => {
            foreach (var entry in new[] { ("schema", "2"), ("schema", "-1"), ("lastSequence", "-1"), ("lastSequence", "0"), ("wounds/li/units", "-1"), ("wounds/li/units", "0"), ("wounds/li/units", "1000000001") })
                Closed(f, Round(f, Seed(), xml => Change(xml, entry.Item1, entry.Item2)), entry.ToString());
            Closed(f, Round(f, Seed(), xml => Change(xml, "wounds/li", "duplicate")), "duplicate exact injury record");
            Closed(f, Round(f, Seed(), xml => {
                var list = xml.SelectSingleNode("/care/wounds")!; var n = list.FirstChild!;
                for (int i = 2; i <= 257; i++) { var c = n.CloneNode(true); c["injuryId"]!.InnerText = "w" + i; list.AppendChild(c); }
            }), "oversize saved live list");
            foreach (string kind in new[] { "duplicate", "missing", "True", "garbage", "null", "attribute" })
                Closed(f, Round(f, Seed(), xml => Change(xml, "invalid", kind)), "invalid flag " + kind);
        });
    }
}
