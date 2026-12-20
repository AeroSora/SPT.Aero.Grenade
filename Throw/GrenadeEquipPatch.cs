using Comfort.Common;
using EFT;
using EFT.InventoryLogic;
using HarmonyLib;

namespace Aero.Grenade.Patches
{
    /// <summary>
    /// Suppresses the vanilla grenade equip on a tap when we own the grenade key (menu mode).
    ///
    /// We hook <c>Player.TryProceed(Item, Callback&lt;IHandsController&gt;, bool)</c> — the
    /// equip TRIGGER that dispatches to Proceed for a EFT.InventoryLogic.ThrowWeap.
    /// Why here and not Proceed: on Fika the player overrides <c>Proceed</c> (the live
    /// controller is <c>FikaClientGrenadeController</c>), so a base-Player.Proceed patch never
    /// fires. <c>TryProceed</c> is non-virtual base Player, so it runs on Fika and SP alike.
    /// And our own enhanced equip goes SetInHands→Proceed (NOT TryProceed), so it's never
    /// affected — we only ever block EFT's vanilla key-tap equip.
    /// </summary>
    [HarmonyPatch(typeof(Player), nameof(Player.TryProceed),
        new[] { typeof(Item), typeof(Callback<IHandsController>), typeof(bool) })]
    public static class GrenadeEquipPatch
    {
        [HarmonyPrefix]
        public static bool Prefix(Player __instance, Item item)
        {
            if (!__instance.IsYourPlayer) return true;

            // One-shot window set ONLY by an in-raid number-key menu pick: the same keypress also
            // fires EFT's quick-slot weapon equip — swallow it so the number only picks the grenade.
            // Our enhanced grenade equip uses SetInHands→Proceed (not TryProceed): never affected.
            if (GrenadeInputManager.ShouldBlockAllEquip())
            {
                Diagnostics.Verbose($"Swallowed equip '{item?.ShortName}' (number-key grenade pick).");
                return false;
            }

            if (!(item is EFT.InventoryLogic.ThrowWeap throwWeap)) return true;   // only grenades

            GrenadeInputManager.RememberSelected(throwWeap);

            if (GrenadeInputManager.ShouldBlockGrenadeEquip())
            {
                Diagnostics.Verbose("Swallowed vanilla grenade equip (menu mode owns the key).");
                return false;
            }
            return true;
        }
    }
}
