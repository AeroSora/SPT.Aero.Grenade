using EFT;
using HarmonyLib;

namespace Aero.Grenade.Patches
{
    using Ctrl = Player.GrenadeHandsController;

    /// <summary>
    /// Keeps the auto pull-pin pose in step with the inventory: opening idles the fire
    /// parameter (no pin pulled while the inventory pose is active), closing re-asserts Hold so
    /// the Hands layer runs CLOSE INVENTORY -> FIRE START (the pin pull).
    /// </summary>
    [HarmonyPatch(typeof(Ctrl.Idling), "SetInventoryOpened", new[] { typeof(bool) })]
    public static class InventoryHoldPatch
    {
        private static bool Gate(object inst, out Ctrl controller)
        {
            controller = null;
            if (!GrenadeInputManager.EnhancedArmed) return false;
            controller = GrenadeAnim.GetController(inst);
            if (controller == null || !GrenadeAnim.IsLocal(controller)) return false;
            return Plugin.Cfg.AutoPullPin.Value && !GrenadeAnim.NoPin(controller);
        }

        [HarmonyPrefix]
        public static void Prefix(object __instance, bool __0)
        {
            if (!__0) return;
            if (!Gate(__instance, out var c)) return;
            c.FirearmsAnimator?.SetGrenadeFire(FirearmsAnimator.EGrenadeFire.Idle);
            Diagnostics.Verbose("Inventory opened: grenade fire set to Idle.");
        }

        [HarmonyPostfix]
        public static void Postfix(object __instance, bool __0)
        {
            if (__0) return;
            if (!Gate(__instance, out var c)) return;
            c.FirearmsAnimator?.SetGrenadeFire(FirearmsAnimator.EGrenadeFire.Hold);
            Diagnostics.Verbose("Inventory closed: grenade fire set to Hold.");
        }
    }
}
