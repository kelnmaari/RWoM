#if RW17
using TorannMagic.ModOptions;

namespace TorannMagic.Reforge
{
    // A process captures once. Constructing a new game or returning to the menu cannot reset it.
    public sealed class StartupConfiguration
    {
        private bool captured;
        public string ActiveMode { get; private set; } = "Classic";
        public bool MultiplayerPresent { get; private set; }
        public bool MultiplayerBlocked { get; private set; }

        public void Capture(Settings settings, bool multiplayer)
        {
            if (captured) return;
            MultiplayerPresent = multiplayer;
            MultiplayerBlocked = multiplayer && settings.requestedReforgeMode == "Reforge";
            ActiveMode = !multiplayer && settings.requestedReforgeMode == "Reforge" ? "Reforge" : "Classic";
            captured = true;
        }
    }

    public static class ProcessStartup
    {
        public static StartupConfiguration Configuration { get; } = new StartupConfiguration();
        public static string ActiveMode => Configuration.ActiveMode;
    }
}
#endif

