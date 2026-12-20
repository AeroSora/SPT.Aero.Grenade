using EFT.InputSystem;
using EFT.UI;
using HarmonyLib;

namespace Aero.Grenade.Patches
{
    /// <summary>
    /// While our grenade menu is open, the grenade key belongs to us (tap cycles, hold picks). EFT binds the same key
    /// to ThrowGrenade (press) and PressThrowGrenade (release), and GrenadeSelector.TranslateCommand treats both as
    /// "confirm": it takes the highlighted grenade and closes. That closed the menu on every press, so the tap's
    /// release reopened it on the first entry and the highlight could never move. Both commands are swallowed here
    /// (Block, as the selector does for commands it handles) only while the menu is ours; scrolling and the slot keys
    /// keep their native behaviour.
    /// </summary>
    [HarmonyPatch(typeof(GrenadeSelector), nameof(GrenadeSelector.TranslateCommand))]
    public static class SelectorInputPatch
    {
        [HarmonyPrefix]
        public static bool Prefix(ECommand command, ref InputNode.ETranslateResult __result)
        {
            if (!GrenadeInputManager.MenuOpenedByUs) return true;
            if (command != ECommand.ThrowGrenade && command != ECommand.PressThrowGrenade) return true;

            __result = InputNode.ETranslateResult.Block;
            Diagnostics.Verbose($"Grenade menu: EFT {command} swallowed while our menu is open.");
            return false;
        }
    }
}
