using CustomMenuMusic.Configuration;
using HarmonyLib;

namespace CustomMenuMusic.Harmony
{
    [HarmonyPatch(typeof(SongPreviewPlayerPauseOnInputFocusLost), nameof(SongPreviewPlayerPauseOnInputFocusLost.HandleSystemStateChange))]
    public class SongPreviewPlayerPauseOnInputFocusLostHandleSystemStateChangePatch
    {
        public static bool Prefix(XRSystemEventType eventType)
        {
            return eventType != XRSystemEventType.InputFocusLost || !PluginConfig.Instance.GrobalActiveSound;
        }
    }
}
