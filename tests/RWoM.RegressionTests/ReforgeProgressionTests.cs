using System.Reflection;
using TorannMagic.ModOptions;
using Verse;
namespace RWoM.RegressionTests;

internal static class ReforgeProgressionTests
{
    static Type T(string name) => Check.NotNull(typeof(Settings).Assembly.GetType("TorannMagic.Reforge." + name), "Progression type " + name);
    static object Call(object o, string method, params object[] args) => o.GetType().GetMethod(method)!.Invoke(o, args)!;
    static long L(object o, string name) => (long)o.GetType().GetProperty(name)!.GetValue(o)!;
    static object New() => Activator.CreateInstance(T("ProgressionLedger"), ["lineage-1"])!;
    static void Active(object l, string family) => Call(l, "ActivateFamily", family);
    static object Family(object l, string family = "a") => Call(l, "GetFamily", family);
    static long Credit(object l, string id, long tick, long amount, string source = "Work", string project = "p", long participation = 0, string family = "a", long? now = null)
    {
        object receipt = Activator.CreateInstance(T("ContributionReceipt"), [id, tick, family, source, amount, project, participation])!;
        return (long)Call(l, "Credit", receipt, now ?? tick);
    }
    static long Curve(string method, int level) => (long)T("CareerCurve").GetMethod(method)!.Invoke(null, [level])!;
    static object RoundTrip(object l, RuntimeFixture f, Action<string>? change = null)
    {
        string path = Path.Combine(f.WorkingDirectory, "ledger.xml");
        Scribe.saver.InitSaving(path, "ledger");
        ((IExposable)l).ExposeData();
        Scribe.saver.FinalizeSaving();
        change?.Invoke(path);
        object loaded = Activator.CreateInstance(T("ProgressionLedger"))!;
        Scribe.loader.InitLoading(path);
        ((IExposable)loaded).ExposeData();
        Scribe.loader.FinalizeLoading();
        return loaded;
    }
    public static IEnumerable<TestCase> Cases()
    {
        yield return new("ReforgeProgression.ReferenceArithmetic", f =>
        {
            foreach (var pair in new[] { (2, 100L), (5, 620L), (10, 2820L), (30, 51620L), (40, 117520L), (41, 126200L), (50, 224420L), (60, 382320L), (80, 891120L), (100, 1723920L) })
                Check.Equal(pair.Item2 * 1000, Curve("CumulativeUnits", pair.Item1), "Cumulative reference");
            Check.Equal(8680000L, Curve("IncrementalUnits", 40), "Incremental L40");
            Check.Equal(long.MaxValue, Curve("CumulativeUnits", int.MaxValue), "Threshold saturates");
            Check.Equal(long.MaxValue, Curve("IncrementalUnits", int.MaxValue), "Cost saturates");
            Check.Equal(39L, Curve("AwardedPoints", 100), "No post40 points");
            Check.Equal(0L, Curve("AwardedPoints", 1), "New career");
            int level = (int)T("CareerCurve").GetMethod("LevelForUnits")!.Invoke(null, [long.MaxValue])!;
            Check.Equal(true, level > 100 && level < 2000000, "Finite storage boundary");
        });
        yield return new("ReforgeProgression.SharedDailyAndSources", f =>
        {
            var l = New();
            Active(l, "a");
            Check.Equal(240000L, Credit(l, "b", 1, 999000, "Book"), "Book cap");
            Check.Equal(300000L, Credit(l, "f", 2, 999000, "Fallback"), "Fallback cap");
            Check.Equal(120000L, Credit(l, "t", 3, 999000, "Training"), "Training cap");
            Check.Equal(540000L, Credit(l, "w", 4, 999000), "Remaining daily");
            Active(l, "b");
            Check.Equal(0L, Credit(l, "other", 5, 100000, family: "b"), "Family switch shares cap");
            Check.Equal(0L, Credit(l, "w", 6, 100000, family: "b"), "Cross-family event duplicate");
            Check.Equal(1000L, Credit(l, "next", 60000, 1000, family: "b"), "New day contains no queued excess");
            Check.Equal(1000L, L(Family(l, "b"), "LifetimeUnits"), "No banked award");
        });
        yield return new("ReforgeProgression.ActiveAndTimeGuards", f =>
        {
            var l = New();
            Active(l, "a");
            Check.Equal(0L, Credit(l, "wrong", 1, 1000, family: "b"), "Inactive family rejected");
            Check.Equal(1000L, Credit(l, "ok", 10, 1000), "Active award");
            Check.Equal(0L, Credit(l, "back", 9, 1000), "Clock rewind rejected");
            Check.Equal(0L, Credit(l, "future", 12, 1000, now: 11), "Future event rejected");
            Check.Equal(1000L, Credit(l, "day2", 60000, 1000), "Advance day");
            Check.Equal(0L, Credit(l, "old-renamed", 10, 1000, now: 60001), "Pruned events unconditionally stale");
        });
        yield return new("ReforgeProgression.RealScribeReceiptsAndEncounter", f =>
        {
            var l = New();
            Active(l, "a");
            Check.Equal(200000L, Credit(l, "c1", 1, 200000, "Encounter", "raid"), "Encounter award");
            l = RoundTrip(l, f);
            Check.Equal(0L, Credit(l, "c1", 2, 200000, "Encounter", "raid"), "Reload replay rejected");
            Active(l, "b");
            Check.Equal(100000L, Credit(l, "c2", 60000, 200000, "Encounter", "raid", family: "b"), "Encounter budget survives day and family");
            l = RoundTrip(l, f);
            Check.Equal(0L, Credit(l, "c3", 120000, 200000, "Encounter", "raid", family: "b"), "Encounter cap persists");
        });
        yield return new("ReforgeProgression.ServiceUsesCreditedEvidence", f =>
        {
            var l = New();
            Active(l, "a");
            Credit(l, "book", 1, 240000, "Book", "book", 50000);
            Credit(l, "train", 2, 120000, "Training", "train", 50000);
            Check.Equal(0L, L(Family(l), "ServiceMarks"), "Excluded sources");
            Credit(l, "w1", 3, 100000, "Work", "p1", 2500);
            Check.Equal(1L, L(Family(l), "ServiceMarks"), "Qualified duration");
            Credit(l, "w2", 4, 740000, "Work", "p2", 2500);
            Check.Equal(1L, L(Family(l), "ServiceMarks"), "Gross rejected excess cannot grant second");
            l = RoundTrip(l, f);
            Credit(l, "w3", 60000, 1000000, "Work", "p1", 2500);
            Check.Equal(2L, L(Family(l), "ServiceMarks"), "One project only one mark");
            Credit(l, "w4", 60001, 1000, "Work", "p2", 0);
            Check.Equal(3L, L(Family(l), "ServiceMarks"), "Second distinct project");
            Credit(l, "w5", 60002, 199000, "Work", "p3", 2500);
            Check.Equal(3L, L(Family(l), "ServiceMarks"), "Two marks daily maximum");
        });
        yield return new("ReforgeProgression.FastEncounterAndTrainingGate", f =>
        {
            var l = New();
            Active(l, "a");
            Credit(l, "raid", 1, 300000, "Encounter", "r");
            Check.Equal(1L, L(Family(l), "ServiceMarks"), "Decisive encounter substitutes duration");
            for (int day = 1;
            day <= 3;
            day++)
                Credit(l, "work" + day, day * 60000, 1200000);
            Check.Equal(0L, Credit(l, "training", 240000, 1000, "Training"), "Training rejected at level10+");
        });
        yield return new("ReforgeProgression.FractionalAwardsAndReceiptValidation", f =>
        {
            var l = New();
            Active(l, "a");
            Check.Equal(0L, Credit(l, "bad", 1, -1), "Negative amount");
            Check.Equal(0L, Credit(l, "bad", 1, 1000, "Unknown"), "Unknown source");
            Check.Equal(0L, Credit(l, "", 1, 1000), "Empty identity");
            Check.Equal(0L, Credit(l, "bad", 1, 1000, participation: -1), "Negative evidence");
            Check.Equal(1L, Credit(l, "fraction", 1, 1), "Thousandth retained");
            l = RoundTrip(l, f);
            Check.Equal(1L, L(Family(l), "LifetimeUnits"), "Fraction persists");
            Check.Equal(0L, Credit(l, "fraction", 2, 1000), "Fraction event cannot replay");
        });
        yield return new("ReforgeProgression.RealScribeAllSourceCounters", f =>
        {
            var l = New();
            Active(l, "a");
            Credit(l, "b", 1, 200000, "Book");
            Credit(l, "t", 2, 100000, "Training");
            Credit(l, "f", 3, 250000, "Fallback");
            l = RoundTrip(l, f);
            Check.Equal(40000L, Credit(l, "b2", 4, 100000, "Book"), "Persisted book remaining");
            Check.Equal(20000L, Credit(l, "t2", 5, 100000, "Training"), "Persisted training remaining");
            Check.Equal(50000L, Credit(l, "f2", 6, 100000, "Fallback"), "Persisted fallback remaining");
            Check.Equal(540000L, Credit(l, "w", 7, 1200000), "Persisted global cap");
        });
        yield return new("ReforgeProgression.TrainingStopsAtLevel10", f =>
        {
            var l = New();
            Active(l, "a");
            for (int day = 0;
day < 2;
day++)
                Credit(l, "w" + day, day * 60000, 1200000);
            Credit(l, "w2", 120000, 400000);
            Check.Equal(9, (int)Family(l).GetType().GetProperty("Level")!.GetValue(Family(l))!, "Below10 boundary");
            Check.Equal(20000L, Credit(l, "train", 120001, 120000, "Training"), "Only remaining XP below10 credited");
            Check.Equal(0L, Credit(l, "train2", 180000, 120000, "Training"), "No training with empty daily budget at10");
        });
        yield return new("ReforgeProgression.StorageExhaustionRetainsPrecision", f =>
        {
            var l = New();
            Active(l, "a");
            l = RoundTrip(l, f, p =>
            {
                var d = new System.Xml.XmlDocument();
                d.Load(p);
                d.SelectSingleNode("/ledger/families/li/lifetime")!.InnerText = (long.MaxValue - 2).ToString();
                d.Save(p);
            });
            Check.Equal(2L, Credit(l, "last", 1, long.MaxValue), "Only representable XP credited");
            Check.Equal(long.MaxValue, L(Family(l), "LifetimeUnits"), "Saturating storage");
            Check.Equal(0L, Credit(l, "overflow", 2, long.MaxValue), "No wrap at limit");
            Check.Equal(39L, L(Family(l), "AwardedPoints"), "Finite awards at storage boundary");
            Check.Equal(true, L(Family(l), "RemainderUnits") >= 0, "Exact finite remainder");
        });
        yield return new("ReforgeProgression.CorruptSavesFailClosed", f =>
        {
            foreach (string mutation in new[] { "daily", "books", "curve", "missing", "duplicateReceipt", "duplicateFamily", "active" })
            {
                var l = New();
                Active(l, "a");
                Credit(l, "receipt", 1, 1000);
                l = RoundTrip(l, f, p =>
                {
                    var d = new System.Xml.XmlDocument();
                    d.Load(p);
                    if (mutation == "duplicateReceipt" || mutation == "duplicateFamily")
                    {
                        var parent = d.SelectSingleNode(mutation == "duplicateReceipt" ? "/ledger/receipts" : "/ledger/families")!;
                        parent.AppendChild(parent.FirstChild!.CloneNode(true));
                    }
                    else if (mutation == "missing")
                    {
                        var node = d.SelectSingleNode("/ledger/daily")!;
                        node.ParentNode!.RemoveChild(node);
                    }
                    else
                        d.SelectSingleNode("/ledger/" + (mutation == "active" ? "activeFamily" : mutation))!.InnerText = mutation == "active" ? "absent" : "-1";
                    d.Save(p);
                });
                Check.Equal(0L, Credit(l, "new", 60000, 1000), "Corrupt " + mutation + " cannot reset day");
                Check.Equal(1000L, L(Family(l), "LifetimeUnits"), "Corrupt " + mutation + " preserves XP");
            }
        });
        yield return new("ReforgeProgression.ReceiptCapacityFailsClosed", f =>
        {
            var l = New();
            Active(l, "a");
            for (int i = 0;
            i < 4096;
            i++)
                Check.Equal(1L, Credit(l, "e" + i, 1, 1), "Distinct tiny receipt");
            Check.Equal(0L, Credit(l, "capacity", 2, 1), "Receipt overflow rejected");
            Check.Equal(true, (bool)Check.NotNull(l.GetType().GetProperty("ReceiptCapacityExhausted"), "Visible receipt storage limit").GetValue(l)!, "Receipt capacity reason visible");
            l = RoundTrip(l, f);
            Check.Equal(0L, Credit(l, "after-load", 3, 1), "Limit persists");
            Check.Equal(1L, Credit(l, "nextday", 60000, 1), "New day prunes receipts");
            Check.Equal(0L, Credit(l, "renamed-old", 1, 1, now: 60001), "Pruning cannot revive stale timestamp");
        });
        yield return new("ReforgeProgression.EmptyLedgerAndFamilyServiceRoundTrip", f =>
        {
            var l = RoundTrip(New(), f);
            Active(l, "a");
            l = RoundTrip(l, f);
            Credit(l, "a-work", 1, 100000, "Work", "p", 2500);
            Active(l, "b");
            Check.Equal(0L, Credit(l, "a-work", 2, 100000, "Work", "p", 2500, "b"), "Same event cannot earn switched service");
            Credit(l, "b-work", 3, 100000, "Work", "q", 2500, "b");
            Check.Equal(1L, L(Family(l, "b"), "ServiceMarks"), "B owns service");
            l = RoundTrip(l, f);
            Active(l, "a");
            Credit(l, "a-next", 60000, 100000, "Work", "new", 2500);
            Check.Equal(2L, L(Family(l), "ServiceMarks"), "A archive survives return and rollover");
            Check.Equal(1L, L(Family(l, "b"), "ServiceMarks"), "B archive retained");
            Check.Equal(2L, L(Family(l), "QualifiedDays"), "Actual qualified day count");
        });
        yield return new("ReforgeProgression.FiniteAwardsOnRealCredit", f =>
        {
            var l = New();
            Active(l, "a");
            for (int day = 0;
            day < 98;
            day++)
                Credit(l, "w" + day, day * 60000, 1200000);
            Check.Equal(40, (int)Family(l).GetType().GetProperty("Level")!.GetValue(Family(l))!, "Level40 on credited ledger");
            Check.Equal(39L, L(Family(l), "AwardedPoints"), "39 lifetime award provenance derived from XP");
            for (int day = 98;
            day < 106;
            day++)
                Credit(l, "w" + day, day * 60000, 1200000);
            l = RoundTrip(l, f);
            Check.Equal(41, (int)Family(l).GetType().GetProperty("Level")!.GetValue(Family(l))!, "Post40 real progression");
            Check.Equal(39L, L(Family(l), "AwardedPoints"), "No post40 point grant");
            Check.Equal(1000L, L(Family(l), "RemainderUnits") / 1000, "Level41 remainder");
        });
        yield return new("ReforgeProgression.MalformedSchemaFailsClosed", f =>
        {
            var l = New();
            Active(l, "a");
            Credit(l, "w", 1, 1000);
            l = RoundTrip(l, f, p => File.WriteAllText(p, File.ReadAllText(p).Replace("<schema>1</schema>", "<schema>99</schema>")));
            Check.Equal(0L, Credit(l, "new", 2, 1000), "Unknown ledger cannot mint budgets");
            Check.Equal(1000L, L(Family(l), "LifetimeUnits"), "Existing data retained");
        });
    }
}
