// Minimal HUD with IMGUI: HP and stamina bars, enemy HP bars, lock-on reticle, recent hit events,
// controls and a debug line.
// Text is English on purpose: WebGL builds have no system font fallback for Korean glyphs.
using UnityEngine;

namespace Combat
{
    public class CombatHud : MonoBehaviour
    {
        public PlayerController player;
        public LockOnSystem lockOn;
        public Camera cam;
        public HitDebugView debugView;

        Texture2D ring;
        SpaceCutSkill skill;
        GUIStyle label, center, small;

        void Awake() => ring = MakeRing(64, 22f, 29f, 5f);

        void OnGUI()
        {
            if (!player) return;
            float k = Mathf.Max(1f, Screen.height / 1080f);
            label ??= new GUIStyle(GUI.skin.label) { richText = true };
            center ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, richText = true };
            small ??= new GUIStyle(GUI.skin.label) { richText = true, alignment = TextAnchor.UpperRight };
            label.fontSize = Mathf.RoundToInt(15 * k);
            small.fontSize = Mathf.RoundToInt(14 * k);
            center.fontSize = Mathf.RoundToInt(22 * k);

            // player HP + stamina
            var hp = player.Health;
            Bar(new Rect(24 * k, 24 * k, 320 * k, 14 * k), hp ? hp.Hp / hp.maxHp : 0f, new Color(0.85f, 0.2f, 0.2f), k);
            Bar(new Rect(24 * k, 46 * k, 2.8f * player.maxStamina * k, 10 * k), player.Stamina / player.maxStamina, new Color(0.35f, 0.8f, 0.35f), k);

            // enemy HP bars above their heads
            if (cam)
                foreach (var body in Hurtboxes.All)
                {
                    var h = body.Health;
                    if (!h || h == hp || h.IsDead || body.GetComponent<Combat.AI.EnemyBrain>()) continue;   // the enemy gets the boss bar
                    Vector3 sp = cam.WorldToScreenPoint(body.transform.position + Vector3.up * body.topHeight);
                    if (sp.z <= 0f || sp.z > 30f) continue;
                    float w = 90f * k;
                    Bar(new Rect(sp.x - w / 2f, Screen.height - sp.y, w, 7f * k), h.Hp / h.maxHp, new Color(0.9f, 0.3f, 0.2f), k);
                }

            // lock-on reticle
            if (lockOn && lockOn.IsLocked && cam)
            {
                Vector3 sp = cam.WorldToScreenPoint(lockOn.Current.Position);
                if (sp.z > 0f)
                {
                    float s = 26f * k;
                    GUI.color = new Color(1f, 1f, 1f, 0.9f);
                    GUI.DrawTexture(new Rect(sp.x - s / 2f, Screen.height - sp.y - s / 2f, s, s), ring);
                    GUI.color = Color.white;
                }
            }

            // focus (skill gauge): pulses when the space cut is ready
            skill ??= player.GetComponent<SpaceCutSkill>();
            if (skill)
            {
                float f = skill.Focus / skill.maxFocus;
                float pulse = skill.Ready ? 0.75f + 0.25f * Mathf.Sin(Time.unscaledTime * 6f) : 1f;
                Bar(new Rect(24 * k, 64 * k, 220 * k, 8 * k), f, new Color(0.35f, 0.7f, 1f) * pulse, k);
                if (skill.Ready)
                    GUI.Label(new Rect(254 * k, 56 * k, 400 * k, 24 * k), "<b><color=#8fd8ff>F  SPACE CUT</color></b>", label);
            }

            // heavy charge: a small bar under the gauges while LMB is held
            if (player.HeavyCharge > 0f)
                Bar(new Rect(24 * k, 80 * k, 120 * k, 6 * k), player.HeavyCharge, new Color(1f, 0.8f, 0.3f), k);

            // recent hit events, newest at the top, fading
            float y = 24f * k;
            for (int i = HitLog.Recent.Count - 1, shown = 0; i >= 0 && shown < 6; i--)
            {
                var e = HitLog.Recent[i];
                float age = Time.time - e.time;
                if (age > 3f) break;
                string colour = e.dodged ? "#5ee3ff" : "#ff7a6a";
                float a = Mathf.Clamp01(3f - age);
                GUI.color = new Color(1f, 1f, 1f, a);
                GUI.Label(new Rect(Screen.width - 724 * k, y, 700 * k, 22 * k), $"<color={colour}>{e.text}</color>", small);
                GUI.color = Color.white;
                y += 20f * k;
                shown++;
            }

            // controls + state
            string target = lockOn && lockOn.IsLocked ? lockOn.Current.name : "-";
            string state = $"{player.CurrentState}";
            if (player.Attacker.Busy && (player.CurrentState == PlayerController.State.Attack ||
                                        player.CurrentState == PlayerController.State.JumpAttack))
                state += $" {player.Attacker.Current.name} [{player.Attacker.CurrentPhase}]";
            if (player.IsRunning) state += " (run)";
            if (player.IsInvulnerable) state += " <color=#5ee3ff>i-frame</color>";
            float speed = new Vector2(player.Velocity.x, player.Velocity.z).magnitude;
            string dbg = HitDebugView.Show ? "on" : "off";
            var muscles = player.GetComponent<ActiveRagdoll>();
            string floppy = muscles && muscles.simulate ? "on" : "off";
            var legs = player.GetComponent<PhysicalLegs>();
            string legInfo = legs ? $"   [ ] legs {legs.legStrength * 100f:0}%" : "";
            var bodyAnim = player.GetComponent<BodyAnimator>();
            if (bodyAnim && bodyAnim.clipAnimator) legInfo += $"   V anim ({(bodyAnim.ClipsActive ? ".anim clips" : "code")})";
            GUI.Label(new Rect(24 * k, Screen.height - 70 * k, 1800 * k, 60 * k),
                "WASD move   Shift run   Ctrl roll   Space jump   LMB light / air slash   Hold LMB or RMB heavy\n" +
                $"F space cut   Q / wheel click lock-on   flick: switch   H debug ({dbg})   G physics body ({floppy}){legInfo}   Esc free cursor\n" +
                $"state {state}   speed {speed:0.0} m/s   lock {target}", label);

            EnemyOverlay(k);

            if (player.CurrentState == PlayerController.State.Dead)
                GUI.Label(new Rect(0, Screen.height * 0.4f, Screen.width, 40 * k), "<color=#ff6a5a>YOU DIED</color>", center);
            else if (Cursor.lockState != CursorLockMode.Locked)
                GUI.Label(new Rect(0, Screen.height * 0.5f - 20 * k, Screen.width, 40 * k), "Click to play", center);
        }

        // boss bar for the enemy that is fighting, and (debug) FSM state + behaviour tree path overhead
        static float TopOf(Component c)
        {
            var hb = c.GetComponent<Hurtboxes>();
            return hb ? hb.topHeight : 2.2f;
        }

        void EnemyOverlay(float k)
        {
            int bars = 0;
            foreach (var e in Combat.AI.EnemyBrain.All)
            {
                bool fighting = e.CurrentState == Combat.AI.EnemyBrain.State.Engage || e.CurrentState == Combat.AI.EnemyBrain.State.Stagger;
                if (fighting)
                {
                    float w = Screen.width * 0.5f;
                    var r = new Rect((Screen.width - w) / 2f, Screen.height - (120 + 52 * bars++) * k, w, 12 * k);   // stacked when both fight
                    GUI.Label(new Rect(r.x, r.y - 26 * k, w, 24 * k), e.displayName, label);
                    Bar(r, e.Health.Hp / e.Health.maxHp, new Color(0.75f, 0.15f, 0.12f), k);
                }

                if (!HitDebugView.Show || !cam) continue;
                Vector3 sp = cam.WorldToScreenPoint(e.transform.position + Vector3.up * (TopOf(e) + 0.55f));
                if (sp.z <= 0f || sp.z > 40f) continue;
                string colour = e.CurrentState switch
                {
                    Combat.AI.EnemyBrain.State.Engage => "#ffd54a",
                    Combat.AI.EnemyBrain.State.Stagger => "#5ee3ff",
                    Combat.AI.EnemyBrain.State.Dead => "#999999",
                    _ => "#ffffff",
                };
                string text = $"<b><color={colour}>{e.CurrentState}</color></b>   poise {e.Poise:0}/{e.maxPoise:0}\n" +
                              (e.CurrentState == Combat.AI.EnemyBrain.State.Engage ? e.TreePath : "");
                var box = new Rect(sp.x - 400 * k, Screen.height - sp.y - 44 * k, 800 * k, 44 * k);
                GUI.color = new Color(0f, 0f, 0f, 0.8f);
                GUI.Label(new Rect(box.x + 1, box.y + 1, box.width, box.height), StripColour(text), LabelStyle);
                GUI.color = Color.white;
                GUI.Label(box, text, LabelStyle);
            }
        }

        GUIStyle tagStyle;
        GUIStyle LabelStyle => tagStyle ??= new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.LowerCenter, richText = true, fontSize = Mathf.RoundToInt(14 * Mathf.Max(1f, Screen.height / 1080f)),
        };

        static string StripColour(string s) => System.Text.RegularExpressions.Regex.Replace(s, "<color=[^>]*>|</color>", "");

        static void Bar(Rect r, float f, Color c, float k)
        {
            Fill(new Rect(r.x - 2 * k, r.y - 2 * k, r.width + 4 * k, r.height + 4 * k), new Color(0f, 0f, 0f, 0.6f));
            Fill(new Rect(r.x, r.y, r.width * Mathf.Clamp01(f), r.height), c);
        }

        static void Fill(Rect r, Color c)
        {
            GUI.color = c;
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = Color.white;
        }

        // white ring with a centre dot, transparent elsewhere
        static Texture2D MakeRing(int n, float inner, float outer, float dot)
        {
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            float c = (n - 1) / 2f;
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float r = Vector2.Distance(new Vector2(x, y), new Vector2(c, c));
                    float a = Mathf.Max(Band(r, inner, outer), Band(r, -1f, dot));
                    px[y * n + x] = new Color32(255, 255, 255, (byte)(a * 255));
                }
            tex.SetPixels32(px);
            tex.Apply();
            return tex;
        }

        // 1 inside [lo, hi], fading out over one pixel at both edges
        static float Band(float r, float lo, float hi) => Mathf.Clamp01(Mathf.Min(r - lo, hi - r) + 0.5f);
    }
}
