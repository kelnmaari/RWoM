#if RW17
using System;
using System.Collections.Generic;
using System.Linq;
using Verse;
namespace TorannMagic.Reforge
{
    // Small owned-effect wrapper. It owns no budget, patient observer or allocator.
    internal sealed class PriestEffectLife:IExposable
    {
        int schema=1;bool invalid,retired,parsed=true;PatientLifeToken source;Pawn caster;List<Slot> members=new List<Slot>();
        public PriestEffectLife(){}
        internal bool Valid=>!invalid && schema==1 && source?.Valid==true && source.Status==PatientLifeStatus.Living && members!=null
            && members.Count>=1 && members.Count<=4 && members.All(m=>m!=null && m.token?.Valid==true && m.token.Status==PatientLifeStatus.Living && !m.invalid)
            && members.Select(m=>m.token.PatientId).Distinct().Count()==members.Count
            && members.All(m=>m.patient==null || m.token.ReferenceMatches(m.patient))
            && members.Where(m=>m.patient!=null).Select(m=>m.patient).Distinct().Count()==members.Count(m=>m.patient!=null);
        internal static PriestEffectLife Capture(Pawn caster,IEnumerable<Pawn> cohort)
        {
            var patients=cohort?.ToArray();if(patients==null || patients.Length<1 || patients.Length>4 || patients.Any(p=>p==null) || patients.Distinct().Count()!=patients.Length)return null;
            var source=PatientLifeRepository.ObserveLiving(caster);if(source==null)return null;
            var value=new PriestEffectLife{caster=caster,source=source};
            foreach(var patient in patients){var token=PatientLifeRepository.ObserveLiving(patient);if(token==null)return null;value.members.Add(new Slot{patient=patient,token=token});}
            return value.Valid?value:null;
        }
        internal bool SourceCurrent(Pawn expected)
        {if(retired || !Valid || caster!=expected || !PatientLifeRepository.Matches(caster,source)){retired=true;return false;}return true;}
        internal bool MemberCurrent(Pawn patient)
        {
            if(retired || !Valid || patient==null)return false;var slot=members.SingleOrDefault(m=>m.patient==patient);
            if(slot==null || slot.terminal)return false;if(!PatientLifeRepository.Matches(patient,slot.token)){slot.terminal=true;return false;}return true;
        }
        internal void Retire(){retired=true;if(members!=null)foreach(var member in members)if(member!=null)member.terminal=true;}
        internal static System.Xml.XmlNode KernelNode(System.Xml.XmlNode node)
        {
            if(node?["schema"]?.InnerText!="2")return node;
            var clone=node.CloneNode(true);foreach(System.Xml.XmlNode child in clone.SelectNodes("life"))clone.RemoveChild(child);return clone;
        }
        internal static void Look(ref PriestEffectLife value)
        {
            if(Scribe.mode==LoadSaveMode.LoadingVars){var nodes=Scribe.loader.curXmlParent.SelectNodes("life");
                if(nodes.Count!=1 || (nodes[0].Attributes?.Count??0)!=0){value=new PriestEffectLife{invalid=true,retired=true,parsed=false};return;}}
            if(Scribe.mode!=LoadSaveMode.Saving && value?.parsed==false)return;
            Scribe_Deep.Look(ref value,"life");
        }
        public void ExposeData()
        {
            if(Scribe.mode==LoadSaveMode.LoadingVars)try{PriestCoreExecutionState.Shape(Scribe.loader.curXmlParent,"schema retired caster source members","invalid","source members");
                var list=Scribe.loader.curXmlParent["members"];if(list.ChildNodes.Count<1 || list.ChildNodes.Count>4 || (list.Attributes?.Count??0)!=0)throw new FormatException();
                foreach(System.Xml.XmlNode n in list.ChildNodes){if(n.Name!="li")throw new FormatException();PriestCoreExecutionState.Shape(n,"patient token terminal","invalid","token");}}
                catch{invalid=true;retired=true;parsed=false;}
            if(!parsed && Scribe.mode!=LoadSaveMode.Saving)return;
            ReforgeScalar.Flag(ref invalid,"invalid");ReforgeScalar.Look(ref schema,"schema",0,ref invalid);PriestCoreExecutionState.Bool(ref retired,"retired",ref invalid);
            Scribe_References.Look(ref caster,"caster");Scribe_Deep.Look(ref source,"source");ReforgeScalar.Collection(ref members,"members",LookMode.Deep,ref invalid);
            // Structural check only. Other patient repository PostLoad callbacks
            // need not have run yet; native token matching resumes after Scribe.
            if(Scribe.mode==LoadSaveMode.PostLoadInit && (!Valid || caster==null))Retire();
        }
        public sealed class Slot:IExposable
        {
            internal Pawn patient;internal PatientLifeToken token;internal bool terminal,invalid;public Slot(){}
            public void ExposeData(){ReforgeScalar.Flag(ref invalid,"invalid");Scribe_References.Look(ref patient,"patient");Scribe_Deep.Look(ref token,"token");PriestCoreExecutionState.Bool(ref terminal,"terminal",ref invalid);
                if(Scribe.mode==LoadSaveMode.PostLoadInit && patient==null)terminal=true;}
        }
    }
}
#endif
