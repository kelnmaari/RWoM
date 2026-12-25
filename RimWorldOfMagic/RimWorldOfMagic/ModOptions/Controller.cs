using System;
using UnityEngine;
using Verse;

namespace TorannMagic.ModOptions
{
    public class Controller : Mod
    {
        public static Controller Instance;

        private bool reset = false;
        private bool challenge = false;
        private bool easy = false;
        private bool classOptions = false;
        private bool eventOptions = false;
        private bool factionOptions = false;
        private bool displayOptions = false;

        private Vector2 scrollPosition = Vector2.zero;

        private string deathExplosionDmgMin = "20.0";
        private string deathExplosionDmgMax = "50.0";

        private int deathExplosionDmgMinInt = 20;
        private int deathExplosionDmgMaxInt = 50;

        public override string SettingsCategory()
        {
            return "A RimWorld of Magic";
        }

        public Controller(ModContentPack content) : base(content)
        {
            Controller.Instance = this;
            Settings.Instance = base.GetSettings<Settings>();
        }

        internal static Action<string, Exception> PostWriteHookErrorObserver;

        public override void WriteSettings()
        {
            base.WriteSettings();
            ApplyPostWriteHooks();
        }

        internal static void ApplyPostWriteHooks()
        {
            ApplyPostWriteHooks(null, null, null, null, null);
        }

        internal static void ApplyPostWriteHooks(
            Action markColonistsDirty,
            Action notifyAetherSync,
            Action ensureBetaPatches,
            Action syncTomeLabels,
            Action reconcileGame)
        {
            if (Settings.Instance == null) return;
            RunPostWriteHook("ColonistBar.MarkColonistsDirty",
                markColonistsDirty ?? (() => Find.ColonistBar?.MarkColonistsDirty()));
            RunPostWriteHook("AetherFlow.NotifySettingSyncIfNeeded",
                notifyAetherSync ?? (() => AetherFlow.AetherFlowToggleUtility.NotifySettingSyncIfNeeded()));
            bool wasEnabled = ClassProgression.ClassProgressionFeature.Enabled;
            ClassProgression.ClassProgressionFeature.Enabled = Settings.Instance.newProgressionBeta;
            if (ClassProgression.ClassProgressionFeature.Enabled)
            {
                RunPostWriteHook("EnsureBetaProgressionPatchesApplied",
                    ensureBetaPatches ?? TorannMagicMod.EnsureBetaProgressionPatchesApplied);
                RunPostWriteHook("ClassTomeLabels.Apply",
                    syncTomeLabels ?? ClassProgression.ClassTomeLabels.Apply);
                if (reconcileGame != null)
                {
                    RunPostWriteHook("BetaRollbackMigration.ReconcileEnableBetaInLiveGame", reconcileGame);
                }
                else if (!wasEnabled && Current.ProgramState == ProgramState.Playing && Current.Game != null)
                {
                    RunPostWriteHook("BetaRollbackMigration.ReconcileEnableBetaInLiveGame",
                        () => ClassProgression.BetaRollbackMigration.ReconcileEnableBetaInLiveGame(Current.Game));
                }
            }
            else
            {
                RunPostWriteHook("ClassTomeLabels.Restore",
                    syncTomeLabels ?? ClassProgression.ClassTomeLabels.Restore);
                if (reconcileGame != null)
                {
                    RunPostWriteHook("BetaRollbackMigration.ReconcileGame", reconcileGame);
                }
                else if (Current.ProgramState == ProgramState.Playing && Current.Game != null)
                {
                    RunPostWriteHook("BetaRollbackMigration.ReconcileGame",
                        () => ClassProgression.BetaRollbackMigration.ReconcileGame(Current.Game));
                }
            }
        }

        private static void RunPostWriteHook(string hookName, Action action)
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                PostWriteHookErrorObserver?.Invoke(hookName, ex);
                Log.Warning($"[RWoM] Post-write settings hook '{hookName}' failed: {ex}");
            }
        }

        public override void DoSettingsWindowContents(Rect canvas)
        {
            SettingsHubDrawer.Draw(canvas);
        }

        public static class UIHelper
        {
            public static Rect GetRowRect(Rect inRect, float rowHeight, int row)
            {
                float y = rowHeight * (float)row;
                Rect result = new Rect(inRect.x, y, inRect.width, rowHeight);
                return result;
            }
        }

        private string Rarity(float val)
        {
            string rarity = "";
            if (val == 0)
            {
                rarity = "None";
            }
            else if (val < .2f)
            {
                rarity = "Very Rare";
            }
            else if (val < .5f)
            {
                rarity = "Rare";
            }
            else if (val < 1f)
            {
                rarity = "Uncommon";
            }
            else if (val < 2f)
            {
                rarity = "Common";
            }
            else
            {
                rarity = "Frequent";
            }
            return rarity;
        }

        private string Challenge(float val)
        {
            string rarity = "";
            if (val == 0)
            {
                rarity = "None (never happens)";
            }
            else if (val <= 1)
            {
                rarity = "Easy";
            }
            else if (val <= 2)
            {
                rarity = "Normal";
            }
            else
            {
                rarity = "Hard";
            }

            return rarity;
        }
    }
}
