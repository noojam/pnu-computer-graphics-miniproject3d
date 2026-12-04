// Korean UI text. WebGL builds have no system font fallback, so Hangul needs a font shipped with the
// game: the HUD draws with Noto Sans KR (SIL Open Font License 1.1) from Resources/Fonts.
// Also turns characters and objects into the names the HUD shows.
using UnityEngine;

namespace Combat
{
    public static class UiText
    {
        static Font font;
        static bool loaded;

        public static Font Font
        {
            get
            {
                if (!loaded)
                {
                    loaded = true;
                    font = Resources.Load<Font>("Fonts/NotoSansKR");
                }
                return font;
            }
        }

        /// <summary>Call at the top of OnGUI: every label drawn after it uses the Korean font.</summary>
        public static void Apply()
        {
            var f = Font;
            if (f && GUI.skin.font != f) GUI.skin.font = f;
        }

        /// <summary>The name shown for a character in the hit log and the lock-on line.</summary>
        public static string NameOf(Component c)
        {
            if (!c) return "?";
            var clone = c.GetComponentInParent<MirrorClone>();
            if (clone) return clone.owner ? clone.owner.displayName + "의 분신" : "분신";
            var brain = c.GetComponentInParent<AI.EnemyBrain>();
            if (brain) return brain.displayName;
            if (c.GetComponentInParent<PlayerController>()) return "플레이어";
            if (c.GetComponentInParent<TrainingDummy>()) return "허수아비";
            if (c.GetComponentInParent<FloatingEye>()) return "엿보는 눈";
            return c.gameObject.name;
        }

        public static string OnOff(bool on) => on ? "켬" : "끔";
    }
}
