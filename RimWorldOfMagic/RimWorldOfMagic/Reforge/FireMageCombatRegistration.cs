#if RW17
using System;
using System.Runtime.CompilerServices;
using HarmonyLib;
namespace TorannMagic.Reforge
{
    // Install callees before StorytellerTick can JIT its native TryFire call.
    // These types are excluded from the generic attribute scan by Owns.
    internal static class FireMageCombatRegistration
    {
        static readonly Type[] ordered={typeof(FireMageCombatFreshPatch),typeof(FireMageCombatGroupPatch),typeof(FireMageCombatRosterPatch),
            typeof(FireMageCombatCustodyPatch),typeof(FireMageCombatFactionPatch),typeof(FireMageCombatFactionTransferPatch),
            typeof(FireMageCombatIntervalPatch),typeof(FireMageCombatFirePatch),typeof(FireMageCombatTickPatch)};
        sealed class Installation {internal int Status;}
        static readonly ConditionalWeakTable<Harmony,Installation> installations=new ConditionalWeakTable<Harmony,Installation>();
        internal static bool Owns(Type type)=>Array.IndexOf(ordered,type)>=0;
        internal static void Install(Harmony harmony)
        {
            if(harmony==null)throw new ArgumentNullException(nameof(harmony));
            var state=installations.GetValue(harmony,_=>new Installation());
            lock(state)
            {
                if(state.Status==2)return;
                // A failed partial installation must never retry by duplicating its successful prefix set.
                if(state.Status!=0)throw new InvalidOperationException("Combat incident patch installation is incomplete.");
                state.Status=1;
                try{foreach(var type in ordered)harmony.CreateClassProcessor(type).Patch();state.Status=2;}
                catch{state.Status=3;throw;}
            }
        }
    }
}
#endif
