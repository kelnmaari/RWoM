using System.Reflection;
using System.Xml;
using TorannMagic.ModOptions;
using Verse;
namespace RWoM.RegressionTests;
internal static class ReforgeTreeTests
{
    const string Fire = "InnerFire";
    static Type T(string name) => Check.NotNull(typeof(Settings).Assembly.GetType("TorannMagic.Reforge." + name), name);
    static object Call(object target, string method, params object[] args) => Check.NotNull(target.GetType().GetMethod(method), method).Invoke(target, args)!;
    static object Get(object target, string property) => Check.NotNull(target.GetType().GetProperty(property), property).GetValue(target)!;
    static object New(string family = Fire)
    {
        object ledger = Activator.CreateInstance(T("ProgressionLedger"), ["tree-lineage"])!;
        Call(ledger, "ActivateFamily", family);
        return ledger;
    }
    static object Family(object ledger, string family = Fire) => Call(ledger, "GetFamily", family);
    static object Build(object ledger, string family = Fire) => Get(Family(ledger, family), "Build");
    static bool Buy(object ledger, string line, bool capable = false, string family = Fire) => (bool)Call(ledger, "PurchaseRank", family, line, capable);
    static bool Trial(object ledger, string trial, string family = Fire, string? profile = null) => (bool)Call(ledger, "RecordTrial", family, profile ?? family + ".tree.v1", trial);
    static string[] Trials(string family = Fire) => ((IEnumerable<string>)Get(CallStatic("ReforgeProfile", "ForFamily", family), "TrialIds")).ToArray();
    static object CallStatic(string type, string method, params object[] args) => Check.NotNull(T(type).GetMethod(method), method).Invoke(null,args)!;
    static void CreditDay(object ledger, int day, string family = Fire)
    {
        foreach (int part in new[] { 0, 1 })
        {
            long tick = day * 60000L + part;
            var receipt = Activator.CreateInstance(T("ContributionReceipt"), [$"event-{day}-{part}", tick, family, "Work", 600000L, "project-" + part, 2500L])!;
            Check.Equal(600000L, (long)Call(ledger,"Credit",receipt,tick), "Credited daily contribution");
        }
    }
    static object Earn(int days = 44, string family = Fire)
    {
        var ledger = New(family);
        for (int day = 0; day < days; day++) CreditDay(ledger, day, family);
        return ledger;
    }
    static void Line(object ledger, string line, int count, string family = Fire)
    {
        for (int rank=1; rank<=count; rank++) Check.Equal(true, Buy(ledger,line,family:family), line + " rank " + rank);
    }
    static void Prerequisites(object ledger, string family = Fire)
    {
        foreach (string line in new[] { "Core1", "Core2", "Core3", "ActiveA", "DoctrineA" }) Line(ledger,line,3,family);
        Line(ledger,"Passive1",5,family);
    }
    static void Receipts(object ledger, string family = Fire)
    {
        foreach (string trial in Trials(family)) Check.Equal(true,Trial(ledger,trial,family), "Unique authored receipt");
    }
    static object Complete(string family = Fire)
    {
        var ledger = Earn(319,family); // Actual credited XP reaches level 60.
        Prerequisites(ledger,family);
        Receipts(ledger,family);
        Check.Equal(true,Buy(ledger,"Ultimate",true,family), "Earned ultimate");
        Line(ledger,"ActiveB",3,family);
        Line(ledger,"Passive2",5,family);
        Line(ledger,"Passive3",5,family);
        Line(ledger,"ResourceDiscipline",5,family);
        return ledger;
    }
    static object RoundTrip(object ledger, RuntimeFixture fixture, Action<XmlDocument>? mutate = null)
    {
        string path=Path.Combine(fixture.WorkingDirectory,"tree.xml");
        Scribe.saver.InitSaving(path,"ledger");
        ((IExposable)ledger).ExposeData();
        Scribe.saver.FinalizeSaving();
        if (mutate != null) { var xml=new XmlDocument(); xml.Load(path); mutate(xml); xml.Save(path); }
        object loaded=Activator.CreateInstance(T("ProgressionLedger"))!;
        Scribe.loader.InitLoading(path);
        ((IExposable)loaded).ExposeData();
        Scribe.loader.FinalizeLoading();
        return loaded;
    }
    static XmlNode Node(XmlDocument xml, string path) => Check.NotNull(xml.SelectSingleNode("/ledger/families/li/"+path),path);
    public static IEnumerable<TestCase> Cases()
    {
        yield return new("ReforgeTree.UltimateReachableWithOnlyActiveB", f => {
            var ledger=Earn(319);
            foreach(string line in new[]{"Core1","Core2","Core3","ActiveB","DoctrineA"})Line(ledger,line,3);
            Line(ledger,"Passive1",5);Receipts(ledger);
            Check.Equal(0,(int)Call(Build(ledger),"Rank","ActiveA"),"no ActiveA prerequisite purchased");
            Check.Equal(true,Buy(ledger,"Ultimate",true),"either rank3 new active qualifies");
        });
        yield return new("ReforgeTree.AuthoredProfilesAndEarnedBudget", f => {
            var ledger=New();
            Check.Equal(false,Buy(ledger,"Core1"),"No unearned point");
            var first=Activator.CreateInstance(T("ContributionReceipt"), ["first",1L,Fire,"Work",100000L,"project",2500L])!;
            Call(ledger,"Credit",first,1L);
            Check.Equal(true,Buy(ledger,"Core1"),"Earned point");
            Check.Equal(false,Buy(ledger,"Core2"),"Core2 access gate");
            Check.Equal(false,Buy(ledger,"Core3"),"Core3 access gate");
            Check.Equal(false,Buy(ledger,"unknown"),"Unknown line");
            var cached=Build(ledger);
            Call(ledger,"ActivateFamily","Priest");
            Check.Equal(false,Buy(ledger,"Core1",family:Fire),"Inactive cached family cannot purchase");
            Check.Equal(false,Trial(ledger,Trials()[0]),"Inactive family cannot receive trials");
            Check.Equal(1,(int)Get(cached,"SpentPoints"),"Cached read view unchanged");
            Check.Equal(0,cached.GetType().GetMethods().Count(m=> m.Name == "Purchase" || m.Name == "RecordTrial"),"No public cached mutation");
        });
        yield return new("ReforgeTree.UntouchedFamiliesAndInnateAccess", f => {
            foreach(string family in new[]{Fire,"Priest","Gladiator","unknown"}) {
                var ledger=RoundTrip(New(family),f);
                Check.Equal(true,(bool)Get(ledger,"IsValid"),"Untouched "+family);
                Check.Equal(family!="unknown",(bool)Call(Family(ledger,family),"HasCoreAccess","Core1"),"Innate supported core");
                Check.Equal(false,(bool)Call(Family(ledger,family),"HasCoreAccess","Core2"),"Level1 second core locked");
            }
            var unsupported=RoundTrip(New("unknown"),f,xml=> {
                var build=Node(xml,"build"); build.RemoveAll();
                build.InnerXml="<schema>1</schema><profileId>unknown.tree.v1</profileId><ranks/><trials/>";
            });
            Check.Equal(false,(bool)Get(unsupported,"IsValid"),"Explicit unsupported build fails closed");
        });
        yield return new("ReforgeTree.AllRankGates", f => {
            var entries=new Dictionary<string,int[]> {
                ["Core1"]=[2,8,16], ["Core2"]=[5,8,16], ["Core3"]=[10,10,16],
                ["ActiveA"]=[10,18,26], ["ActiveB"]=[20,28,36],
                ["Passive1"]=[2,6,12,20,28], ["Passive2"]=[2,6,12,20,28], ["Passive3"]=[2,6,12,20,28],
                ["ResourceDiscipline"]=[2,6,10,14,18], ["DoctrineA"]=[20,24,28], ["DoctrineB"]=[20,24,28] };
            foreach (var entry in entries) foreach (int gate in entry.Value.Distinct()) {
                foreach (int level in new[] {gate-1,gate}) {
                    var ledger=RoundTrip(New(),f,xml=>Node(xml,"lifetime").InnerText=CallStatic("CareerCurve","CumulativeUnits",level).ToString()!);
                    int allowed=entry.Value.Count(g=>g<=level);
                    for(int rank=0;rank<entry.Value.Length+1;rank++) Check.Equal(rank<allowed,Buy(ledger,entry.Key),$"{entry.Key} level {level} next {rank+1}");
                }
            }
        });
        yield return new("ReforgeTree.UltimateReachableAt30WithoutActiveB", f => {
            foreach(string family in new[]{Fire,"Priest","Gladiator"}) {
                var ledger=Earn(44,family);
                Check.Equal(30,(int)Get(Family(ledger,family),"Level"),"Level30 credited");
                Prerequisites(ledger,family);
                Check.Equal(20,(int)Get(Build(ledger,family),"SpentPoints"),"Exactly20 prerequisite points");
                Check.Equal(false,Buy(ledger,"Ultimate",true,family),"Missing trials");
                Receipts(ledger,family);
                Check.Equal(false,Buy(ledger,"Ultimate",false,family),"Incapable native profile");
                Check.Equal(true,Buy(ledger,"Ultimate",true,family),"Reachable at30");
                Check.Equal(0,(int)Call(Build(ledger,family),"Rank","ActiveB"),"No hidden B requirement");
                Check.Equal(false,Buy(ledger,"DoctrineB",family:family),"Exclusive doctrine");
                Check.Equal(false,Buy(ledger,"Ultimate",true,family),"No second ultimate");
            }
        });
        yield return new("ReforgeTree.UltimateNeedsOneFreeEarnedPoint", f => {
            var ledger=Earn(); Prerequisites(ledger); Receipts(ledger);
            Line(ledger,"Passive2",5); Line(ledger,"ResourceDiscipline",4);
            Check.Equal(29,(int)Get(Build(ledger),"SpentPoints"),"All29 earned points spent");
            Check.Equal(false,Buy(ledger,"Ultimate",true),"No free earned point for ultimate");
        });
        yield return new("ReforgeTree.TrialsArePermanentSpecificAndUnique", f => {
            var ledger=New();
            Check.Equal(false,Trial(ledger,"arbitrary"),"Arbitrary trial rejected");
            Check.Equal(false,Trial(ledger,Trials("Priest")[0]),"Other class trial rejected");
            Check.Equal(false,Trial(ledger,Trials()[0],profile:"Priest.tree.v1"),"Profile mismatch rejected");
            Receipts(ledger);
            ledger=RoundTrip(ledger,f);
            foreach(string trial in Trials()) Check.Equal(false,Trial(ledger,trial),"Permanent duplicate rejected");
            Check.Equal(3,((IEnumerable<string>)Get(Build(ledger),"TrialReceipts")).Count(),"Three unique receipts");
            Call(ledger,"ActivateFamily","unknown");
            Check.Equal(false,Buy(ledger,"Core1",family:"unknown"),"Unknown family cannot buy");
            Check.Equal(false,Trial(ledger,Trials()[0],"unknown"),"Unknown family cannot trial");
        });
        yield return new("ReforgeTree.Complete39AndPureMasteryRoundTrip", f => {
            var ledger=RoundTrip(Complete(),f);
            Check.Equal(39,(int)Get(Build(ledger),"SpentPoints"),"Complete39");
            Check.Equal(39L,(long)Get(Family(ledger),"AwardedPoints"),"No post40 points");
            Check.Equal(15d,(double)Call(ledger,"MasteryPercent",Fire,true,false),"Level60 mastery");
            Check.Equal(7.5d,(double)Call(ledger,"MasteryPercent",Fire,true,true),"Dual budget split");
            Check.Equal(0d,(double)Call(ledger,"MasteryPercent",Fire,false,false),"Capability required");
            Check.Equal(false,Buy(ledger,"DoctrineB"),"No40th rank");
            var unfinished=Earn(319);
            Check.Equal(0d,(double)Call(unfinished,"MasteryPercent",Fire,true,false),"Unfinished tree no mastery");
            foreach(int level in new[]{40,41,50,60,80,100}) {
                var atLevel=RoundTrip(ledger,f,xml=>Node(xml,"lifetime").InnerText=CallStatic("CareerCurve","CumulativeUnits",level).ToString()!);
                double m=Math.Max(0,level-40);
                Check.Equal(30*m/(m+20),(double)Call(atLevel,"MasteryPercent",Fire,true,false),"Reference mastery "+level);
            }
        });
        yield return new("ReforgeTree.Old1BMissingBuildPreservesAccounting", f => {
            var ledger=Earn();
            long xp=(long)Get(Family(ledger),"LifetimeUnits");
            long marks=(long)Get(Family(ledger),"ServiceMarks");
            ledger=RoundTrip(ledger,f,xml=> {var build=Node(xml,"build"); build.ParentNode!.RemoveChild(build);});
            Check.Equal(true,(bool)Get(ledger,"IsValid"),"Old1B valid");
            Check.Equal(xp,(long)Get(Family(ledger),"LifetimeUnits"),"No XP change");
            Check.Equal(marks,(long)Get(Family(ledger),"ServiceMarks"),"No mark change");
            Check.Equal(0,(int)Get(Build(ledger),"SpentPoints"),"No fictional upgrades");
            Check.Equal(0,((IEnumerable<string>)Get(Build(ledger),"TrialReceipts")).Count(),"No fictional trials");
            ledger=RoundTrip(ledger,f);
            Check.Equal(true,Buy(ledger,"Core1"),"Fresh tree remains usable");
        });
        yield return new("ReforgeTree.CorruptBuildFailsClosedWithoutReset", f => {
            var source=Complete();
            foreach(string mutation in new[]{"schema","profile","negative","overcap","budget","dual","trial","duplicateTrial","missingRankList","explicitNull","duplicateBuild","duplicateRank"}) {
                var ledger=RoundTrip(source,f,xml=> {
                    var build=Node(xml,"build");
                    switch(mutation) {
                        case "schema": build.SelectSingleNode("schema")!.InnerText="99"; break;
                        case "profile": build.SelectSingleNode("profileId")!.InnerText="unknown"; break;
                        case "negative": build.SelectSingleNode("ranks/li/units")!.InnerText="-1"; break;
                        case "overcap": build.SelectSingleNode("ranks/li/units")!.InnerText="4"; break;
                        case "budget": Node(xml,"lifetime").InnerText="0"; break;
                        case "dual": var doctrine=build.SelectSingleNode("ranks/li[id='DoctrineA']")!.CloneNode(true); doctrine.SelectSingleNode("id")!.InnerText="DoctrineB"; build.SelectSingleNode("ranks")!.AppendChild(doctrine); break;
                        case "trial": build.SelectSingleNode("trials/li")!.InnerText="Priest.wound-care"; break;
                        case "duplicateTrial": build.SelectSingleNode("trials/li[2]")!.InnerText=build.SelectSingleNode("trials/li[1]")!.InnerText; break;
                        case "missingRankList": var ranks=build.SelectSingleNode("ranks")!; ranks.ParentNode!.RemoveChild(ranks); break;
                        case "duplicateBuild": build.ParentNode!.AppendChild(build.CloneNode(true)); break;
                        case "duplicateRank": build.SelectSingleNode("ranks")!.AppendChild(build.SelectSingleNode("ranks/li")!.CloneNode(true)); break;
                        case "explicitNull": build.RemoveAll(); ((XmlElement)build).SetAttribute("IsNull","True"); break;
                    }
                });
                Check.Equal(false,(bool)Get(ledger,"IsValid"),"Corrupt "+mutation);
                if(mutation=="duplicateBuild" || mutation=="explicitNull")
                {
                    ledger=RoundTrip(ledger,f);
                    Check.Equal(false,(bool)Get(ledger,"IsValid"),"Corruption stays closed after resave "+mutation);
                }
                Check.Equal(false,Buy(ledger,"Core1"),"No reset purchase "+mutation);
                Check.Equal(false,Trial(ledger,Trials()[0]),"No reset trial "+mutation);
                Check.Equal(0d,(double)Call(ledger,"MasteryPercent",Fire,true,false),"No corrupt mastery");
                Check.Equal(mutation=="budget"?0L:(long)Get(Family(source),"LifetimeUnits"),(long)Get(Family(ledger),"LifetimeUnits"),"Saved XP retained");
            }
        });
        yield return new("ReforgeTree.UltimateEveryIndependentGate", f => {
            var baseLedger=Earn(); Prerequisites(baseLedger); Receipts(baseLedger);
            foreach(string mutation in new[]{"level29","marks59","core","passive","doctrine","activeA"}) {
                var ledger=RoundTrip(baseLedger,f,xml=> {
                    if(mutation=="level29") Node(xml,"lifetime").InnerText=CallStatic("CareerCurve","CumulativeUnits",29).ToString()!;
                    else if(mutation=="marks59") { Node(xml,"marks").InnerText="59"; Node(xml,"qualifiedDays").InnerText="30"; }
                    else { string line=mutation=="core"?"Core3":mutation=="passive"?"Passive1":mutation=="doctrine"?"DoctrineA":"ActiveA"; var units=Node(xml,"build/ranks/li[id='"+line+"']/units"); units.InnerText=(int.Parse(units.InnerText)-1).ToString(); }
                });
                Check.Equal(true,(bool)Get(ledger,"IsValid"),"Legal unmet gate "+mutation);
                Check.Equal(false,Buy(ledger,"Ultimate",true),"Ultimate denied "+mutation);
            }
        });
    }
}




