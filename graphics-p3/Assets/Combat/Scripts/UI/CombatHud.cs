// Minimal HUD with IMGUI: HP and stamina bars, enemy HP bars, lock-on reticle, recent hit events,
// controls and a debug line.
// Text is Korean, drawn with the font UiText ships (WebGL has no system font fallback for Hangul).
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
        GUIStyle label, center, small, died;
        float deadAt = -1f;

        void Awake() => ring = MakeRing(64, 22f, 29f, 5f);

        void OnGUI()
        {
            if (!player) return;
            UiText.Apply();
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
                    if (!h || h == hp || h.IsDead || body.GetComponent<Combat.AI.EnemyBrain>() || body.GetComponent<MirrorClone>()) continue;   // the enemy gets the boss bar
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
                    GUI.Label(new Rect(254 * k, 56 * k, 400 * k, 24 * k), "<b><color=#8fd8ff>F  공간 베기</color></b>", label);
            }

            // heavy charge: a small bar under the gauges while LMB is held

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
            string target = lockOn && lockOn.IsLocked ? UiText.NameOf(lockOn.Current) : "-";
            string state = $"{player.CurrentState}";
            if (player.Attacker.Busy && (player.CurrentState == PlayerController.State.Attack ||
                                        player.CurrentState == PlayerController.State.JumpAttack))
                state += $" {player.Attacker.Current.name} [{player.Attacker.CurrentPhase}]";
            if (player.IsRunning) state += " (달리기)";
            if (player.IsInvulnerable) state += " <color=#5ee3ff>무적</color>";
            string dbg = UiText.OnOff(HitDebugView.Show);
            GUI.Label(new Rect(24 * k, Screen.height - 70 * k, 1800 * k, 60 * k),
                "WASD 이동   Shift 달리기   Space 구르기   C 점프   좌클릭 약공격   우클릭 강공격\n" +
                $"F 공간 베기   휠 클릭 락온   마우스 휙: 대상 전환   E 안개 관문 입장   H 디버그 ({dbg})   Esc 커서 해제\n" +
                $"상태 {state}   락온 {target}", label);

            EnemyOverlay(k);

            if (player.CurrentState == PlayerController.State.Dead)
            {
                if (deadAt < 0f) deadAt = Time.time;
                YouDied(Time.time - deadAt, k);
            }
            else
            {
                deadAt = -1f;
                if (Cursor.lockState != CursorLockMode.Locked)
                    GUI.Label(new Rect(0, Screen.height * 0.5f - 20 * k, Screen.width, 40 * k), "클릭해서 시작", center);
            }
        }

        // any death (a blow or a fall): a dark band across the screen and a big red YOU DIED fading in
        void YouDied(float t, float k)
        {
            float a = Mathf.Clamp01((t - 0.3f) / 1.2f);
            if (a <= 0f) return;
            float h = 190f * k, y = Screen.height * 0.5f - h / 2f;
            Fill(new Rect(0, y, Screen.width, h), new Color(0f, 0f, 0f, 0.7f * a));
            died ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
            died.fontSize = Mathf.RoundToInt(110 * k);
            GUI.color = new Color(0.72f, 0.08f, 0.06f, a);
            float grow = 1f + 0.06f * Mathf.Clamp01(t / 3f);   // creeps larger, slowly
            float w = Screen.width * grow;
            GUI.Label(new Rect((Screen.width - w) / 2f, y, w, h), "YOU DIED", died);
            GUI.color = Color.white;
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
                    float age = Time.time - e.CalloutTime;   // the pattern it just started, fading out
                    if (age < 2.4f && !string.IsNullOrEmpty(e.Callout))
                    {
                        calloutStyle ??= new GUIStyle(label) { fontStyle = FontStyle.BoldAndItalic, alignment = TextAnchor.UpperRight };
                        calloutStyle.fontSize = Mathf.RoundToInt(20 * k);
                        float a = Mathf.Clamp01((2.4f - age) / 0.6f) * Mathf.Clamp01(age / 0.12f);
                        var cr = new Rect(r.x, r.y - 28 * k, w, 26 * k);
                        GUI.color = new Color(0f, 0f, 0f, 0.75f * a);
                        GUI.Label(new Rect(cr.x + 2, cr.y + 2, cr.width, cr.height), e.Callout, calloutStyle);
                        GUI.color = new Color(1f, 0.82f, 0.35f, a);
                        GUI.Label(cr, e.Callout, calloutStyle);
                        GUI.color = Color.white;
                    }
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

        GUIStyle tagStyle, calloutStyle;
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
