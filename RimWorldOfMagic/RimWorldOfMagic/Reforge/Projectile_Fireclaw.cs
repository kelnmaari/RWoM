#if RW17
using System;
using System.Collections.Generic;
using HarmonyLib;
using Verse;
namespace TorannMagic.Reforge
{
    internal static class FireclawLaunchAuthority
    {
        internal static bool TryStamp(Projectile_Fireclaw projectile,Pawn caster,CareerRegistry registry,string processMode,IEnumerable<CareerSelector> selectors)
        {
            if(projectile==null||!FireboltHitDescriptor.Living(caster)||caster.Downed||caster.thingIDNumber<=0
                ||projectile.thingIDNumber<=0||!projectile.NativeLaunchMatches(caster,out var source))return false;
            var archive=PawnCareerRepository.TryGet(caster);if(FireMageGameplay.IsProductionBinding(archive))return false;var decision=CareerAuthority.Resolve(archive,registry,processMode,selectors);
            var family=archive?.Ledger?.GetFamily("InnerFire");
            if(decision.Owner!=CareerOwner.Reforge||decision.Reason!=CareerAuthorityReason.Ready||decision.FamilyId!="InnerFire"
                ||archive.OriginalPawnId!=caster.GetUniqueLoadID()||family?.Build==null||!family.HasCoreAccess("Core2")||family.Build.Rank("Core2")!=3)return false;
            return projectile.TryStamp(FireclawBinding.Create(projectile,caster,archive.Binding,family.Build.Rank("Passive2"),source));
        }
    }
    public sealed class Projectile_Fireclaw:Projectile
    {
        private FireclawBinding binding;
        private int consumed,invalid,interrupted;
        private bool impacting,ready=true,paidDispatch,paidLaunched;
        private static readonly AccessTools.FieldRef<Projectile,ProjectileHitFlags> RequestedFlags=AccessTools.FieldRefAccess<Projectile,ProjectileHitFlags>("desiredHitFlags");
        public override int DamageAmount=>Owned?binding.Nominal:0;
        internal bool ExactDef()=>def==DefDatabase<ThingDef>.GetNamedSilentFail("TM_ReforgeFireclawProjectile")&&def.thingClass==typeof(Projectile_Fireclaw)
            &&def.projectile!=null&&def.projectile.speed==200f&&def.projectile.flyOverhead&&!def.projectile.alwaysFreeIntercept
            &&def.projectile.explosionRadius==0f&&def.projectile.damageDef==DefDatabase<DamageDef>.GetNamedSilentFail("TM_ReforgeFireclawDamage");
        internal bool NativeLaunchMatches(Pawn caster,out IntVec3 source)
        {
            source=IntVec3.Invalid;
            if(!Spawned||Destroyed||Map!=caster.Map||launcher!=caster||equipment!=null||equipmentDef!=null||preventFriendlyFire||landed
                ||lifetime<=0||lifetime!=ticksToImpact||damageDefOverride!=null||extraDamages==null||extraDamages.Count!=0||!ExactDef()
                ||float.IsNaN(origin.x)||float.IsInfinity(origin.x)||float.IsNaN(origin.y)||float.IsInfinity(origin.y)
                ||float.IsNaN(origin.z)||float.IsInfinity(origin.z)||origin.x<0||origin.z<0||origin.x>=Map.Size.x||origin.z>=Map.Size.z)return false;
            source=new IntVec3(origin);return source.InBounds(Map)&&source.y==0;
        }
        internal bool NativeLaunchMatches(Pawn caster,IntVec3 source,LocalTargetInfo target)
            =>NativeLaunchMatches(caster,out var actualSource)&&actualSource==source&&origin==source.ToVector3Shifted()&&targetCoverDef==null
                &&usedTarget.HasThing==target.HasThing&&intendedTarget.HasThing==target.HasThing
                &&(target.HasThing?usedTarget.Thing==target.Thing&&intendedTarget.Thing==target.Thing:usedTarget.Cell==target.Cell&&intendedTarget.Cell==target.Cell)
                &&Math.Abs(destination.x-target.Cell.ToVector3Shifted().x)<=.3001f&&Math.Abs(destination.z-target.Cell.ToVector3Shifted().z)<=.3001f&&destination.y==0f
                &&RequestedFlags(this)==(ProjectileHitFlags.IntendedTarget|ProjectileHitFlags.NonTargetPawns|ProjectileHitFlags.NonTargetWorld)
                &&HitFlags==ProjectileHitFlags.None;
        private bool Owned=>ready&&invalid==0&&interrupted==0&&consumed==0&&binding!=null&&binding.Paid==paidDispatch&&(!paidDispatch||paidLaunched)&&binding.CarrierMatches(this);
        internal bool TryStamp(FireclawBinding value)
        {
            if(paidDispatch||!ready||interrupted!=0||binding!=null||invalid!=0||consumed!=0||value==null||value.Paid||!value.CarrierMatches(this))return false;
            binding=value;return true;
        }
        internal void BeginPaidDispatch()
        {
            if(!ready||binding!=null||paidDispatch||paidLaunched||impacting||consumed!=0||invalid!=0||interrupted!=0)throw new InvalidOperationException("Carrier already owned");
            paidDispatch=true;
        }
        internal bool TryStampPaid(PaidFireballCast.FireclawLaunchPlan plan)
        {
            if(!ready||!paidDispatch||paidLaunched||impacting||consumed!=0||invalid!=0||interrupted!=0||binding!=null||plan==null||!plan.Matches(this,true))return false;
            var value=plan.CreateBinding(this);
            if(value==null||!value.PaidMatches(plan)||!value.CarrierMatches(this))return false;
            binding=value;return true;
        }
        internal bool PaidSnapshotMatches(PaidFireballCast.FireclawLaunchPlan plan)
            =>ready&&paidDispatch&&!paidLaunched&&!impacting&&consumed==0&&invalid==0&&interrupted==0&&binding!=null
                &&binding.PaidMatches(plan)&&binding.CarrierMatches(this)&&plan.Matches(this,true);
        internal void FinishPaidLaunch(){paidLaunched=true;}
        internal void RevokeOwned(){invalid=consumed=1;}
        protected override void Impact(Thing hitThing,bool blockedByShield=false)
        {
            if(Destroyed||impacting)return;
            impacting=true;
            try
            {
                bool eligible=Owned&&!blockedByShield;consumed=1;
                var map=Map;var cell=Position;int now=FireboltHitDescriptor.Now;
                base.Impact(hitThing,blockedByShield);
                if(eligible&&binding.OwnerMatches(map)&&now==FireboltHitDescriptor.Now&&cell.InBounds(map))
                    FireclawController.Emit(binding,map,cell);
            }
            catch{invalid=1;throw;}
            finally{impacting=false;}
        }
        public override void ExposeData()
        {
            base.ExposeData();
            const string node="TM_ReforgeFireclawCarrier";
            if(Scribe.mode==LoadSaveMode.LoadingVars)
            {
                binding=null;ready=false;paidDispatch=paidLaunched=false;
                try
                {
                    var n=FireclawWire.One(Scribe.loader.curXmlParent,node);
                    paidDispatch=n.SelectNodes("paid").Count!=0||n.SelectNodes("paidLaunched").Count!=0;
                    if(paidDispatch)
                    {
                        FireclawWire.Shape(n,"consumed","invalid","interrupted","binding","paid","paidLaunched");
                        if(FireboltHitDescriptor.Integer(n,"paid")!=1||FireboltHitDescriptor.Integer(n,"paidLaunched")!=1)throw new FormatException();
                        paidLaunched=true;
                    }
                    else FireclawWire.Shape(n,"consumed","invalid","interrupted","binding");
                    consumed=FireboltHitDescriptor.Integer(n,"consumed");invalid=FireboltHitDescriptor.Integer(n,"invalid");interrupted=FireboltHitDescriptor.Integer(n,"interrupted");
                    var savedBinding=FireclawWire.One(n,"binding");FireclawBinding.Validate(savedBinding);
                    if((FireboltHitDescriptor.Integer(savedBinding,"schema")==2)!=paidDispatch)throw new FormatException();
                }
                catch(FormatException){invalid=1;return;}
            }
            if(Scribe.EnterNode(node))
            {
                Scribe_Values.Look(ref consumed,"consumed",0,true);Scribe_Values.Look(ref invalid,"invalid",0,true);
                int marker=impacting||(paidDispatch&&!paidLaunched)?1:interrupted;Scribe_Values.Look(ref marker,"interrupted",0,true);if(Scribe.mode==LoadSaveMode.LoadingVars)interrupted=marker;
                Scribe_Deep.Look(ref binding,"binding");
                if(Scribe.mode==LoadSaveMode.Saving&&paidDispatch)
                {
                    int paid=1,final=paidLaunched?1:0;Scribe_Values.Look(ref paid,"paid",0,true);Scribe_Values.Look(ref final,"paidLaunched",0,true);
                }
                Scribe.ExitNode();
            }
            if(Scribe.mode==LoadSaveMode.PostLoadInit)
            {
                // Native Thing.LoadingVars deliberately clears its map index.
                // World ownership is checked after normal map spawning, at entry.
                ready=true;if((consumed!=0&&consumed!=1)||interrupted!=0||binding==null||binding.Paid!=paidDispatch||(paidDispatch&&!paidLaunched))invalid=1;
            }
        }
    }
}
#endif
