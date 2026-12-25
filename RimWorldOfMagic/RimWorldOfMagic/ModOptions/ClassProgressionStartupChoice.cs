using System;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace TorannMagic.ModOptions
{
    internal sealed class ClassProgressionStartupChoice : Dialog_MessageBox
    {
        internal static bool DismissedForSession { get; private set; }

        private const string FallbackTitle = "Class progression";
        private const string FallbackDescription = "Your colony starts with beta class progression enabled. Pawns learn class abilities through training, tomes and trials. You can change this choice later in the mod settings. Changes take effect after a restart.";
        private const string FallbackKeep = "Keep beta enabled";
        private const string FallbackDisable = "Disable and restart";

        internal ClassProgressionStartupChoice(Settings settings)
            : base(SafeTranslate("TM_ProgressionStartupDescription", FallbackDescription),
                SafeTranslate("TM_ProgressionStartupKeep", FallbackKeep), () => SaveChoice(settings, true),
                SafeTranslate("TM_ProgressionStartupDisable", FallbackDisable), () => SaveChoice(settings, false),
                SafeTranslate("TM_ProgressionStartupTitle", FallbackTitle))
        {
            doCloseX = true;
            closeOnCancel = true;
        }

        public override Vector2 InitialSize => new(600f, 260f);

        public override void PostClose()
        {
            DismissedForSession = true;
            base.PostClose();
        }

        internal static void ResetSessionStateForTests()
        {
            DismissedForSession = false;
        }

        internal static string BuildSaveFailedMessage(Exception exception, string configFolderPath)
        {
            string reason = exception == null
                ? "Unknown error"
                : $"{exception.GetType().Name}: {exception.Message}";
            string folder = string.IsNullOrEmpty(configFolderPath) ? "(unknown)" : configFolderPath;
            string header = SafeTranslate("TM_ProgressionStartupSaveFailed",
                "The choice could not be saved. Check that RimWorld can write to the settings folder and try again.");
            string details = SafeCanTranslate("TM_ProgressionStartupSaveFailedDetails")
                ? SafeTranslate("TM_ProgressionStartupSaveFailedDetails",
                    $"Reason: {reason}\nSettings folder: {folder}\n\nYou can close this message and continue playing this session.",
                    reason, folder)
                : $"Reason: {reason}\nSettings folder: {folder}\n\nYou can close this message and continue playing this session.";
            return $"{header}\n\n{details}";
        }

        private static bool SafeCanTranslate(string key)
        {
            try
            {
                return LanguageDatabase.activeLanguage != null && key.CanTranslate();
            }
            catch
            {
                return false;
            }
        }

        private static string SafeTranslate(string key, string fallback, params NamedArgument[] args)
        {
            try
            {
                if (LanguageDatabase.activeLanguage == null) return fallback;
                if (!key.CanTranslate()) return fallback;
                string value = (args.Length > 0 ? key.Translate(args) : key.Translate()).ToString();
                if (string.IsNullOrEmpty(value) || string.Equals(value, key, StringComparison.Ordinal))
                    return fallback;
                return value;
            }
            catch
            {
                return fallback;
            }
        }

        internal static string SafeConfigFolderPath()
        {
            try
            {
                return GenFilePaths.ConfigFolderPath;
            }
            catch
            {
                return string.Empty;
            }
        }

        private static void SaveChoice(Settings settings, bool enabled)
        {
            TrySaveChoice(settings, enabled, null, null, null);
        }

        internal static bool TrySaveChoice(
            Settings settings,
            bool enabled,
            Action writeSettings,
            Action restart,
            Action<string> showFailureMessage)
        {
            if (settings == null || !settings.progressionStartupChoicePending) return false;
            bool previous = settings.newProgressionBeta;
            settings.newProgressionBeta = enabled;
            settings.progressionStartupChoicePending = false;
            DismissedForSession = true;
            try
            {
                if (writeSettings != null)
                {
                    writeSettings();
                }
                else
                {
                    Controller.Instance.WriteSettings();
                }
            }
            catch (Exception exception)
            {
                settings.newProgressionBeta = previous;
                settings.progressionStartupChoicePending = true;
                Log.Error($"RWoM could not save the progression startup choice: {exception}");
                string message = BuildSaveFailedMessage(exception, SafeConfigFolderPath());
                if (showFailureMessage != null)
                {
                    showFailureMessage(message);
                }
                else
                {
                    Find.WindowStack?.Add(new Dialog_MessageBox(message));
                }
                return false;
            }

            if (!enabled)
            {
                if (restart != null)
                {
                    restart();
                }
                else
                {
                    GenCommandLine.Restart();
                }
            }
            return true;
        }
    }

    [HarmonyPatch(typeof(MainMenuDrawer), nameof(MainMenuDrawer.MainMenuOnGUI))]
    internal static class ClassProgressionStartupMenu
    {
        private static void Postfix()
        {
            var settings = Settings.Instance;
            if (Current.ProgramState == ProgramState.Entry && Controller.Instance != null
                && !ClassProgressionStartupChoice.DismissedForSession
                && settings?.progressionStartupChoicePending == true && !Find.WindowStack.IsOpen<ClassProgressionStartupChoice>())
                Find.WindowStack.Add(new ClassProgressionStartupChoice(settings));
        }
    }
}
