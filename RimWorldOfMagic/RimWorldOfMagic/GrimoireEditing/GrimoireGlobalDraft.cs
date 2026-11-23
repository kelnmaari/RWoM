using System.Collections.Generic;
using System.Linq;
using TorannMagic.ClassProgression;
using Verse;

namespace TorannMagic.GrimoireEditing
{
    public sealed class GrimoireGlobalDraft
    {
        public sealed class Row
        {
            public int Level;
            public readonly bool Magic;
            public readonly string Label, Description;
            public readonly int Maximum;
            internal readonly MagicPowerSkill MageSkill;
            internal readonly MightPowerSkill WarriorSkill;
            internal int Initial;
            internal int Current => MageSkill != null ? MageSkill.level : WarriorSkill.level;
            internal Row(MagicPowerSkill skill)
            { Magic=true;MageSkill=skill;Label=skill.label;Description=skill.desc;Maximum=skill.levelMax;Level=Initial=skill.level; }
            internal Row(MightPowerSkill skill)
            { WarriorSkill=skill;Label=skill.label;Description=skill.desc;Maximum=skill.levelMax;Level=Initial=skill.level; }
            internal void Commit()
            { if(MageSkill!=null)MageSkill.level=Level;else WarriorSkill.level=Level;Initial=Level; }
        }

        private readonly Pawn pawn;
        private readonly MagicData magic;
        private readonly MightData might;
        private readonly ClassProgressionState state;
        private readonly List<Row> rows = new List<Row>();
        public IReadOnlyList<Row> Rows => rows;

        private GrimoireGlobalDraft(Pawn pawn)
        {
            this.pawn=pawn;
            var summary=GrimoireEditorSummary.Read(pawn);
            magic=pawn?.GetCompAbilityUserMagic()?.ExistingMagicData;
            might=pawn?.GetCompAbilityUserMight()?.ExistingMightData;
            state=pawn?.GetComp<CompClassProgression>()?.State;
            // Only explicit editor opening initializes these standard skill lists.
            if(summary.HasMagic&&magic!=null)
                rows.AddRange(magic.MagicPowerSkill_global_eff.Concat(magic.MagicPowerSkill_global_regen)
                    .Concat(magic.MagicPowerSkill_global_spirit).Distinct().Select(s=>new Row(s)));
            if(summary.HasMight&&might!=null)
                rows.AddRange(might.MightPowerSkill_global_refresh.Concat(might.MightPowerSkill_global_seff)
                    .Concat(might.MightPowerSkill_global_strength).Concat(might.MightPowerSkill_global_endurance)
                    .Distinct().Select(s=>new Row(s)));
        }

        public static GrimoireGlobalDraft Capture(Pawn pawn) => new GrimoireGlobalDraft(pawn);

        public bool Apply(out string error)
        {
            error=null;
            var progression=pawn?.GetComp<CompClassProgression>();
            if(pawn==null||pawn.Dead||pawn.Destroyed||Scribe.mode!=LoadSaveMode.Inactive
                ||progression?.SpiritRitual!=null||SpiritRebirthState.TryGetPossessingSpirit(pawn,out _))
            {error="TM_EditorUnavailable";return false;}
            if(!ReferenceEquals(state,progression?.State)
                ||!ReferenceEquals(magic,pawn.GetCompAbilityUserMagic()?.ExistingMagicData)
                ||!ReferenceEquals(might,pawn.GetCompAbilityUserMight()?.ExistingMightData)
                ||rows.Any(r=>r.Initial!=r.Current))
            {error="TM_EditorStale";return false;}
            var summary=GrimoireEditorSummary.Read(pawn);
            if(rows.Any(r=>r.Magic?!summary.HasMagic:!summary.HasMight))
            {error="TM_EditorMissingBranch";return false;}
            if(rows.Any(r=>r.Level<0||r.Level>r.Maximum))
            {error="TM_EditorRange";return false;}
            // Validate every row before touching any value. These are the same
            // saved stat ranks read by the normal grimoire and resource formulas.
            foreach(var row in rows)row.Commit();
            return true;
        }
    }
}
