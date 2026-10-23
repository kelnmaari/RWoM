#if RW17
using System;
using System.Collections.Generic;
using System.Linq;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml;
using Verse;
namespace TorannMagic.Reforge
{
    internal static class FireclawWire
    {
        internal static XmlNode One(XmlNode n,string name)
        {
            var nodes=n.SelectNodes(name);
            if(nodes.Count!=1||nodes[0].Attributes?["IsNull"]!=null)throw new FormatException();
            return nodes[0];
        }
        internal static void Shape(XmlNode n,params string[] names)
        {
            if(n==null||n.Attributes?["IsNull"]!=null||n.ChildNodes.Count!=names.Length)throw new FormatException();
            foreach(string name in names)One(n,name);
        }
        internal static bool Id(string id)=>ProgressionLedger.Key(id)&&id.StartsWith("Thing_",StringComparison.Ordinal)
            &&id.Length>7&&id[id.Length-1]>='0'&&id[id.Length-1]<='9'&&!id.Any(char.IsWhiteSpace);
        internal static void Cell(string text)
        {
            var m=Regex.Match(text??"",@"^\((-?[0-9]+), 0, (-?[0-9]+)\)$");
            if(!m.Success||!int.TryParse(m.Groups[1].Value,NumberStyles.AllowLeadingSign,CultureInfo.InvariantCulture,out int x)
                ||!int.TryParse(m.Groups[2].Value,NumberStyles.AllowLeadingSign,CultureInfo.InvariantCulture,out int z)
                ||new IntVec3(x,0,z).ToString()!=text)throw new FormatException();
        }
        internal static void Values(XmlNode n,string name,int max,bool ids=false)
        {
            var list=One(n,name);if(list.ChildNodes.Count>max)throw new FormatException();
            var seen=new HashSet<string>();
            foreach(XmlNode li in list.ChildNodes)
            {
                if(li.Name!="li"||li.Attributes?["IsNull"]!=null||li.ChildNodes.Count!=1||li.FirstChild.NodeType!=XmlNodeType.Text
                    ||!seen.Add(li.InnerText)||(ids&&!Id(li.InnerText)))throw new FormatException();
                if(!ids)Cell(li.InnerText);
            }
        }
    }
    // Effect-local immutable ownership; accepted rank and release origin never refresh.
    internal sealed class FireclawBinding:IExposable
    {
        internal Pawn Caster;
        internal IntVec3 Source;
        internal int LaunchTick,Passive;
        private int schema=1,core=3,invalid,mapId;
        private long paidSequence,preparationGeneration;
        private float equipmentFactor=1f;
        internal bool Paid=>schema==2||schema==3;
        internal int Nominal=>FireMageEquipment.NativeDamage(56f*equipmentFactor);
        private string casterId,lineageId,registrationId,familyId,providerId,providerVersion,carrierId;
        private bool ready=true;
        internal FireclawBinding(){}
        internal static FireclawBinding Create(Projectile_Fireclaw carrier,Pawn pawn,CareerProviderBinding binding,int passive,IntVec3 source)
            =>new FireclawBinding{Caster=pawn,Source=source,LaunchTick=FireboltHitDescriptor.Now,Passive=passive,mapId=pawn.Map.uniqueID,
                casterId=pawn.GetUniqueLoadID(),carrierId=carrier.GetUniqueLoadID(),lineageId=binding.LineageId,registrationId=binding.RegistrationId,
                familyId=binding.FamilyId,providerId=binding.ProviderId,providerVersion=binding.ProviderVersion};
        internal static FireclawBinding CreatePaid(Projectile_Fireclaw carrier,Pawn pawn,CareerProviderBinding binding,int passive,IntVec3 source,long sequence,long generation,float equipment=1f)
        {
            var value=Create(carrier,pawn,binding,passive,source);
            value.schema=FireMageGameplay.IsProductionIdentity(binding.RegistrationId,binding.ProviderId,binding.ProviderVersion)?3:2;
            value.equipmentFactor=value.schema==3?equipment:1f;value.paidSequence=sequence;value.preparationGeneration=generation;return value;
        }
        internal bool PaidMatches(PaidFireballCast.FireclawLaunchPlan plan)=>Paid&&paidSequence>0&&preparationGeneration>0
            &&paidSequence==plan.Pending.PaidSequence&&preparationGeneration==plan.Pending.Generation&&Source==plan.Pending.Source
            &&Caster==plan.Driver.pawn&&Passive==plan.Passive&&LaunchTick==plan.Tick&&equipmentFactor==plan.EquipmentFactor
            &&lineageId==plan.Binding.LineageId&&registrationId==plan.Binding.RegistrationId&&familyId==plan.Binding.FamilyId
            &&providerId==plan.Binding.ProviderId&&providerVersion==plan.Binding.ProviderVersion;
        internal void Disable(){invalid=1;}
        internal bool OwnerMatches(Map map)
        {
            if(!ready||(schema!=1&&((schema!=2&&schema!=3)||paidSequence<=0||preparationGeneration<=0))
                ||(schema==3? !FireMageGameplay.IsProductionIdentity(registrationId,providerId,providerVersion)||!FireMageEquipment.ValidSnapshot(equipmentFactor)
                    : FireMageGameplay.IsProductionIdentity(registrationId,providerId,providerVersion)||equipmentFactor!=1f)
                ||invalid!=0||core!=3||Passive<0||Passive>5||LaunchTick<0||LaunchTick>FireboltHitDescriptor.Now
                ||!FireboltHitDescriptor.Living(Caster)||Caster.GetUniqueLoadID()!=casterId||map==null||Caster.Map!=map||map.uniqueID!=mapId
                ||!Source.InBounds(map)||Source.y!=0||familyId!="InnerFire"||!FireclawWire.Id(carrierId)
                ||!new[]{casterId,lineageId,registrationId,providerId,providerVersion}.All(ProgressionLedger.Key))return false;
            var archive=PawnCareerRepository.TryGet(Caster);var b=archive?.Binding;
            return archive!=null&&archive.IsValid&&FireMageGameplay.EffectOwnerCurrent(Caster,archive)&&archive.OriginalPawnId==casterId&&archive.Ledger.ActiveFamilyId==familyId
                &&b!=null&&b.IsValid&&b.LineageId==lineageId&&b.RegistrationId==registrationId&&b.FamilyId==familyId
                &&b.ProviderId==providerId&&b.ProviderVersion==providerVersion;
        }
        internal bool CarrierMatches(Projectile_Fireclaw p)=>p!=null&&OwnerMatches(p.Map)&&p.Spawned&&!p.Destroyed&&p.Launcher==Caster
            &&p.GetUniqueLoadID()==carrierId&&p.ExactDef();
        internal static void Validate(XmlNode n)
        {
            int version=FireboltHitDescriptor.Integer(n,"schema");
            if(version!=1&&version!=2&&version!=3)throw new FormatException();
            var fields=new[]{"schema","core","invalid","mapId","launchTick","passive","source","caster","casterId","carrierId",
                "lineageId","registrationId","familyId","providerId","providerVersion"};
            FireclawWire.Shape(n,version==1?fields:fields.Concat(version==3?new[]{"paidSequence","preparationGeneration","equipmentFactor"}:new[]{"paidSequence","preparationGeneration"}).ToArray());
            if(version>=2&&(!long.TryParse(FireboltHitDescriptor.Text(n,"paidSequence"),NumberStyles.Integer,CultureInfo.InvariantCulture,out long sequence)||sequence<=0
                ||!long.TryParse(FireboltHitDescriptor.Text(n,"preparationGeneration"),NumberStyles.Integer,CultureInfo.InvariantCulture,out long generation)||generation<=0))throw new FormatException();
            if(version==3)FireMageEquipment.ReadSnapshot(n);
            foreach(string name in new[]{"schema","core","invalid","mapId","launchTick","passive"})FireboltHitDescriptor.Integer(n,name);
            foreach(string name in new[]{"source","caster","casterId","carrierId","lineageId","registrationId","familyId","providerId","providerVersion"})FireboltHitDescriptor.Text(n,name);
            FireclawWire.Cell(FireboltHitDescriptor.Text(n,"source"));
        }
        public void ExposeData()
        {
            if(Scribe.mode==LoadSaveMode.LoadingVars)
            {
                ready=false;
                try{Validate(Scribe.loader.curXmlParent);}catch(FormatException){invalid=1;return;}
            }
            Scribe_Values.Look(ref schema,"schema",0,true);Scribe_Values.Look(ref core,"core",0,true);Scribe_Values.Look(ref invalid,"invalid",0,true);
            if(schema>=2){Scribe_Values.Look(ref paidSequence,"paidSequence",0L,true);Scribe_Values.Look(ref preparationGeneration,"preparationGeneration",0L,true);}
            if(schema==3)Scribe_Values.Look(ref equipmentFactor,"equipmentFactor",0f,true);
            Scribe_Values.Look(ref mapId,"mapId",0,true);Scribe_Values.Look(ref LaunchTick,"launchTick",0,true);Scribe_Values.Look(ref Passive,"passive",0,true);
            Scribe_Values.Look(ref Source,"source",IntVec3.Invalid,true);Scribe_References.Look(ref Caster,"caster");
            Scribe_Values.Look(ref casterId,"casterId",null,true);Scribe_Values.Look(ref carrierId,"carrierId",null,true);
            Scribe_Values.Look(ref lineageId,"lineageId",null,true);Scribe_Values.Look(ref registrationId,"registrationId",null,true);
            Scribe_Values.Look(ref familyId,"familyId",null,true);Scribe_Values.Look(ref providerId,"providerId",null,true);Scribe_Values.Look(ref providerVersion,"providerVersion",null,true);
            if(Scribe.mode==LoadSaveMode.LoadingVars)ready=false;
            if(Scribe.mode==LoadSaveMode.PostLoadInit)ready=true;
        }
    }
}
#endif
