using System.Runtime.CompilerServices;
using HarmonyLib;
using RimWorld;
using Verse;

namespace TorannMagic
{
    // The host outlives both the old corpse and the possession hediff. Native death
    // can remove the hediff before it calls MakeCorpse, so keep this on the pawn.
    [HarmonyPatch(typeof(Pawn), nameof(Pawn.ExposeData))]
    internal sealed class SpiritHostDecay : IExposable
    {
        private static readonly ConditionalWeakTable<Pawn, SpiritHostDecay> hosts = new();
        private float progress;
        private RotStage stage;
        private bool rotDisabled;
        private int timeOfDeath;

        internal static bool TryReanimate(Pawn host)
        {
            var corpse = host.Corpse;
            var rot = corpse?.TryGetComp<CompRottable>();
            var decay = rot == null ? null : new SpiritHostDecay {
                progress = rot.RotProgress, stage = rot.Stage, rotDisabled = rot.disabled, timeOfDeath = corpse.timeOfDeath
            };
            if (!ResurrectionUtility.TryResurrect(host)) return false;
            if (decay != null)
            {
                hosts.Remove(host);
                hosts.Add(host, decay);
                host.Drawer.renderer.SetAllGraphicsDirty();
            }
            return true;
        }

        internal static bool TryDraw(Pawn host, ref RotDrawMode mode)
        {
            if (!hosts.TryGetValue(host, out var decay)) return false;
            mode = decay.stage switch {
                RotStage.Rotting => RotDrawMode.Rotting,
                RotStage.Dessicated => RotDrawMode.Dessicated,
                _ => RotDrawMode.Fresh
            };
            return true;
        }

        internal static bool Restore(Pawn host, Corpse corpse)
        {
            if (corpse?.InnerPawn != host || !hosts.TryGetValue(host, out var decay)) return false;
            var rot = corpse.TryGetComp<CompRottable>();
            if (rot != null)
            {
                rot.disabled = decay.rotDisabled;
                rot.RotProgress = decay.progress;
            }
            corpse.timeOfDeath = decay.timeOfDeath;
            hosts.Remove(host);
            return true;
        }

        static void Postfix(Pawn __instance)
        {
            hosts.TryGetValue(__instance, out var decay);
            if (decay == null && Scribe.mode != LoadSaveMode.LoadingVars) return;
            Scribe_Deep.Look(ref decay, "TM_spiritHostDecay");
            if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                hosts.Remove(__instance);
                if (decay != null) hosts.Add(__instance, decay);
            }
        }

        public void ExposeData()
        {
            Scribe_Values.Look(ref progress, "rotProgress");
            Scribe_Values.Look(ref stage, "rotStage");
            Scribe_Values.Look(ref rotDisabled, "rotDisabled");
            Scribe_Values.Look(ref timeOfDeath, "timeOfDeath", -1);
        }
    }
}
