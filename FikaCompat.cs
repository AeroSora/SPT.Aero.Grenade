using System;
using EFT;

namespace Aero.Grenade
{
    /// <summary>
    /// Fika integration state. <see cref="Active"/> is true only when Fika is installed and Aero.Grenade.Fika.dll started;
    /// that assembly fills <see cref="SendCook"/>, which stays null otherwise.
    /// </summary>
    public static class FikaCompat
    {
        public const string FIKA_GUID = "com.fika.core";
        public const string SYNC_ASSEMBLY = "Aero.Grenade.Fika.dll";
        public const string SYNC_ENTRY = "Aero.Grenade.Fika.FikaCookNetwork";

        public static bool Active;

        /// <summary>Sends the local player's cook time to the Fika host before a throw.</summary>
        public static Action<Player.BaseGrenadeHandsController, float> SendCook;
    }
}
