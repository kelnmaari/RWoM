#if RW17
using System;
using RimWorld;
using Verse;
namespace TorannMagic.Reforge
{
    internal sealed class FireMageAssessmentDescriptor
    {
        internal int Kind {get;}
        internal int Silver {get;}
        internal int Work {get;}
        internal string Trial {get;}
        internal string Title {get;}
        internal string PracticalSteps {get;}
        FireMageAssessmentDescriptor(int kind,int silver,int work,string trial,string title,string steps)
        {Kind=kind;Silver=silver;Work=work;Trial=trial;Title=title;PracticalSteps=steps;}
        static readonly FireMageAssessmentDescriptor[] entries={
            new FireMageAssessmentDescriptor(1,300,25000,"InnerFire.protect-allies","Protect allies",
                "Pay 300 Silver, personally work 25000 ticks, complete a paid Inner Fire cast protecting two distinct allies, then a paid Firebreak covering both while that same aura protects them."),
            new FireMageAssessmentDescriptor(2,500,35000,"InnerFire.safe-firebreaks","Safe routes",
                "Pay 500 Silver, personally work 35000 ticks, and complete two paid connected Firebreak routes of at least three cells containing an eligible ally. The routes must share no cells."),
            new FireMageAssessmentDescriptor(3,800,50000,"InnerFire.support-days","Support coordination",
                "Pay 800 Silver, personally work 50000 ticks, complete paid Inner Fire, then support at least two distinct allies doing 2500 distinct useful native research ticks. Aura uptime gives no progress.")};
        internal static FireMageAssessmentDescriptor For(int kind)=>kind>=1 && kind<=3?entries[kind-1]:null;
        internal static bool SilverAvailable
        {
            get
            {
                var def=DefDatabase<ThingDef>.GetNamedSilentFail("Silver");
                if(def==null || def!=ThingDefOf.Silver || def.stackLimit<=0)return false;
                float value=def.BaseMarketValue;
                return !float.IsNaN(value) && !float.IsInfinity(value) && value==1f;
            }
        }
        internal bool Prerequisites(PawnCareerArchive a)
        {
            var family=a?.Ledger?.GetFamily("InnerFire");
            return family?.Build!=null && (Kind==2 || family.HasCoreAccess("Core3"))
                && (Kind==3 || family.Build.Rank("ActiveA")>=1) && !family.Build.TrialReceipts.Contains(Trial);
        }
    }
    internal sealed class FireMageAssessmentView
    {
        internal readonly long Attempt;
        internal readonly int Kind,Silver,RequiredWork,Worked,Collected,SupportTicks,Allies,Routes;
        internal readonly string Title,PracticalSteps,Status;
        internal readonly bool Paid,Active;
        internal FireMageAssessmentView(FireMageAssessmentState s)
        {
            var d=FireMageAssessmentDescriptor.For(s.Kind);
            Attempt=s.Sequence;Kind=s.Kind;Silver=d?.Silver??0;RequiredWork=d?.Work??0;Worked=s.Worked;
            Collected=s.Collected;SupportTicks=s.SupportTicks;Allies=s.Allies;Routes=s.Routes;
            Title=d?.Title??"Fire Mage assessment";PracticalSteps=d?.PracticalSteps??"Select a practical assessment.";
            Status=s.Phase.ToString();Paid=s.Paid;Active=s.Active;
        }
    }
}
#endif
