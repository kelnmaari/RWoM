using System;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace TorannMagic.ModOptions
{
    internal sealed class ClassProgressionStartupChoice : Dialog_MessageBox
    {
        internal ClassProgressionStartupChoice(Settings settings)
            : base("TM_ProgressionStartupDescription".Translate(),
                "TM_ProgressionStartupKeep".Translate(), () => SaveChoice(settings, true),
                "TM_ProgressionStartupDisable".Translate(), () => SaveChoice(settings, false),
                "TM_ProgressionStartupTitle".Translate())
        {
            doCloseX = false;
            closeOnCancel = false;
        }

        public override Vector2 InitialSize => new(600f, 260f);

        private static void SaveChoice(Settings settings, bool enabled)
        {
            if (!settings.progressionStartupChoicePending) return;
            bool previous = settings.newProgressionBeta;
            settings.newProgressionBeta = enabled;
            settings.progressionStartupChoicePending = false;
            try
            {
                Controller.Instance.WriteSettings();
            }
            catch (Exception exception)
            {
                settings.newProgressionBeta = previous;
                settings.progressionStartupChoicePending = true;
                Log.Error($"RWoM could not save the progression startup choice: {exception}");
                Find.WindowStack.Add(new Dialog_MessageBox("TM_ProgressionStartupSaveFailed".Translate()));
                return;
            }

            if (!enabled) GenCommandLine.Restart();
        }
    }

    [HarmonyPatch(typeof(MainMenuDrawer), nameof(MainMenuDrawer.MainMenuOnGUI))]
    internal static class ClassProgressionStartupMenu
    {
        private static void Postfix()
        {
            var settings = Settings.Instance;
            if (Current.ProgramState == ProgramState.Entry && Controller.Instance != null
                && settings?.progressionStartupChoicePending == true && !Find.WindowStack.IsOpen<ClassProgressionStartupChoice>())
                Find.WindowStack.Add(new ClassProgressionStartupChoice(settings));
        }
    }
}
