#if RW17
using System;
using System.Linq;
using System.Runtime.CompilerServices;
using RimWorld;
using Verse;
namespace TorannMagic.Reforge
{
    internal static class FireMageCombat
    {
        internal sealed class Binding
        {
            internal Pawn Pawn;internal PawnCareerArchive Archive;internal FireMageCombatState State;
            internal CareerRegistry Registry;internal string Mode;internal CareerSelector[] Selectors;internal Func<Pawn,bool> AssessmentActive;
            internal bool Ready
            {
                get
                {
                    if(Archive==null||PawnCareerRepository.TryGet(Pawn)!=Archive||!ReferenceEquals(Archive.CombatContribution,State)||!Archive.IsValid
                        ||!State.Matches(Archive)||!State.NotFuture(FireboltHitDescriptor.Now))return false;
                    var owner=CareerAuthority.Resolve(Archive,Registry,Mode,Selectors);
                    return owner.Owner==CareerOwner.Reforge&&owner.Reason==CareerAuthorityReason.Ready&&owner.FamilyId=="InnerFire"&&Archive.Ledger.ActiveFamilyId=="InnerFire";
                }
            }
            internal bool Excluded(Pawn p){try{return AssessmentActive==null||AssessmentActive(p);}catch{return true;}}
        }
        static readonly ConditionalWeakTable<Pawn,Binding> bindings=new ConditionalWeakTable<Pawn,Binding>();
        internal static bool Bind(Pawn p,FireMageCombatState state,CareerRegistry registry,string mode,CareerSelector[] selectors,Func<Pawn,bool> assessmentActive)
        {
            if(p==null||state==null||assessmentActive==null||bindings.TryGetValue(p,out _))return false;
            var b=new Binding{Pawn=p,Archive=PawnCareerRepository.TryGet(p),State=state,Registry=registry,Mode=mode,Selectors=selectors?.ToArray(),AssessmentActive=assessmentActive};
            if(!b.Ready||!state.Claim(b.Archive))return false;state.RetireClosed();bindings.Add(p,b);return true;
        }
        internal static void Unbind(Pawn p){if(p!=null)bindings.Remove(p);}
        internal sealed class Result:IDisposable
        {
            readonly Binding binding;readonly FireMageCombatMap map;readonly FireMageCombatMember member;readonly int tick;
            readonly double available;readonly string packet;bool used;
            internal Result(Binding b,FireMageCombatMap map,FireMageCombatMember m,int tick,double available,string packet)
            {binding=b;this.map=map;member=m;this.tick=tick;this.available=available;this.packet=packet;map.EnterResult(m.Episode);}
            internal long Complete(Verse.DamageWorker.DamageResult nativeResult)
            {
                if(used)return 0L;
                try {
                if(nativeResult==null||!binding.Ready||FireMageNpc.EnemyOnly(binding.Pawn)||FireboltHitDescriptor.Now!=tick||!map.Ready||member.Tainted!=0
                    ||binding.Excluded(binding.Pawn)||binding.Excluded(member.Pawn))return 0L;
                if(member.Pawn.Faction!=member.OriginalFaction||member.Pawn.IsPrisoner||member.Pawn.IsSlave||member.Pawn.guest?.HostFaction!=null){member.Tainted=1;return 0L;}
                double amount=nativeResult.totalDamageDealt;if(!FireMageCombatWire.Finite(amount)||amount<=0d)return 0L;
                // Eligibility is pre-hit: legitimate lethal/downing hits remain eligible after the native result.
                amount=Math.Min(amount,Math.Min(available,member.Remaining));if(amount<=0d)return 0L;
                member.Remaining-=amount;
                int beforeLevel=binding.Archive.Ledger.GetFamily("InnerFire").Level;
                long credited=binding.State.Credit(binding.Archive.Ledger,packet,member.Episode,tick,amount);
                FireMageGameplay.ProgressChanged(binding.Pawn,beforeLevel);
                return credited;
                } finally {Dispose();}
            }
            public void Dispose(){if(used)return;used=true;map.ExitResult(member.Episode);}
        }
        internal static Result Capture(Pawn caster,Pawn victim,string kind,string sourceId,int ordinal)
        {
            if(caster==null||victim==null||!bindings.TryGetValue(caster,out var b)||!b.Ready||ordinal<0||ordinal>2
                ||!new[]{"Firebolt","Fireball","Fireclaw","Writ","Crown"}.Contains(kind)||kind!="Crown"&&ordinal!=0
                ||!ProgressionLedger.Key(sourceId)||sourceId.Any(char.IsWhiteSpace)||victim.thingIDNumber<=0)return null;
            string packet="fm:"+kind+":"+sourceId+":"+ordinal+":"+victim.GetUniqueLoadID();
            if(FireMageNpc.EnemyOnly(caster)||b.Excluded(caster)||b.Excluded(victim)||!FireMageCombatWire.Standing(caster)||!caster.IsColonist
                ||!FireMageCombatWire.Standing(victim)||victim.Map!=caster.Map||!victim.HostileTo(caster))return null;
            var map=caster.Map.GetComponent<FireMageCombatMap>();map?.CloseInactive();var member=map?.Find(victim);
            if(member==null||member.Remaining<=0d||!member.Current(caster.Map))return null;
            double available=FireMageCombatWire.Health(victim);if(available<=0d)return null;
            if(!b.State.ClaimPacket(packet,member.Episode,map.MapId))return null; // Durable active-episode claim before native damage callbacks.
            return new Result(b,map,member,FireboltHitDescriptor.Now,available,packet);
        }
    }
}
#endif
