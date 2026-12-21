using Il2CppCodeBase.Components.UI;
using PotionVR.Rig;
using UnityEngine;

namespace PotionVR.Hands
{
    /// <summary>
    /// The game's crosshair sits in the middle of the HUD, that is where the head looks, and it shows what the game
    /// targets (grab hand, pour, place...). With aiming on the controller that is misleading: pointing the controller
    /// straight down at a bottle while looking ahead shows the grab icon over whatever is ahead, so the selection seems
    /// to be somewhere else than the laser. Hidden while the controller aims (setting GameCrosshair); the aim ray's dot
    /// shows the target instead, with a gold ring when there is one.
    /// </summary>
    internal static class Crosshair
    {
        static float _next;
        static bool _hidden;

        public static void Tick(float now)
        {
            var hide = !Settings.GameCrosshair && VRRig.DrivesHero;
            if (hide == _hidden && now < _next)
                return;
            _next = now + 1f;
            foreach (var c in Object.FindObjectsByType<CrosshairUpdater>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var group = c.GetComponent<CanvasGroup>();
                if (group == null)
                    group = c.gameObject.AddComponent<CanvasGroup>();
                group.alpha = hide ? 0f : 1f;
            }
            if (hide != _hidden)
                Log.Msg(hide ? "crosshair: the game's centre crosshair is hidden (aiming follows the controller)" : "crosshair: shown");
            _hidden = hide;
        }
    }
}
