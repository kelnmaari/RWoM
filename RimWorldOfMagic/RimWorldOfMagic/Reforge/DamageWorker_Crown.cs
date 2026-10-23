#if RW17
using System;
using HarmonyLib;
using Verse;
namespace TorannMagic.Reforge
{
    internal static class CrownDamageInvocation
    {
        internal sealed class Permit {internal Pawn Caster,Victim;internal CrownState State;internal DamageInfo Info;internal int Tick;internal bool Used;}
        internal sealed class Frame {internal Frame Previous;internal Permit Permit;internal bool Applied;internal bool Accepted=>Permit!=null;}
        [ThreadStatic]static Permit armed;[ThreadStatic]static Frame current;
        internal static bool Owned(DamageDef def)=>def!=null && def.defName=="TM_ReforgeCrownDamage";
        internal static DamageWorker.DamageResult Take(Pawn caster,CrownState state,Pawn victim,DamageInfo info)
        {
            var previous=armed;armed=new Permit {Caster=caster,State=state,Victim=victim,Info=info,Tick=FireboltHitDescriptor.Now};
            try{return victim.TakeDamage(info);}finally{armed=previous;}
        }
        internal static Frame Enter(Thing victim,DamageInfo info)
        {
            var f=new Frame {Previous=current};current=f;var p=armed;
            if(p!=null && !p.Used && p.Victim==victim && p.Info.Equals(info) && p.Tick==FireboltHitDescriptor.Now
                && CrownCast.Authorizes(p.Caster,p.State,p.Victim)){p.Used=true;f.Permit=p;}return f;
        }
        internal static void Exit(Frame f){if(f!=null)current=f.Previous;}
        internal static bool Claim(DamageInfo info,Thing victim)
        {
            var f=current;var p=f?.Permit;
            if(p==null || f.Applied || p.Victim!=victim || info.Def!=p.Info.Def || info.Instigator!=p.Caster || info.Weapon!=null
                || p.Tick!=FireboltHitDescriptor.Now || !CrownCast.Authorizes(p.Caster,p.State,p.Victim))return false;
            f.Applied=true;return true;
        }
    }
    [HarmonyPatch(typeof(Thing),nameof(Thing.TakeDamage))]
    internal static class CrownDamageInvocationPatch
    {
        [HarmonyPrefix,HarmonyPriority(Priority.First)]
        static bool Prefix(Thing __instance,DamageInfo dinfo,ref DamageWorker.DamageResult __result,out CrownDamageInvocation.Frame __state)
        {__state=null;if(!CrownDamageInvocation.Owned(dinfo.Def))return true;__state=CrownDamageInvocation.Enter(__instance,dinfo);if(__state.Accepted)return true;__result=new DamageWorker.DamageResult();return false;}
        [HarmonyFinalizer,HarmonyPriority(Priority.Last)]static void Finalizer(CrownDamageInvocation.Frame __state)=>CrownDamageInvocation.Exit(__state);
    }
    public sealed class DamageWorker_Crown:DamageWorker_AddInjury
    {public override DamageResult Apply(DamageInfo info,Thing victim)=>CrownDamageInvocation.Claim(info,victim)?base.Apply(info,victim):new DamageResult();}
}
#endif
