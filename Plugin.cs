using BepInEx;
using BepInEx.Logging;
using HarmonyLib;

namespace Aero.Grenade
{
    /// <summary>
    /// Wiring only: binds the settings, applies the patches and ticks the per-frame features. Feature folders: Throw
    /// (hold-to-enhance input, throw driver, equip and auto-pin), Animation (speeds, deploy-to-pin cut-in), Cooking
    /// (cook, flash, sound cue, twitch), Menu, Physics (throw strength, fuse time), Fika (cook sync), and, in development
    /// builds only, Arc (trajectory arc) and Dev (diagnostics).
    /// </summary>
    [BepInPlugin(GUID, NAME, VERSION)]
    [BepInDependency(FikaCompat.FIKA_GUID, BepInDependency.DependencyFlags.SoftDependency)]
    public class Plugin : BaseUnityPlugin
    {
        public const string GUID = "aero.grenade";
        public const string NAME = "Aero.Grenade";
        public const string VERSION = "0.2.1";

        public static Plugin Instance { get; private set; }
        public static ManualLogSource Log { get; private set; }
        public static GrenadeConfig Cfg { get; private set; }

        private void Awake()
        {
            Instance = this;
            Log = Logger;
            Cfg = new GrenadeConfig(Config);

            new Harmony(GUID).PatchAll();

            // Fika is detected by plugin id; the cook sync assembly is loaded only when Fika is present.
            FikaCompat.Active = BepInEx.Bootstrap.Chainloader.PluginInfos.ContainsKey(FikaCompat.FIKA_GUID)
                && FikaLoader.Load(System.IO.Path.GetDirectoryName(Info.Location), FikaCompat.SYNC_ASSEMBLY, FikaCompat.SYNC_ENTRY, Log);

            Log.LogInfo($"{NAME} {VERSION} loaded" + (FikaCompat.Active ? " with Fika cook sync" : ""));
        }

        private void Update()
        {
            GrenadeMenu.Prewarm();
            GrenadeInputManager.Tick();
            DeployPinCutIn.Tick();
            GrenadeThrowDriver.Tick();
            GrenadeMenu.TickFade();
            CookTwitch.Tick();
            CookFlash.Tick();
        }

        private void OnGUI()
        {
            Diagnostics.DrawHud();
        }
    }
}
