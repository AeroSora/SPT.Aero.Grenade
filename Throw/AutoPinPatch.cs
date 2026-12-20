using EFT;
using HarmonyLib;

namespace Aero.Grenade.Patches
{
    using Ctrl = Player.GrenadeHandsController;

    /// <summary>
    /// Auto-pin: when an enhanced grenade reaches the ready state (Idling.Start,
    /// fired after deploy), pull the pin visually and hold overhead by setting
    /// SetGrenadeFire(Hold) directly — WITHOUT changing the operation. The operation
    /// stays in Idling, which is still direction-selectable, so both LMB (high)
    /// and RMB (low) throws remain available from the pinned-and-held pose.
    ///
    /// Also flags the throw driver that the grenade is ready to be thrown.
    /// Vanilla (tap) is untouched — gated on EnhancedArmed.
    /// </summary>
    [HarmonyPatch(typeof(Ctrl.Idling), "Start", new System.Type[0])]
    public static class AutoPinPatch
    {
        [HarmonyPostfix]
        public static void Postfix(object __instance)
        {
            if (!GrenadeInputManager.EnhancedArmed) return;

            var controller = GrenadeAnim.GetController(__instance);
            if (controller == null || !GrenadeAnim.IsLocal(controller)) return;

            // Mode decides whether to auto-throw on reaching ready.
            var mode = Plugin.Cfg.Mode.Value;
            GrenadeThrowDriver.AutoThrowPending =
                mode == ThrowMode.QuickThrow ||
                (mode == ThrowMode.Hybrid && GrenadeInputManager.KeyIsHeld);

            Diagnostics.Verbose($"Ready reached. Mode={mode}, KeyHeld={GrenadeInputManager.KeyIsHeld}, autoThrow={GrenadeThrowDriver.AutoThrowPending}.");

            // No-pin grenades (RDG paper-strip) have no stable "held after pin pulled" pose —
            // holding them in EGrenadeFire.Hold loops the strip-pull→throw clip. Leave them at the
            // un-activated ready; LMB/RMB then pulls the strip and throws in one motion.
            if (Plugin.Cfg.AutoPullPin.Value && !GrenadeAnim.NoPin(controller))
            {
                if (controller.IsInventoryOpen())
                {
                    Diagnostics.Verbose("Auto pull-pin skipped: inventory open (InventoryHoldPatch holds on close).");
                }
                else
                {
                    controller.FirearmsAnimator?.SetGrenadeFire(FirearmsAnimator.EGrenadeFire.Hold);
                    Diagnostics.Verbose("Auto pull-pin: holding overhead (operation stays selectable).");
                }
            }
        }
    }
}
