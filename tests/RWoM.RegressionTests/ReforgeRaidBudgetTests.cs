using System.Reflection;
using System.Xml;
using TorannMagic;
using Verse;

namespace RWoM.RegressionTests;

internal static class ReforgeRaidBudgetTests
{
    const BindingFlags F=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static|BindingFlags.Instance;
    static Type T=>Check.NotNull(typeof(MagicAbility).Assembly.GetType("TorannMagic.Reforge.FireMageRaidBudget"),"prepaid scoped raid budget");
    static object? Plan(float budget,float wealth,float[] rolls)=>T.GetMethod("Plan",F)!.Invoke(null,["request-1","map-1","faction-1",budget,wealth,rolls]);
    static V Get<V>(object state,string name)=>(V)T.GetProperty(name,F)!.GetValue(state)!;
    static bool Carrier(object state,int index)=>(bool)T.GetMethod("Carrier",F)!.Invoke(state,[index])!;
    static object Load(RuntimeFixture f,object state,Action<XmlDocument>? change=null)
    {
        string path=Path.Combine(f.WorkingDirectory,"raid-budget.xml");
        try{Scribe.saver.InitSaving(path,"raid");((IExposable)state).ExposeData();Scribe.saver.FinalizeSaving();}finally{Scribe.ForceStop();}
        if(change!=null){var xml=new XmlDocument();xml.Load(path);change(xml);xml.Save(path);}
        var copy=Activator.CreateInstance(T)!;
        try{Scribe.loader.InitLoading(path);((IExposable)copy).ExposeData();Scribe.loader.FinalizeLoading();}finally{Scribe.ForceStop();}
        return copy;
    }
    public static IEnumerable<TestCase> Cases()
    {
        yield return new("ReforgeRaidBudget.FixedOriginalBudget",_=>{
            var low=Check.NotNull(Plan(1000f,0f,new float[18]),"low-wealth roster");
            Check.Equal(18,Get<int>(low,"Count"),"native roster reserved before bodies");
            Check.Equal(4,Get<int>(low,"CarrierCount"),"all class carriers obey quarter quota");
            Check.Equal(980f,Get<float>(low,"Spent"),"900 native plus80 class, inside original1000");
            var high=Check.NotNull(Plan(1000f,500000f,new float[16]),"high-wealth roster");
            Check.Equal(16,Get<int>(high,"Count"),"larger reserve reduces native count");
            Check.Equal(4,Get<int>(high,"CarrierCount"),"wealth does not bypass quota");
            Check.Equal(880f,Get<float>(high,"Spent"),"unused reserve stays unused");
            var rare=Check.NotNull(Plan(1000f,0f,Enumerable.Repeat(.2f,18).ToArray()),"same prepaid native roster");
            Check.Equal(0,Get<int>(rare,"CarrierCount"),"candidate roll is not a guaranteed quota");
        });
        yield return new("ReforgeRaidBudget.InvalidAndSmallRoster",_=>{
            foreach(float b in new[]{0f,-1f,float.NaN,float.PositiveInfinity,10001f})Check.Equal<object?>(null,Plan(b,0f,[]),"unsupported native budget");
            Check.Equal<object?>(null,Plan(1000f,float.NaN,new float[18]),"invalid canonical wealth");
            Check.Equal<object?>(null,Plan(1000f,0f,new float[19]),"no extra reroll vector");
            var rolls=new float[18];rolls[2]=1f;Check.Equal<object?>(null,Plan(1000f,0f,rolls),"rolls are half-open");
            var small=Check.NotNull(Plan(200f,10000000f,new float[3]),"small prepaid cohort");
            Check.Equal(1,Get<int>(small,"CarrierCount"),"one affordable small-roster exception");
            Check.Equal(170f,Get<float>(small,"Spent"),"exception still costs20");
            var poor=Check.NotNull(Plan(100f,0f,new float[1]),"small low reserve");
            Check.Equal(0,Get<int>(poor,"CarrierCount"),"exception never exceeds class reserve");
        });
        yield return new("ReforgeRaidBudget.SavedRollsAndIntegrity",f=>{
            var rolls=Enumerable.Repeat(.9f,18).ToArray();rolls[3]=0f;rolls[8]=.1f;
            var original=Check.NotNull(Plan(1000f,0f,rolls),"chosen roster");rolls[0]=0f;
            var copy=Load(f,original);Check.Equal(true,Get<bool>(copy,"IsValid"),"actual Scribe roundtrip");
            for(int i=0;i<18;i++)Check.Equal(i==3||i==8,Carrier(copy,i),"saved selection retains original rolls");
            Check.Equal(940f,Get<float>(copy,"Spent"),"native and class cost retained");
            var broken=Load(f,original,xml=>xml.SelectSingleNode("//budget")!.InnerText="NaN");
            Check.Equal(false,Get<bool>(broken,"IsValid"),"bad frozen budget cannot regenerate roster");
            Check.Equal(false,Carrier(broken,3),"invalid request grants nothing");
        });
    }
}
