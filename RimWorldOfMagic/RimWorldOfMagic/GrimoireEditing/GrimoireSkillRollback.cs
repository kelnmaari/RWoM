using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using AbilityUser;
using TorannMagic.ClassProgression;
using Verse;

namespace TorannMagic.GrimoireEditing
{
    // Captures the state the skill editor itself can write. It does not invoke
    // gameplay callbacks during restoration, including the callback that failed.
    internal sealed class GrimoireSkillRollback
    {
        private readonly List<Action> restore=new List<Action>();
        private const BindingFlags Fields=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;

        internal GrimoireSkillRollback(Pawn pawn,CompAbilityUser comp,object data)
        {
            foreach(var field in data.GetType().GetFields(Fields))
                if(typeof(IList).IsAssignableFrom(field.FieldType)||field.Name=="EditorSkillsConfigured")RememberField(data,field);
            foreach(var owner in GrimoireEditorSummary.ExistingPowers<MagicPower>(data))RememberScalars(owner);
            foreach(var owner in GrimoireEditorSummary.ExistingPowers<MightPower>(data))RememberScalars(owner);
            foreach(var skill in GrimoireEditorSummary.ExistingPowers<MagicPowerSkill>(data))RememberScalars(skill);
            foreach(var skill in GrimoireEditorSummary.ExistingPowers<MightPowerSkill>(data))RememberScalars(skill);
            foreach(var field in comp.GetType().GetFields(Fields))
                if(field.Name.StartsWith("recall")||field.FieldType==typeof(bool)&&(field.Name.StartsWith("spell_")||field.Name.StartsWith("skill_")))RememberField(comp,field);

            var powers=comp.AbilityData.Powers.ToList();
            var cooldowns=powers.Where(p=>p!=null).Distinct().ToDictionary(p=>p,p=>p.CooldownTicksLeft);
            restore.Add(()=>{
                comp.AbilityData.Powers.Clear();comp.AbilityData.Powers.AddRange(powers);
                foreach(var pair in cooldowns)pair.Key.CooldownTicksLeft=pair.Value;
                comp.AbilityData.AllPowers=null;
            });
            var knowledge=pawn.GetComp<AbilityKnowledgeComp>();
            if(knowledge!=null)
            {
                var entries=knowledge.Spells.ToList();
                foreach(var entry in entries.Where(e=>e!=null))RememberScalars(entry);
                restore.Add(()=>knowledge.ReplaceForEditor(entries));
            }
        }

        private void RememberScalars(object target)
        {
            foreach(var field in target.GetType().GetFields(Fields))
                if(!field.IsInitOnly&&(field.FieldType.IsPrimitive||field.FieldType.IsEnum||field.FieldType==typeof(string)))RememberField(target,field);
        }

        private void RememberField(object target,FieldInfo field)
        {
            var value=field.GetValue(target);
            object[] contents=value is IList list?list.Cast<object>().ToArray():null;
            restore.Add(()=>{
                field.SetValue(target,value);
                if(contents!=null&&value is IList original&&!original.IsReadOnly&&!original.IsFixedSize)
                {original.Clear();foreach(var item in contents)original.Add(item);}
            });
        }

        internal void Restore(){foreach(var action in restore)action();}

        internal void RememberMartialStage(ClassProgressionState state,DisciplineProgress path)
        {
            // Stage grants also set martial choices and may lazily create the
            // class-specific owner. Preserve its identity and existing values.
            restore.Add(state.CaptureEditorMagicStage(path));
            RememberScalars(path);
            RememberField(path,typeof(DisciplineProgress).GetField("MartialData",Fields));
            if(path.MartialData!=null)RememberScalars(path.MartialData);
        }
    }
}
