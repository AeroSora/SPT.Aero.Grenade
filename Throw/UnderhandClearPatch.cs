using EFT;
using HarmonyLib;

namespace Aero.Grenade.Patches
{
    using Ctrl = Player.GrenadeHandsController;

    /// <summary>
    /// Underhand from either input (our RMB or the game's own aim path): clear the auto-pin's
    /// GrenadeFire Hold before the low-throw animation starts, so the pose is clean.
    /// </summary>
    [HarmonyPatch(typeof(Ctrl.LowThrowOperation), "StartThrowAnimation", new System.Type[0])]
    public static class UnderhandClearPatch
    {
        [HarmonyPrefix]
        public static void Prefix(object __instance)
        {
            if (!GrenadeInputManager.EnhancedArmed) return;
            var controller = GrenadeAnim.GetController(__instance);
            if (controller == null || !GrenadeAnim.IsLocal(controller)) return;
            controller.FirearmsAnimator?.SetGrenadeFire(FirearmsAnimator.EGrenadeFire.Idle);
        }
    }
}
