#if RW17
using System;
using System.IO;
using System.Runtime.CompilerServices;
using System.Xml;
using HarmonyLib;
using Verse;

namespace TorannMagic.Reforge
{
    // Schema 1 describes only the experimental foundation. It enables no class providers.
    public sealed class CampaignProfile : IExposable
    {
        public int schema = 1;
        public string mode = "Classic";
        public string policy = "foundation-classic-v1";
        public string registration, provider, providerVersion, defContract, scope;
        public void ExposeData()
        {
            Scribe_Values.Look(ref schema, "schema", 0, true);
            Scribe_Values.Look(ref mode, "mode", null, true);
            Scribe_Values.Look(ref policy, "policy", null, true);
            if (schema == 2)
            {
                Scribe_Values.Look(ref registration, "registration", null, true);
                Scribe_Values.Look(ref provider, "provider", null, true);
                Scribe_Values.Look(ref providerVersion, "providerVersion", null, true);
                Scribe_Values.Look(ref defContract, "defContract", null, true);
                Scribe_Values.Look(ref scope, "scope", null, true);
            }
        }
    }

    public sealed class ProfileLoadException : InvalidOperationException
    {
        public ProfileLoadException(string key) : base(key + ": " + CampaignBoundary.RefusalText(key)) { }
    }

    public static class CampaignBoundary
    {
        public static string RefusalText(string key) => key.Translate(ProcessStartup.ActiveMode,
            ProcessStartup.ActiveMode == "Classic" ? "Reforge" : "Classic");

        public const string MarkerName = "TM_ReforgeProfile";
        internal const string PilotScope = "explicit-new-careers-prepaid-scoped-npc-v1";
        static readonly ConditionalWeakTable<Game, CampaignProfile> campaigns = new ConditionalWeakTable<Game, CampaignProfile>();
        internal static string PolicyFor(Game game) => game != null && campaigns.TryGetValue(game, out var value) ? value.policy : "foundation-classic-v1";
        internal static void BeginNewGame(Game game)
        {
            if (game == null) return;
            var value = new CampaignProfile { mode = ProcessStartup.ActiveMode };
            if (FireMageGameplay.Available(out _))
            {
                value.schema = 2; value.policy = FireMageGameplay.PilotPolicy;
                value.registration = FireMageGameplay.RegistrationId; value.provider = FireMageGameplay.ProviderId;
                value.providerVersion = FireMageGameplay.ProviderVersion; value.defContract = FireMageLoadedContract.Fingerprint; value.scope = PilotScope;
            }
            campaigns.Remove(game); campaigns.Add(game, value);
        }
        internal static void CaptureLoaded(Game game, XmlNode node, string mode)
        {
            string error = Validate(node, mode);
            if (error != null) throw new ProfileLoadException(error);
            var marker = node[MarkerName];
            var value = marker == null ? new CampaignProfile { mode = mode } : new CampaignProfile {
                schema = int.Parse(marker["schema"].InnerText), mode = marker["mode"].InnerText, policy = marker["policy"].InnerText,
                registration = marker["registration"]?.InnerText, provider = marker["provider"]?.InnerText,
                providerVersion = marker["providerVersion"]?.InnerText, defContract = marker["defContract"]?.InnerText, scope = marker["scope"]?.InnerText
            };
            if (game != null) { campaigns.Remove(game); campaigns.Add(game, value); }
        }
        internal static void WriteCurrentMarker(Game game, string mode)
        {
            if (game == null || !campaigns.TryGetValue(game, out var marker)) marker = new CampaignProfile { mode = mode };
            Scribe_Deep.Look(ref marker, MarkerName);
        }

        static bool Scalar(XmlNode marker, string label)
        {
            var nodes = marker.SelectNodes(label);
            if (nodes.Count != 1 || nodes[0].Attributes?["IsNull"] != null) return false;
            foreach (XmlNode child in nodes[0].ChildNodes)
                if (child.NodeType == XmlNodeType.Element) return false;
            return true;
        }

        // Pure preflight: XML only. Never invokes pawn/component serializers or writes the file.
        public static string Validate(XmlNode game, string activeMode)
        {
            if (game == null || game.Name != "game") return "TM_ReforgeUnsupported";
            XmlNodeList markers = game.SelectNodes(MarkerName);
            if (markers.Count == 0) return activeMode == "Classic" ? null : "TM_ReforgeLegacyRefused";
            if (markers.Count != 1) return "TM_ReforgeUnsupported";
            XmlNode marker = markers[0];
            if (marker.Attributes?["IsNull"] != null || !Scalar(marker, "schema") || !Scalar(marker, "mode") || !Scalar(marker, "policy")
                || (marker["schema"].InnerText != "1" && marker["schema"].InnerText != "2"))
                return "TM_ReforgeUnsupported";
            if (marker["schema"].InnerText == "1")
            {
                if (marker["policy"].InnerText != "foundation-classic-v1") return "TM_ReforgeUnsupported";
            }
            else
            {
                if (marker["policy"].InnerText != FireMageGameplay.PilotPolicy || marker["mode"].InnerText != "Reforge") return "TM_ReforgeUnsupported";
                foreach (string field in new[] { "registration", "provider", "providerVersion", "defContract", "scope" })
                    if (!Scalar(marker, field)) return "TM_ReforgeUnsupported";
                if (marker["registration"].InnerText != FireMageGameplay.RegistrationId || marker["provider"].InnerText != FireMageGameplay.ProviderId
                    || marker["providerVersion"].InnerText != FireMageGameplay.ProviderVersion || marker["defContract"].InnerText != FireMageLoadedContract.Fingerprint
                    || marker["scope"].InnerText != PilotScope) return "TM_ReforgeUnsupported";
                if (activeMode == "Reforge" && !FireMageGameplay.Available(out _)) return "TM_ReforgeUnsupported";
            }
            string mode = marker["mode"].InnerText;
            if (mode != "Classic" && mode != "Reforge") return "TM_ReforgeUnsupported";
            return mode == activeMode ? null : "TM_ReforgeMismatch";
        }

        public static string InspectFile(string path, string activeMode)
        {
            try
            {
                var doc = new XmlDocument { XmlResolver = null };
                using (var reader = XmlReader.Create(path, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null }))
                    doc.Load(reader);
                if (doc.DocumentElement == null || doc.DocumentElement.Name != "savegame") return "TM_ReforgeUnsupported";
                if (doc.DocumentElement.SelectNodes("game").Count != 1) return "TM_ReforgeUnsupported";
                return Validate(doc.DocumentElement["game"], activeMode);
            }
            catch (IOException) { return "TM_ReforgeUnreadable"; }
            catch (UnauthorizedAccessException) { return "TM_ReforgeUnreadable"; }
            catch (XmlException) { return "TM_ReforgeUnreadable"; }
        }

        public static void WriteMarker(string activeMode)
        {
            var marker = new CampaignProfile { mode = activeMode };
            Scribe_Deep.Look(ref marker, MarkerName);
        }
    }

    // Before LoadGame disposes the current game or queues a replacement. FileInfo delegates here.
    [HarmonyPatch(typeof(GameDataSaveLoader), nameof(GameDataSaveLoader.LoadGame), new[] { typeof(string) })]
    public static class CampaignLoadPatch
    {
        [HarmonyPriority(Priority.First)]
        public static bool Prefix(string saveFileName)
        {
            string error = CampaignBoundary.InspectFile(GenFilePaths.FilePathForSavedGame(saveFileName), ProcessStartup.ActiveMode);
            if (error == null) return true;
            if (Find.WindowStack == null) throw new ProfileLoadException(error);
            Find.WindowStack.Add(new Dialog_MessageBox(CampaignBoundary.RefusalText(error)));
            return false;
        }
    }

    // Also covers direct vanilla calls (including startup/autoload) before new Game()/FillComponents.
    // Multiplayer supplies null and replaces this method; its unsupported startup is disabled.
    [HarmonyPatch(typeof(SavedGameLoaderNow), nameof(SavedGameLoaderNow.LoadGameFromSaveFileNow))]
    public static class CampaignDirectLoadPatch
    {
        [HarmonyPriority(Priority.First)]
        public static void Prefix(string fileName)
        {
            if (fileName == null) return;
            string error = CampaignBoundary.InspectFile(GenFilePaths.FilePathForSavedGame(fileName), ProcessStartup.ActiveMode);
            if (error != null) throw new ProfileLoadException(error);
        }
    }
    // Vanilla and Multiplayer both enter this method before deserializing small components/world/maps.
    // A thrown refusal propagates through SavedGameLoaderNow and its loading event's error handler.
    [HarmonyPatch(typeof(Game), "ExposeSmallComponents")]
    public static class CampaignScribePatch
    {
        [HarmonyPriority(Priority.First)]
        public static void Prefix(Game __instance)
        {
            if (Scribe.mode == LoadSaveMode.Saving)
                CampaignBoundary.WriteCurrentMarker(__instance, ProcessStartup.ActiveMode);
            else if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                string error = CampaignBoundary.Validate(Scribe.loader.curXmlParent, ProcessStartup.ActiveMode);
                if (error != null)
                {
                    Scribe.ForceStop();
                    throw new ProfileLoadException(error);
                }
                CampaignBoundary.CaptureLoaded(__instance, Scribe.loader.curXmlParent, ProcessStartup.ActiveMode);
            }
        }
    }
}
#endif


