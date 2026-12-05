using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using RimWorld;
using TorannMagic.ClassProgression;
using Verse;

namespace TorannMagic
{
    // Classic and beta both enhance original equipment. Keep the native infocard's
    // stat multipliers, weather cap, translations and explanations; replace only
    // its two definition field reads with the corresponding live verb values.
    [HarmonyPatch]
    internal static class SuperSoldierWeaponDisplayPatch
    {
        private static MethodBase TargetMethod() => AccessTools.EnumeratorMoveNext(
            AccessTools.Method(typeof(ThingDef),nameof(ThingDef.SpecialDisplayStats),new[]{typeof(StatRequest)}));

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions,MethodBase __originalMethod)
        {
            var source=instructions.ToList();
            var range=AccessTools.Field(typeof(VerbProperties),nameof(VerbProperties.range));
            var warmup=AccessTools.Field(typeof(VerbProperties),nameof(VerbProperties.warmupTime));
            var burstCount=AccessTools.Field(typeof(VerbProperties),nameof(VerbProperties.burstShotCount));
            var burstTicks=AccessTools.Field(typeof(VerbProperties),nameof(VerbProperties.ticksBetweenBurstShots));
            // The working request is read by MoveNext but never assigned there.
            // This excludes both the enumerable's initial copy and nested turret
            // requests without depending on compiler-generated field/local names.
            var requests=source.Where(i=>(i.opcode==OpCodes.Ldfld || i.opcode==OpCodes.Ldflda) &&
                i.operand is FieldInfo f && f.DeclaringType==__originalMethod.DeclaringType && f.FieldType==typeof(StatRequest))
                .Select(i=>(FieldInfo)i.operand).Distinct()
                .Where(f=>!source.Any(i=>i.opcode==OpCodes.Stfld && Equals(i.operand,f))).ToArray();
            if(requests.Length!=1 || source.Count(i=>i.LoadsField(range))!=1 || source.Count(i=>i.LoadsField(warmup))!=1)
            {
                Log.WarningOnce("[RWoM] Super Soldier infocard range/warmup projection unavailable: unexpected native display instructions; leaving them unchanged.",1739046182);
                return source;
            }
            var result=new List<CodeInstruction>();
            foreach(var instruction in source)
            {
                string helper = instruction.LoadsField(range) ? nameof(Range)
                    : instruction.LoadsField(warmup) ? nameof(Warmup)
                    : instruction.LoadsField(burstCount) ? nameof(BurstShotCount)
                    : instruction.LoadsField(burstTicks) ? nameof(TicksBetweenBurstShots)
                    : null;
                if(helper==null) {result.Add(instruction);continue;}
                // The VerbProperties receiver is already on the evaluation stack.
                var load=new CodeInstruction(OpCodes.Ldarg_0);
                load.labels.AddRange(instruction.labels);load.blocks.AddRange(instruction.blocks);
                result.Add(load);
                result.Add(new CodeInstruction(OpCodes.Ldfld,requests[0]));
                result.Add(new CodeInstruction(OpCodes.Call,AccessTools.Method(typeof(SuperSoldierWeaponDisplayPatch),helper)));
            }
            return result;
        }

        private static float Range(VerbProperties definition,StatRequest request) => Live(definition,request)?.range??definition.range;
        private static float Warmup(VerbProperties definition,StatRequest request) => Live(definition,request)?.warmupTime??definition.warmupTime;
        private static int BurstShotCount(VerbProperties definition,StatRequest request) => Live(definition,request)?.burstShotCount??definition.burstShotCount;
        private static int TicksBetweenBurstShots(VerbProperties definition,StatRequest request) => Live(definition,request)?.ticksBetweenBurstShots??definition.ticksBetweenBurstShots;

        private static VerbProperties Live(VerbProperties definition,StatRequest request)
        {
            if(request.Thing is not ThingWithComps weapon || !SuperSoldierWeaponProfile.TryGet(weapon,out _,out _)) return null;
            var equippable=weapon.TryGetComp<CompEquippable>();
            var definitions=weapon.def.Verbs;
            if(equippable==null || definitions==null || definitions.FirstOrDefault(p=>p?.isPrimary==true)!=definition) return null;
            var primary=equippable.PrimaryVerb;
            if(primary==null) return null;
            // VerbTracker creates one verb for each definition with a verbClass,
            // followed by tool verbs. Match that identity, not merely first verb:
            // addons can select a different primary or provide multiple verbs.
            var live=equippable.AllVerbs;
            int index=0;
            foreach(var properties in definitions)
            {
                if(properties?.verbClass==null) continue;
                if(properties==definition)
                {
                    if(index>=live.Count || live[index]!=primary) return null;
                    SuperSoldierWeaponProfile.Refresh(weapon,primary);
                    return primary.verbProps;
                }
                index++;
            }
            return null;
        }
    }
}
