#if RW17
using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml;
using Verse;
namespace TorannMagic.Reforge
{
    public sealed class Explosion_Fireclaw:Explosion
    {
        private FireclawController controller;
        private string castId,childId;
        private IntVec3 center;
        private int schema=1,invalid,interrupted,ordinal=-1,birthTick=-1,started,lastTick=-1;
        private bool ready=true,starting,ticking,completed,cleanupAttempted,wireReadable=true;
        private List<string> loadedNativeClaims;
        internal FireclawController Descriptor=>controller;
        internal int Ordinal=>ordinal;
        internal bool Started=>started==1;
        internal bool Terminal=>completed||Destroyed;
        internal bool NativeTickActive=>ticking&&!starting&&!completed&&lastTick==FireboltHitDescriptor.Now&&lastTick>birthTick;
        internal bool LoadedReferenceMatches(FireclawController owner,FireclawChildRecord record)
            =>schema==1&&invalid==0&&interrupted==0&&started==1&&controller==owner&&castId==owner.CastId
                &&childId==GetUniqueLoadID()&&childId==record.ChildId&&center==record.Cell&&ordinal==record.Ordinal&&birthTick==record.BirthTick
                &&(loadedNativeClaims==null||loadedNativeClaims.All(owner.HasClaim));
        internal void Stamp(FireclawController owner,FireclawChildRecord record)
        {
            if(controller!=null)throw new InvalidOperationException("Fireclaw child already owned");
            controller=owner;castId=owner.CastId;childId=record.ChildId;center=record.Cell;ordinal=record.Ordinal;birthTick=record.BirthTick;
            radius=.4f;damAmount=owner.Nominal;armorPenetration=0f;damageFalloff=true;chanceToStartFire=.1f;propagationSpeed=1f;
            damType=DefDatabase<DamageDef>.GetNamedSilentFail("TM_ReforgeFireclawDamage");instigator=owner.Caster;
            projectile=DefDatabase<ThingDef>.GetNamedSilentFail("TM_ReforgeFireclawProjectile");
        }
        internal bool RecordMatches(FireclawController owner,FireclawChildRecord record,bool requireStarted)
            =>schema==1&&invalid==0&&interrupted==0&&controller==owner&&castId==owner.CastId&&childId==GetUniqueLoadID()&&childId==record.ChildId
            &&ordinal==record.Ordinal&&birthTick==record.BirthTick&&center==record.Cell&&center==Position
            &&birthTick>=0&&birthTick<=FireboltHitDescriptor.Now&&lastTick>= -1&&lastTick<=FireboltHitDescriptor.Now
            &&(started==0||started==1)&&(!requireStarted||started==1)&&Spawned&&!Destroyed&&Map==owner.Map
            &&def==DefDatabase<ThingDef>.GetNamedSilentFail("TM_ReforgeFireclawExplosion")&&def.thingClass==typeof(Explosion_Fireclaw)
            &&damType==DefDatabase<DamageDef>.GetNamedSilentFail("TM_ReforgeFireclawDamage")&&damType!=null
            &&damType.workerClass==typeof(DamageWorker_Fireclaw)&&damType.isExplosive
            &&radius==.4f&&damAmount==owner.Nominal&&armorPenetration==0f&&damageFalloff&&chanceToStartFire==.1f
            &&propagationSpeed==1f&&instigator==owner.Caster&&weapon==null&&intendedTarget==null
            &&projectile==DefDatabase<ThingDef>.GetNamedSilentFail("TM_ReforgeFireclawProjectile")
            &&!applyDamageToExplosionCellsNeighbors&&!affectedAngle.HasValue&&!needLOSToCell1.HasValue&&!needLOSToCell2.HasValue
            &&excludeRadius==0f&&overrideCells==null&&flammabilityChanceCurve==null
            &&preExplosionSpawnThingDef==null&&preExplosionSpawnChance==0f&&preExplosionSpawnThingCount==1
            &&postExplosionSpawnThingDef==null&&postExplosionSpawnThingDefWater==null&&postExplosionSpawnChance==0f&&postExplosionSpawnThingCount==1
            &&!postExplosionGasType.HasValue&&postExplosionGasAmount==255&&!postExplosionGasRadiusOverride.HasValue
            &&preExplosionSpawnSingleThingDef==null&&postExplosionSpawnSingleThingDef==null;
        internal bool Valid(bool requireStarted=true)
        {
            bool valid=ready&&invalid==0&&controller!=null&&controller.HasChild(this,requireStarted);
            if(!valid){invalid=1;controller?.Revoke();}return valid;
        }
        internal void Fault(){invalid=1;controller?.Revoke();}
        internal void CleanupRevoked()
        {
            invalid=1;if(starting||ticking||cleanupAttempted||Destroyed)return;
            cleanupAttempted=true;try{Destroy();}catch{}
        }
        public override void StartExplosion(SoundDef sound,List<Thing> ignoredThings)
        {
            if(starting||ticking||started!=0)return;
            if(ignoredThings!=null||!Valid(false))return;
            started=1;starting=true;controller.Enter();
            try{base.StartExplosion(sound,null);if(!Valid())Fault();}
            catch{Fault();throw;}
            finally{starting=false;controller.Exit();}
        }
        protected override void Tick()
        {
            if(Destroyed||completed||starting||ticking||controller?.Dispatching==true)return;
            if(!Valid()){CleanupRevoked();return;}
            int now=FireboltHitDescriptor.Now;if(now<=birthTick||now==lastTick)return;
            lastTick=now;ticking=true;controller.Enter();
            try{base.Tick();}
            catch{Fault();throw;}
            finally{ticking=false;controller.Exit();}
            if(!Destroyed&&!completed&&!Valid())CleanupRevoked();
        }
        protected override void ExplosionEnded()
        {
            completed=true;controller.ChildTerminal(this);base.ExplosionEnded();
        }
        public override void Destroy(DestroyMode mode=DestroyMode.Vanish)
        {
            if(!completed){Fault();if(starting||ticking||controller?.Dispatching==true)return;}
            base.Destroy(mode);
        }
        public override void DeSpawn(DestroyMode mode=DestroyMode.Vanish)
        {
            if(!completed){Fault();if(starting||ticking||controller?.Dispatching==true)return;}
            base.DeSpawn(mode);
        }
        public override void ExposeData()
        {
            base.ExposeData();const string node="TM_ReforgeFireclawChild";
            if(Scribe.mode==LoadSaveMode.LoadingVars)
            {
                ready=false;controller=null;wireReadable=false;starting=ticking=completed=cleanupAttempted=false;
                try
                {
                    var n=FireclawWire.One(Scribe.loader.curXmlParent,node);
                    FireclawWire.Shape(n,"schema","invalid","interrupted","controller","castId","childId","center","ordinal","birthTick","started","lastTick");
                    foreach(string name in new[]{"schema","invalid","interrupted","ordinal","birthTick","started","lastTick"})FireboltHitDescriptor.Integer(n,name);
                    foreach(string name in new[]{"controller","castId","childId","center"})FireboltHitDescriptor.Text(n,name);
                    FireclawWire.Cell(FireboltHitDescriptor.Text(n,"center"));
                    if(FireboltHitDescriptor.Integer(Scribe.loader.curXmlParent,"startTick")!=FireboltHitDescriptor.Integer(n,"birthTick"))throw new FormatException();
                    var pending=FireclawWire.One(Scribe.loader.curXmlParent,"cellsToAffect");
                    if(pending.ChildNodes.Count>1)throw new FormatException();
                    foreach(System.Xml.XmlNode li in pending.ChildNodes)if(li.Name!="li"||li.InnerText!=FireboltHitDescriptor.Text(n,"center"))throw new FormatException();
                    var ignores=Scribe.loader.curXmlParent.SelectNodes("ignoredThings");
                    if(ignores.Count!=1||ignores[0].Attributes?["IsNull"]?.Value!="True"||ignores[0].ChildNodes.Count!=0)throw new FormatException();
                    if(FireclawWire.One(Scribe.loader.curXmlParent,"addedCellsAffectedOnlyByDamage").ChildNodes.Count!=0)throw new FormatException();
                    loadedNativeClaims=new List<string>();var native=FireclawWire.One(Scribe.loader.curXmlParent,"damagedThings");
                    if(native.ChildNodes.Count>38)throw new FormatException();
                    foreach(XmlNode li in native.ChildNodes)
                    {
                        if(li.Name!="li"||li.Attributes?["IsNull"]!=null||li.ChildNodes.Count!=1||li.FirstChild.NodeType!=XmlNodeType.Text)throw new FormatException();
                        if(li.InnerText=="null")continue;
                        if(!FireclawWire.Id(li.InnerText)||loadedNativeClaims.Contains(li.InnerText))throw new FormatException();
                        loadedNativeClaims.Add(li.InnerText);
                    }
                    wireReadable=true;
                }
                catch(FormatException){invalid=1;return;}
            }
            if(!wireReadable&&(Scribe.mode==LoadSaveMode.ResolvingCrossRefs||Scribe.mode==LoadSaveMode.PostLoadInit))return;
            if(Scribe.EnterNode(node))
            {
                Scribe_Values.Look(ref schema,"schema",0,true);Scribe_Values.Look(ref invalid,"invalid",0,true);
                int marker=starting||ticking||controller?.Dispatching==true?1:interrupted;
                Scribe_Values.Look(ref marker,"interrupted",0,true);if(Scribe.mode==LoadSaveMode.LoadingVars)interrupted=marker;
                Scribe_References.Look(ref controller,"controller");Scribe_Values.Look(ref castId,"castId",null,true);Scribe_Values.Look(ref childId,"childId",null,true);
                Scribe_Values.Look(ref center,"center",IntVec3.Invalid,true);Scribe_Values.Look(ref ordinal,"ordinal",-1,true);Scribe_Values.Look(ref birthTick,"birthTick",-1,true);
                Scribe_Values.Look(ref started,"started",0,true);Scribe_Values.Look(ref lastTick,"lastTick",-1,true);Scribe.ExitNode();
            }
            // Cross-references are resolved before PostLoadInit; the other Thing need
            // not have completed PostLoadInit yet. First runtime entry validates both.
            if(Scribe.mode==LoadSaveMode.PostLoadInit)
            {
                ready=true;
                if(schema!=1||interrupted!=0||started!=1||controller==null||!FireclawWire.Id(childId)||childId!=GetUniqueLoadID())Fault();
            }
        }
    }
}
#endif
