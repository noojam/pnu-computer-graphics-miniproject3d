// The hub and its four boss rooms: which gate is open, walking through the fog, dying, winning.
//
//   order     rooms unlock one at a time in the listed order (rooms without a boss are skipped);
//             a felled boss stays felled for the rest of the run
//   gate      standing at an open gate shows "E  Enter"; E walks the player through (input taken
//             over for ~1 s), the fog closes behind them and the boss wakes
//   death     the player always comes back at the hub; the boss of the room they died in is reset
//   banner    a felled boss shows a banner ("freed from ..."), then the next gate opens
//   ending    the last boss felled: its banner, then the ending text fades in and the game quits
// Text is Korean, drawn with the font UiText ships, like the HUD.
using System.Collections;
using UnityEngine;

namespace Combat
{
    public class BossProgress : MonoBehaviour
    {
        public PlayerController player;
        [Tooltip("Boss rooms in unlock order")]
        public BossRoom[] rooms = System.Array.Empty<BossRoom>();
        [Tooltip("Where the player comes back after dying")]
        public Transform hubSpawn;
        public float promptDistance = 3.2f;
        public string felledText = "스트레스 해소";

        public int BossCount { get; private set; }
        public int ClearedCount { get; private set; }
        public BossRoom PromptRoom { get; private set; }
        public bool Passing { get; private set; }

        string bannerTitle, bannerSub;
        float bannerAt = -99f;
        float endingAt = -1f;
        GUIStyle endingStyle;

        public const float EndingDelay = 6f, EndingHold = 14f;
        public const string EndingText =
            "당신은 현대인의 모든 스트레스로부터 해방되었습니다.\n\n" +
            "업무 양이 줄고 마감 시간에도 여유를 가지며\n" +
            "걱정과 불안으로부터 자유로워지고\n" +
            "자신을 사랑하는 삶을 살게 됩니다.";

        /// <summary>The line shown when this boss falls.</summary>
        static string FreedFrom(Combat.AI.EnemyBrain boss) => boss switch
        {
            Combat.AI.KnightBrain => "과한 양의 업무로부터 해방되었습니다.",
            Combat.AI.ClockBrain => "마감 시간으로부터 해방되었습니다.",
            Combat.AI.BeastBrain => "걱정과 불안으로부터 해방되었습니다.",
            Combat.AI.MirrorBrain => "자기 혐오로부터 해방되었습니다.",
            _ => boss ? $"{boss.displayName} 격파" : "",
        };

        public bool Ending => endingAt >= 0f;
        const float BannerTime = 4.5f;
        GUIStyle big, sub, mid;

        void Start()
        {
            if (!player) player = FindFirstObjectByType<PlayerController>();
            foreach (var r in rooms)
            {
                if (!r) continue;
                if (r.HasBoss) BossCount++;
                r.Cleared += OnRoomCleared;
            }
            if (player) player.Health.Revived += OnPlayerRevived;
            OpenNext();
        }

        // the first room (in order) whose boss still stands becomes passable
        BossRoom OpenNext()
        {
            foreach (var r in rooms)
            {
                if (!r || !r.HasBoss || r.Current == BossRoom.State.Cleared) continue;
                r.Open();
                return r;
            }
            return null;
        }

        void Update()
        {
            if (!player) return;
            if (Passing) return;

            PromptRoom = null;
            if (player.CurrentState == PlayerController.State.Move && player.IsGrounded)
                foreach (var r in rooms)
                {
                    if (!r || !r.gate || r.Current == BossRoom.State.Cleared) continue;
                    Vector3 d = player.transform.position - r.gate.position;
                    d.y = 0f;
                    // near the doorway, on the hub side of the fog
                    if (d.magnitude < promptDistance && Vector3.Dot(d, r.gate.forward) < 0.2f) { PromptRoom = r; break; }
                }

            if (PromptRoom && PromptRoom.Current == BossRoom.State.Open && CombatInput.InteractPressed)
                StartCoroutine(PassThrough(PromptRoom));
        }

        // walk the player through the fog: a straight line to a point 2.5 m inside the doorway
        IEnumerator PassThrough(BossRoom room)
        {
            Passing = true;
            PromptRoom = null;
            room.BeginPassage();
            if (player.lockOn) player.lockOn.Release();
            Vector3 inward = room.gate.forward;
            inward.y = 0f;
            inward.Normalize();
            Vector3 goal = room.gate.position + inward * 2.6f;
            for (float t = 0f; t < 3f; t += Time.deltaTime)
            {
                Vector3 to = goal - player.transform.position;
                to.y = 0f;
                if (Vector3.Dot(player.transform.position - room.gate.position, inward) > 2.2f ||
                    player.CurrentState == PlayerController.State.Dead) break;
                player.ScriptedMove = to.sqrMagnitude > 1e-4f ? to.normalized : inward;
                yield return null;
            }
            player.ScriptedMove = null;
            // blocked on the way (should not happen): put them inside so the fog can't close on them
            if (player.CurrentState != PlayerController.State.Dead &&
                Vector3.Dot(player.transform.position - room.gate.position, inward) < 1.2f)
                player.Teleport(goal, Quaternion.LookRotation(inward));
            if (player.CurrentState != PlayerController.State.Dead)
            {
                room.EndPassage();
                Banner(room.title, room.boss ? room.boss.displayName : "");
            }
            Passing = false;
        }

        void OnRoomCleared(BossRoom room)
        {
            ClearedCount = 0;
            foreach (var r in rooms) if (r && r.HasBoss && r.Current == BossRoom.State.Cleared) ClearedCount++;
            var next = OpenNext();
            string subText = FreedFrom(room.boss) + (next ? "   -   새로운 관문이 열렸다" : "");
            Banner(felledText, subText, 1.2f);
            if (ClearedCount >= BossCount) StartCoroutine(PlayEnding());
        }

        // every boss felled: the last banner, then the ending text over a dark screen, then quit
        IEnumerator PlayEnding()
        {
            yield return new WaitForSeconds(EndingDelay);
            endingAt = Time.time;
            if (player) player.ScriptedMove = Vector3.zero;   // the fight is over: no more control
            yield return new WaitForSeconds(EndingHold);
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();   // (a web build cannot close its tab: the ending stays on screen)
#endif
        }

        // whatever killed the player, they come back at the hub; the fight they lost starts over
        void OnPlayerRevived()
        {
            if (Ending) return;
            StopAllCoroutines();
            Passing = false;
            player.ScriptedMove = null;
            foreach (var r in rooms) if (r) r.ResetAfterDeath();
            if (hubSpawn) player.Teleport(hubSpawn.position, hubSpawn.rotation);
        }

        void Banner(string title, string subtitle, float delay = 0f)
        {
            bannerTitle = title;
            bannerSub = subtitle;
            bannerAt = Time.time + delay;
        }

        void OnGUI()
        {
            if (!player) return;
            UiText.Apply();
            GUI.depth = -10;   // above the HUD (the ending covers it)
            float k = Mathf.Max(1f, Screen.height / 1080f);
            big ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, richText = true, fontStyle = FontStyle.Bold };
            sub ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, richText = true };
            mid ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.UpperCenter, richText = true };
            big.fontSize = Mathf.RoundToInt(54 * k);
            sub.fontSize = Mathf.RoundToInt(20 * k);
            mid.fontSize = Mathf.RoundToInt(16 * k);

            // where am I, how far along
            string place = "광장";
            foreach (var r in rooms) if (r && r.Contains(player.transform.position)) place = r.title;
            GUI.Label(new Rect(0, 16 * k, Screen.width, 24 * k),
                $"<b>{place}</b>   <color=#d8c48a>보스 {ClearedCount}/{BossCount}</color>", mid);

            // gate prompt
            if (PromptRoom && !Passing)
            {
                string text = PromptRoom.Current switch
                {
                    BossRoom.State.Open => $"<b><color=#ffffff>E</color></b>   안개 속으로 들어가기  -  {PromptRoom.title}",
                    BossRoom.State.Fighting => PromptRoom.title,
                    _ => PromptRoom.HasBoss ? $"<color=#ff8a7a>봉인됨</color>  -  {PromptRoom.title}  (이전 보스를 먼저 쓰러뜨리세요)"
                                            : $"<color=#ff8a7a>봉인됨</color>  -  {PromptRoom.title}  (준비 중)",
                };
                var box = new Rect(Screen.width / 2f - 360 * k, Screen.height * 0.68f, 720 * k, 40 * k);
                Fill(box, new Color(0f, 0f, 0f, 0.55f));
                GUI.Label(box, text, sub);
            }

            // banner: fade in, hold, fade out, on a dark band across the screen
            float age = Time.time - bannerAt;
            if (age >= 0f && age < BannerTime && !string.IsNullOrEmpty(bannerTitle))
            {
                float a = Mathf.Clamp01(age / 0.4f) * Mathf.Clamp01((BannerTime - age) / 0.9f);
                float y = Screen.height * 0.36f;
                Fill(new Rect(0, y, Screen.width, 110 * k), new Color(0f, 0f, 0f, 0.55f * a));
                GUI.color = new Color(1f, 1f, 1f, a);
                GUI.Label(new Rect(0, y + 6 * k, Screen.width, 66 * k), $"<color=#f0d890>{bannerTitle}</color>", big);
                GUI.Label(new Rect(0, y + 70 * k, Screen.width, 30 * k), bannerSub, sub);
                GUI.color = Color.white;
            }

            // ending: fade to black, then the text
            if (Ending)
            {
                float t = Time.time - endingAt;
                Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(0f, 0f, 0f, Mathf.Clamp01(t / 2f)));
                endingStyle ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, richText = true, wordWrap = true };
                endingStyle.fontSize = Mathf.RoundToInt(30 * k);
                GUI.color = new Color(1f, 0.95f, 0.85f, Mathf.Clamp01((t - 1.5f) / 2f));
                GUI.Label(new Rect(Screen.width * 0.1f, 0, Screen.width * 0.8f, Screen.height), EndingText, endingStyle);
                GUI.color = Color.white;
            }
        }

        static void Fill(Rect r, Color c)
        {
            GUI.color = c;
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = Color.white;
        }
    }
}
