#if RW17
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using Verse;
using RimWorld;
namespace TorannMagic.Reforge
{
    internal static class FireMageCombatWire
    {
        internal static bool Finite(double n)=>!double.IsNaN(n)&&!double.IsInfinity(n);
        internal static void Number(ref double value,string label,ref bool invalid)
        {
            if(Scribe.mode==LoadSaveMode.LoadingVars)
                try{if(!double.TryParse(FireboltHitDescriptor.Text(Scribe.loader.curXmlParent,label),NumberStyles.Float,CultureInfo.InvariantCulture,out value)||!Finite(value))invalid=true;}
                catch(FormatException){invalid=true;}
            else Scribe_Values.Look(ref value,label,0d,true);
        }
        internal static double Health(Pawn p)
        {
            if(p?.health?.hediffSet==null)return 0d;
            double sum=0d;foreach(var part in p.health.hediffSet.GetNotMissingParts())
            {double hp=p.health.hediffSet.GetPartHealth(part);if(!Finite(hp)||hp<0d)return 0d;sum+=hp;}
            return Finite(sum)?sum:0d;
        }
        internal static bool Standing(Pawn p)=>FireboltHitDescriptor.Living(p)&&!p.Downed&&!p.IsPrisoner&&!p.IsSlave
            &&p.GetPosture()==PawnPosture.Standing&&p.Faction!=null&&p.guest?.HostFaction==null;
    }
    internal sealed class FireMageCombatWave:IExposable
    {
        internal long Sequence;internal string Episode,Source;
        internal int Tick;internal double Points;internal Faction Faction;bool invalid;
        internal bool Valid=>!invalid&&Sequence>0&&ProgressionLedger.Key(Episode)&&(Source=="OnOffCycle.RaidEnemy.ImmediateAttack.EdgeWalkIn.v1"||Source=="RandomMain.RaidEnemy.ImmediateAttack.EdgeWalkIn.v1"||Source=="OnOffCycle.FireMageRaid.tribal50.l1.v1"||Source=="RandomMain.FireMageRaid.tribal50.l1.v1")&&Tick>=0&&FireMageCombatWire.Finite(Points)&&Points>0d;
        public void ExposeData()
        {
            ReforgeScalar.Flag(ref invalid,"invalid");ReforgeScalar.Look(ref Sequence,"sequence",0L,ref invalid);
            ReforgeScalar.Look(ref Tick,"tick",-1,ref invalid);ReforgeScalar.Text(ref Episode,"episode",false,ref invalid);ReforgeScalar.Text(ref Source,"source",false,ref invalid);
            FireMageCombatWire.Number(ref Points,"originalPoints",ref invalid);Scribe_References.Look(ref Faction,"faction");
        }
    }
    internal sealed class FireMageCombatMember:IExposable
    {
        internal Pawn Pawn;internal string Id,Episode;internal Faction OriginalFaction;internal long Wave;
        internal double Remaining,Initial;internal int Tainted;bool invalid;
        internal bool Valid=>!invalid&&ProgressionLedger.Key(Id)&&ProgressionLedger.Key(Episode)&&Wave>0&&(Tainted==0||Tainted==1)
            &&FireMageCombatWire.Finite(Initial)&&Initial>0d&&FireMageCombatWire.Finite(Remaining)&&Remaining>=0d&&Remaining<=Initial;
        internal bool Current(Map map)
        {
            if(!Valid||Tainted!=0||Pawn==null||Pawn.GetUniqueLoadID()!=Id)return false;
            if(Pawn.Faction!=OriginalFaction||Pawn.IsPrisoner||Pawn.IsSlave||Pawn.guest?.HostFaction!=null){Tainted=1;return false;}
            return FireMageCombatWire.Standing(Pawn)&&Pawn.Map==map&&OriginalFaction!=null&&OriginalFaction.HostileTo(Faction.OfPlayer);
        }
        public void ExposeData()
        {
            ReforgeScalar.Flag(ref invalid,"invalid");ReforgeScalar.Text(ref Id,"id",false,ref invalid);ReforgeScalar.Text(ref Episode,"episode",false,ref invalid);
            ReforgeScalar.Look(ref Wave,"wave",0L,ref invalid);ReforgeScalar.Look(ref Tainted,"tainted",-1,ref invalid);
            FireMageCombatWire.Number(ref Remaining,"remaining",ref invalid);FireMageCombatWire.Number(ref Initial,"initial",ref invalid);
            Scribe_References.Look(ref Pawn,"pawn");Scribe_References.Look(ref OriginalFaction,"originalFaction");
        }
    }
    // Real supported incident roster provenance; hostility never creates this state.
    public sealed class FireMageCombatMap:MapComponent
    {
        const int MaxWaves=2048,MaxMembers=65536;
        int schema=1,mapId,lastClosureTick=-1;long nextWave=1,retiredThrough;bool committed,invalid,enabled,referencesReady=true,checkedState,validState;
        List<FireMageCombatWave> waves=new List<FireMageCombatWave>();List<FireMageCombatMember> members=new List<FireMageCombatMember>();
        readonly Dictionary<string,int> inFlight=new Dictionary<string,int>();
        static readonly ConditionalWeakTable<Pawn,FireMageCombatMember> observed=new ConditionalWeakTable<Pawn,FireMageCombatMember>();
        public FireMageCombatMap(Map map):base(map){mapId=map.uniqueID;}
        internal bool Ready=>enabled&&referencesReady&&Valid;
        bool Valid
        {
            get
            {
                if(invalid||schema!=1||mapId!=map.uniqueID||mapId<=0||nextWave<=0||retiredThrough<0||retiredThrough>=nextWave)return false;
                if(!checkedState)
                {
                    validState=waves!=null&&members!=null&&waves.Count<=MaxWaves&&members.Count<=MaxMembers
                        &&waves.All(w=>w!=null&&w.Valid&&w.Sequence>retiredThrough&&w.Sequence<nextWave)&&waves.Select(w=>w.Sequence).Distinct().Count()==waves.Count
                        &&members.All(m=>m!=null&&m.Valid&&waves.Any(w=>w.Sequence==m.Wave&&w.Episode==m.Episode))&&members.Select(m=>m.Id).Distinct().Count()==members.Count;
                    checkedState=true;
                }
                return validState;
            }
        }
        internal static bool Enable(Map map)
        {var s=map?.GetComponent<FireMageCombatMap>();if(s==null)return false;if(!s.committed&&!s.invalid&&s.waves.Count==0&&s.members.Count==0)s.mapId=map.uniqueID;if(!s.Valid)return false;s.enabled=true;return true;}
        internal static void Disable(Map map){var s=map?.GetComponent<FireMageCombatMap>();if(s!=null)s.enabled=false;}
        internal int MapId=>mapId;
        internal FireMageCombatMember Find(Pawn p)=>Ready&&p!=null?members.Find(m=>m.Pawn==p&&m.Id==p.GetUniqueLoadID()):null;
        internal string[] ActiveEpisodes {get{CloseInactive();return referencesReady&&Valid?waves.Select(w=>w.Episode).Distinct().ToArray():null;}}
        internal void EnterResult(string episode){inFlight.TryGetValue(episode,out int n);inFlight[episode]=n+1;}
        internal void ExitResult(string episode){if(inFlight.TryGetValue(episode,out int n)){if(n<=1)inFlight.Remove(episode);else inFlight[episode]=n-1;}lastClosureTick=-1;CloseInactive();}
        internal void CloseInactive()
        {
            if(!referencesReady||!Valid)return;
            int now=FireboltHitDescriptor.Now;if(lastClosureTick==now)return;lastClosureTick=now;
            var active=new HashSet<string>(members.Where(m=>m.Current(map)).Select(m=>m.Episode));
            var closed=waves.Select(w=>w.Episode).Distinct().Where(e=>!inFlight.ContainsKey(e)&&!active.Contains(e)).ToArray();
            if(closed.Length==0)return;
            foreach(var m in members.Where(m=>closed.Contains(m.Episode)))if(m.Pawn!=null)observed.Remove(m.Pawn);
            waves.RemoveAll(w=>closed.Contains(w.Episode));members.RemoveAll(m=>closed.Contains(m.Episode));
            retiredThrough=waves.Count==0?nextWave-1:waves.Min(w=>w.Sequence)-1;
            checkedState=false;
        }
        internal void Register(int now,double originalPoints,Faction faction,IEnumerable<Pawn> actualFreshRoster,string source)
        {
            lastClosureTick=-1;CloseInactive();
            if(!Ready||now<0||nextWave==long.MaxValue||waves.Count>=MaxWaves||!FireMageCombatWire.Finite(originalPoints)||originalPoints<=0d||faction==null)return;
            var candidates=actualFreshRoster.Distinct().Where(p=>p!=null&&p.thingIDNumber>0&&p.Map==map&&p.Faction==faction
                &&p.RaceProps?.Humanlike==true&&p.ageTracker?.AgeBiologicalYears>=13&&FireMageCombatWire.Standing(p)
                &&faction.HostileTo(Faction.OfPlayer)&&!members.Any(m=>m.Id==p.GetUniqueLoadID()))
                .Select(p=>new{Pawn=p,Health=FireMageCombatWire.Health(p)}).Where(p=>p.Health>0d).ToArray();
            if(candidates.Length==0||members.Count+candidates.Length>MaxMembers)return;
            // Merge with an actual still-standing original roster, never a guessed CurLord/hostility episode.
            var previous=waves.Where(w=>now>=w.Tick&&now-w.Tick<=18000&&members.Any(m=>m.Episode==w.Episode&&m.Current(map)))
                .OrderByDescending(w=>w.Tick).ThenBy(w=>w.Sequence).FirstOrDefault();
            long sequence=nextWave++;string episode=previous?.Episode??("fm-raid:"+mapId+":"+sequence);
            waves.Add(new FireMageCombatWave{Sequence=sequence,Episode=episode,Tick=now,Points=originalPoints,Faction=faction,Source=source});committed=true;
            foreach(var c in candidates)
            {var m=new FireMageCombatMember{Pawn=c.Pawn,Id=c.Pawn.GetUniqueLoadID(),Episode=episode,Wave=sequence,OriginalFaction=faction,Initial=c.Health,Remaining=c.Health};members.Add(m);observed.Remove(c.Pawn);observed.Add(c.Pawn,m);}
            checkedState=false;
        }
        internal static void Custody(Pawn p){if(p!=null&&observed.TryGetValue(p,out var m))m.Tainted=1;}
        internal static void FactionChanged(Pawn p){if(p!=null&&observed.TryGetValue(p,out var m)&&p.Faction!=m.OriginalFaction)m.Tainted=1;}
        internal string Diagnostic=>invalid?"InvalidCombatProvenance":!enabled?"CombatProvenanceNotEnabled":waves.Count>=MaxWaves||members.Count>=MaxMembers?"CombatProvenanceCapacityReached":"None";
        public override void ExposeData()
        {
            if(Scribe.mode==LoadSaveMode.LoadingVars)
            {
                enabled=false;referencesReady=false;checkedState=false;lastClosureTick=-1;inFlight.Clear();var root=Scribe.loader.curXmlParent;
                if(root.SelectNodes("committed").Count==0&&root.SelectNodes("schema").Count==0){committed=false;waves=new List<FireMageCombatWave>();members=new List<FireMageCombatMember>();return;}
                try{if(FireboltHitDescriptor.Text(root,"committed")!="True")invalid=true;}catch(FormatException){invalid=true;}committed=true;
            }
            if(Scribe.mode==LoadSaveMode.Saving&&!committed)return;
            Scribe_Values.Look(ref committed,"committed",false,true);ReforgeScalar.Flag(ref invalid,"invalid");
            ReforgeScalar.Look(ref schema,"schema",0,ref invalid);ReforgeScalar.Look(ref mapId,"mapId",-1,ref invalid);ReforgeScalar.Look(ref nextWave,"nextWave",0L,ref invalid);ReforgeScalar.Look(ref retiredThrough,"retiredThrough",-1L,ref invalid);
            ReforgeScalar.Collection(ref waves,"waves",LookMode.Deep,ref invalid);ReforgeScalar.Collection(ref members,"members",LookMode.Deep,ref invalid);
            if(Scribe.mode==LoadSaveMode.PostLoadInit)
            {
                if(!committed&&!invalid&&waves.Count==0&&members.Count==0)mapId=map.uniqueID;
                referencesReady=true;if(!Valid||waves.Any(w=>w.Tick>FireboltHitDescriptor.Now)){invalid=true;return;}
                foreach(var m in members)if(m.Pawn!=null){if(m.Id!=m.Pawn.GetUniqueLoadID()){invalid=true;continue;}observed.Remove(m.Pawn);observed.Add(m.Pawn,m);m.Current(map);}
            }
        }
    }
}
#endif
