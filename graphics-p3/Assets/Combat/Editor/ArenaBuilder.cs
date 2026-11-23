// Combat > Build Arena Scene: builds Assets/Scenes/Arena.unity from code.
// A flat grassy plain with a grid (so movement reads), six stone pillars (camera collision,
// line-of-sight), the primitive-shape player, the Knight enemy (FSM + behaviour tree), three
// training dummies behind the start (A swings at the player, C patrols), the third-person camera,
// the HUD and the hit/hurt box debug view.
// Re-run it any time; materials are reused, the scene is rebuilt.
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Combat.EditorTools
{
    public static class ArenaBuilder
    {
        const string ROOT = "Assets/Combat";
        const string MAT_DIR = ROOT + "/Materials";
        const string TEX_DIR = ROOT + "/Textures";
        const string OUT_SCENE = "Assets/Scenes/Arena.unity";
        const string LIT = "Universal Render Pipeline/Lit";

        [MenuItem("Combat/Build Arena Scene")]
        static void BuildMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Debug.Log(Build());
        }

        public static string Build()
        {
            int charLayer = EnsureLayer(Layers.CharacterName);
            EnsureLayer(DeathRagdoll.LayerName);   // corpses: ignore characters, camera and line of sight
            Directory.CreateDirectory(MAT_DIR + "/Body");
            Directory.CreateDirectory(MAT_DIR + "/Beast");
            Directory.CreateDirectory(TEX_DIR);
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // ---------------------------------------------------------- sky, sun, fog
            var sky = Mat("Sky", "Skybox/Procedural", Color.white);
            sky.SetFloat("_SunSize", 0.035f);
            sky.SetFloat("_AtmosphereThickness", 0.9f);
            sky.SetFloat("_Exposure", 1.15f);
            sky.SetColor("_GroundColor", Hex("#6b6f5a"));
            RenderSettings.skybox = sky;
            RenderSettings.ambientMode = AmbientMode.Skybox;
            RenderSettings.ambientIntensity = 1f;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = 0.012f;
            RenderSettings.fogColor = Hex("#bfd0dc");

            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.transform.rotation = Quaternion.Euler(48f, -35f, 0f);
            sun.intensity = 1.3f;
            sun.color = new Color(1f, 0.96f, 0.9f);
            sun.shadows = LightShadows.Soft;
            RenderSettings.sun = sun;

            // ---------------------------------------------------------- ground: 200 m plain, one grid tile = 2 m
            var groundMat = Mat("Ground", "Combat/Ground", Color.white);   // lit ground that the space cut can tear open
            groundMat.SetTexture("_BaseMap", GrassTexture(TEX_DIR + "/Grass.png"));
            groundMat.SetTextureScale("_BaseMap", new Vector2(50f, 50f));   // one tile = 4 m
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);   // keeps its MeshCollider to stand on
            ground.name = "Ground";
            ground.transform.localScale = new Vector3(20f, 1f, 20f);
            ground.GetComponent<MeshRenderer>().sharedMaterial = groundMat;

            // ---------------------------------------------------------- pillars
            var stone = Mat("Stone", LIT, Hex("#8a8f96"), 0.15f);
            var env = new GameObject("Environment").transform;
            ground.transform.SetParent(env, true);
            for (int i = 0; i < 6; i++)
            {
                float a = (i * 60f + 30f) * Mathf.Deg2Rad;
                var p = GameObject.CreatePrimitive(PrimitiveType.Cube);
                p.name = "Pillar " + (i + 1);
                p.transform.SetParent(env, false);
                p.transform.localPosition = new Vector3(Mathf.Sin(a) * 14f, 2f, Mathf.Cos(a) * 14f);
                p.transform.localScale = new Vector3(1.2f, 4f, 1.2f);
                p.GetComponent<MeshRenderer>().sharedMaterial = stone;
            }

            // ---------------------------------------------------------- player
            var player = new GameObject("Player") { layer = charLayer };
            var cc = player.AddComponent<CharacterController>();
            cc.height = 1.8f;
            cc.radius = 0.35f;
            cc.center = new Vector3(0f, 0.9f, 0f);
            cc.stepOffset = 0.3f;
            cc.skinWidth = 0.03f;
            var playerRig = PrimitiveBody.Build(player.transform, Palette("Player",
                head: "#E8B98C", visor: "#1E1E24", neck: "#CFA27A", chest: "#3B6FD6", pelvis: "#22324F",
                upperArm: "#6C98F0", forearm: "#2B4F9E", hand: "#E0AF82", thigh: "#3A3F4B", shin: "#5C6373", foot: "#1C1C1C"),
                bladeLength: 1.65f, bladeWidth: 0.095f);   // a greatsword
            player.AddComponent<Health>().maxHp = 100f;
            var playerAtk = player.AddComponent<MeleeAttacker>();
            playerAtk.hitboxes = new[] { Blade(playerRig, 1.65f, 0.07f) };
            playerAtk.speed = 1.35f;   // player swings 35 % faster than the listed timings
            var anim = player.AddComponent<BodyAnimator>();
            player.AddComponent<ActiveRagdoll>();   // loose, physical-feeling motion (includes the hit flinch)
            player.AddComponent<PhysicalLegs>();    // planted feet, balance stepping, pelvis on the legs, leg IK
            player.AddComponent<DeathRagdoll>();
            var pc = player.AddComponent<PlayerController>();
            pc.combo = new[] { AttackLibrary.PlayerSlash1(), AttackLibrary.PlayerSlash2() };
            pc.heavyCombo = new[] { AttackLibrary.PlayerHeavy() };
            var lockOn = player.AddComponent<LockOnSystem>();
            player.AddComponent<HitFlashBody>();
            Trail(player, new Color(0.7f, 1.0f, 1.6f, 1f));

            // ---------------------------------------------------------- boss 1: the Knight, 14 m ahead (notices the player at 12 m)
            Knight(new Vector3(0f, 0f, 14f), 180f, Palette("Knight",
                head: "#3C3F46", visor: "#FF2A2A", neck: "#2A2C31", chest: "#4B4F5A", pelvis: "#2A2C31",
                upperArm: "#6A707E", forearm: "#3C3F46", hand: "#2A2C31", thigh: "#3C3F46", shin: "#6A707E", foot: "#1C1C1C"), charLayer);

            // ---------------------------------------------------------- boss 2: the monster, in a ring of boulders 36 m behind the start
            var rock = Mat("Rock", LIT, Hex("#6F6A63"), 0.1f);
            var lair = new GameObject("Lair").transform;
            lair.SetParent(env, false);
            for (int i = 0; i < 8; i++)
            {
                float ang = (i * 45f + 20f) * Mathf.Deg2Rad;
                var b = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                b.name = "Boulder " + (i + 1);
                b.transform.SetParent(lair, false);
                b.transform.localPosition = new Vector3(Mathf.Sin(ang) * 21f, 0.6f, -36f + Mathf.Cos(ang) * 21f);
                b.transform.localScale = new Vector3(3.2f + (i % 3) * 0.7f, 2.4f + (i % 2) * 0.8f, 2.8f + (i % 4) * 0.4f);
                b.transform.localRotation = Quaternion.Euler(0f, i * 37f, 0f);
                b.GetComponent<MeshRenderer>().sharedMaterial = rock;
            }
            Beast(new Vector3(0f, 0f, -36f), 0f, charLayer);

            // ---------------------------------------------------------- practice corner behind the start
            var dummyPal = Palette("Dummy",
                head: "#9AA0A6", visor: "#FF6A1F", neck: "#6E6E6E", chest: "#B33A3A", pelvis: "#3A1F1F",
                upperArm: "#D9675F", forearm: "#7A2B2B", hand: "#4A4A4A", thigh: "#3A2E2E", shin: "#5E4646", foot: "#1C1C1C");
            var dummies = new GameObject("Dummies").transform;
            var swinger = Dummy("Dummy A (swings)", new Vector3(-8f, 0f, -4f), 90f, dummyPal, charLayer, dummies).GetComponent<TrainingDummy>();
            swinger.attacks = true;                       // slow slam at the player: practise rolling through it
            swinger.attack = AttackLibrary.OverheadSlam();
            Dummy("Dummy B", new Vector3(-8f, 0f, -8f), 60f, dummyPal, charLayer, dummies);
            var c = Dummy("Dummy C (patrol)", new Vector3(7f, 0f, -4f), 180f, dummyPal, charLayer, dummies);
            var patrol = c.AddComponent<PatrolMover>();
            patrol.pointA = new Vector3(7f, 0f, -4f);
            patrol.pointB = new Vector3(7f, 0f, -11f);

            // ---------------------------------------------------------- camera
            var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
            var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 55f;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 400f;
            cam.clearFlags = CameraClearFlags.Skybox;
            camGo.AddComponent<AudioListener>();
            var camData = cam.GetUniversalAdditionalCameraData();
            camData.renderPostProcessing = true;
            camData.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;

            var post = new GameObject("PostProcess").AddComponent<Volume>();
            post.isGlobal = true;
            post.sharedProfile = Profile("ArenaLook", p =>
            {
                p.Add<Tonemapping>(true).mode.Override(TonemappingMode.ACES);
                var bloom = p.Add<Bloom>(true);
                bloom.threshold.Override(1.0f);
                bloom.intensity.Override(0.8f);
                bloom.scatter.Override(0.65f);
                var vig = p.Add<Vignette>(true);
                vig.intensity.Override(0.24f);
                vig.smoothness.Override(0.45f);
                var grade = p.Add<ColorAdjustments>(true);
                grade.postExposure.Override(0.2f);
                grade.contrast.Override(14f);
                grade.saturation.Override(4f);
                p.Add<WhiteBalance>(true).temperature.Override(8f);
            });
            var skillVol = new GameObject("SkillPostProcess").AddComponent<Volume>();
            skillVol.isGlobal = true;
            skillVol.priority = 10f;
            skillVol.weight = 0f;
            skillVol.sharedProfile = Profile("SpaceCutLook", p =>
            {
                var grade = p.Add<ColorAdjustments>(true);
                grade.saturation.Override(-80f);
                grade.contrast.Override(35f);
                grade.colorFilter.Override(new Color(0.85f, 0.92f, 1.08f));
                var vig = p.Add<Vignette>(true);
                vig.intensity.Override(0.5f);
                vig.color.Override(new Color(0.02f, 0.03f, 0.08f));
                p.Add<ChromaticAberration>(true).intensity.Override(0.6f);
                p.Add<LensDistortion>(true).intensity.Override(-0.22f);
                p.Add<Bloom>(true).intensity.Override(2.0f);
            });
            var rot = Quaternion.Euler(12f, 0f, 0f);
            camGo.transform.SetPositionAndRotation(new Vector3(0f, 1.55f, 0f) + rot * Vector3.back * 4.5f, rot);
            var tpc = camGo.AddComponent<ThirdPersonCamera>();
            tpc.target = player.transform;
            tpc.lockOn = lockOn;

            pc.cam = tpc;
            pc.lockOn = lockOn;
            pc.anim = anim;
            lockOn.cam = tpc;

            // ---------------------------------------------------------- game + HUD
            var game = new GameObject("Game");
            game.AddComponent<ArenaGame>();
            game.AddComponent<HitStop>();
            var lineMat = Mat("DebugLines", "Combat/DebugLines", Color.white);
            var debugView = game.AddComponent<HitDebugView>();
            debugView.lineMaterial = lineMat;
            game.AddComponent<TelegraphView>().material = lineMat;   // ground warnings while bosses wind up
            var hud = game.AddComponent<CombatHud>();
            hud.player = pc;
            hud.lockOn = lockOn;
            hud.cam = cam;
            hud.debugView = debugView;

            // ---------------------------------------------------------- effects: hits, sky, ground cuts, screen cut
            var fxAdd = Mat("FxAdditive", "Combat/Particle", Color.white);
            fxAdd.SetFloat("_SrcBlend", (float)BlendMode.One);
            fxAdd.SetFloat("_DstBlend", (float)BlendMode.One);
            fxAdd.SetColor("_Tint", new Color(2.5f, 2.5f, 2.5f, 1f));
            var fxAlpha = Mat("FxAlpha", "Combat/Particle", Color.white);
            fxAlpha.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            fxAlpha.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            fxAlpha.SetColor("_Tint", Color.white);
            var fx = game.AddComponent<CombatFx>();
            fx.additive = fxAdd;
            fx.alphaBlend = fxAlpha;

            var cloudField = new GameObject("Clouds").AddComponent<CloudField>();
            var cloudMat = Mat("Cloud", "Combat/Cloud", Color.white);
            cloudMat.SetColor("_HorizonColor", Hex("#c4d3df"));
            cloudField.material = cloudMat;

            var cracks = game.AddComponent<GroundCracks>();
            cracks.trenchMaterial = Mat("Fissure", "Combat/Fissure", Color.white);
            cracks.debrisMaterial = Mat("Debris", LIT, Hex("#4A3F35"), 0.05f);

            var screenCut = game.AddComponent<ScreenCut>();
            screenCut.material = Mat("ScreenCut", "Hidden/Combat/ScreenCut", Color.white);
            screenCut.cam = cam;

            var skill = player.AddComponent<SpaceCutSkill>();
            skill.attack = AttackLibrary.PlayerSpaceCut();
            skill.cam = tpc;
            skill.cracks = cracks;
            skill.clouds = cloudField;
            skill.screen = screenCut;
            skill.skillVolume = skillVol;

            // player animation as .anim clips played by an Animator (baked from the code animation);
            // the active ragdoll and physical legs run on top of the clip pose
            var playerAnimator = player.AddComponent<Animator>();
            var playerAttacks = new List<AttackData>(pc.combo);
            playerAttacks.AddRange(pc.heavyCombo);
            playerAttacks.Add(pc.jumpAttack);
            playerAttacks.Add(skill.attack);
            playerAnimator.runtimeAnimatorController = PlayerClipBaker.Bake(player, playerAttacks);
            playerAnimator.applyRootMotion = false;
            anim.clipAnimator = playerAnimator;
            anim.useClips = true;

            DynamicGI.UpdateEnvironment();
            EditorSceneManager.SaveScene(scene, OUT_SCENE);

            // arena first in the build, other scenes kept as they were
            var list = new List<EditorBuildSettingsScene> { new(OUT_SCENE, true) };
            foreach (var s in EditorBuildSettings.scenes) if (s.path != OUT_SCENE) list.Add(s);
            EditorBuildSettings.scenes = list.ToArray();
            AssetDatabase.SaveAssets();
            return $"built {OUT_SCENE} (Character layer = {charLayer})";
        }

        // ---------------------------------------------------------------- helpers
        static GameObject Dummy(string name, Vector3 pos, float yaw, BodyPalette pal, int layer, Transform parent)
        {
            const float scale = 1.15f;
            var go = new GameObject(name) { layer = layer };
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
            var col = go.AddComponent<CapsuleCollider>();   // blocks the player's CharacterController
            col.height = 1.8f * scale;
            col.radius = 0.35f * scale;
            col.center = new Vector3(0f, 0.9f * scale, 0f);
            var rig = PrimitiveBody.Build(go.transform, pal, scale);
            go.AddComponent<Health>().maxHp = 120f;
            go.AddComponent<MeleeAttacker>().hitboxes = new[] { Blade(rig, 0.86f, 0.05f) };
            go.AddComponent<BodyAnimator>();
            go.AddComponent<HitFlinch>();
            go.AddComponent<DeathRagdoll>();
            go.AddComponent<TrainingDummy>();
            go.AddComponent<HitFlashBody>();
            AddLockPoint(go, rig);
            return go;
        }

        static AI.KnightBrain Knight(Vector3 pos, float yaw, BodyPalette pal, int layer)
        {
            const float scale = 1.25f;
            var go = new GameObject("Knight") { layer = layer };
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
            var cc = go.AddComponent<CharacterController>();
            cc.height = 1.8f * scale;
            cc.radius = 0.35f * scale;
            cc.center = new Vector3(0f, 0.9f * scale, 0f);
            cc.stepOffset = 0.3f;
            cc.skinWidth = 0.03f;
            var rig = PrimitiveBody.Build(go.transform, pal, scale, bladeLength: 1.05f, bladeWidth: 0.07f);
            go.AddComponent<Health>().maxHp = 300f;
            go.AddComponent<MeleeAttacker>().hitboxes = new[] { Blade(rig, 1.05f, 0.06f) };
            go.AddComponent<BodyAnimator>();
            go.AddComponent<HitFlinch>();
            go.AddComponent<DeathRagdoll>().reviveAtBody = false;   // respawns at its spawn point
            go.AddComponent<WindupFlash>().glow = new[] { rig[Bone.Head].Find("Visor").GetComponent<Renderer>() };
            go.AddComponent<HitFlashBody>();
            Trail(go, new Color(1.6f, 0.45f, 0.2f, 1f));
            AddLockPoint(go, rig);
            var brain = go.AddComponent<AI.KnightBrain>();
            brain.displayName = "Knight";
            brain.combo = AttackLibrary.EnemyCombo();
            brain.delayedSlam = AttackLibrary.EnemyDelayedSlam();
            brain.lungeSlash = AttackLibrary.EnemyLungeSlash();
            brain.quickJab = AttackLibrary.EnemyQuickJab();
            return brain;
        }

        // the sword blade as a hitbox: from just past the guard to the tip, in socket space
        static Hitbox Blade(BodyRig rig, float length, float radius) =>
            new("Blade", rig.weaponSocket, new Vector3(0f, 0f, PrimitiveBody.BladeStart + 0.02f),
                new Vector3(0f, 0f, PrimitiveBody.BladeStart + length), radius);

        static AI.BeastBrain Beast(Vector3 pos, float yaw, int layer)
        {
            var go = new GameObject("Gravemaw") { layer = layer };
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
            var cc = go.AddComponent<CharacterController>();
            cc.height = 3.0f;
            cc.radius = 1.3f;
            cc.center = new Vector3(0f, 1.5f, 0f);
            cc.stepOffset = 0.4f;
            cc.skinWidth = 0.05f;
            Material B(string n, string hex, float smooth = 0.2f) => Mat("Beast/" + n, LIT, Hex(hex), smooth);
            var pal = new BeastPalette
            {
                main = B("Main", "#4A3B35"), dark = B("Dark", "#3B2E29"), belly = B("Belly", "#7A6A58"), head = B("Head", "#55443C"),
                jaw = B("Jaw", "#3B2E29"), spikes = B("Spikes", "#2A2422", 0.4f), horn = B("Horn", "#D8CFB8", 0.5f),
                claw = B("Claw", "#E6DFCC", 0.5f), teeth = B("Teeth", "#F2EBD8", 0.6f), eye = B("Eye", "#FF7A1A", 0.9f),
            };
            var rig = BeastBody.Build(go.transform, pal);
            go.AddComponent<Health>().maxHp = 600f;
            go.AddComponent<MeleeAttacker>().hitboxes = BeastBody.Hitboxes(rig, go.transform);
            go.AddComponent<BeastAnimator>();
            go.AddComponent<HitFlashBody>();
            var flash = go.AddComponent<WindupFlash>();
            flash.glow = rig.eyes;
            flash.grow = 1.6f;

            var point = new GameObject("LockPoint") { layer = layer }.transform;
            point.SetParent(rig[BeastPart.Torso], false);
            point.localPosition = new Vector3(0f, 0.3f, 1.0f);
            var target = go.AddComponent<LockOnTarget>();
            target.point = point;
            target.cameraDistanceBonus = 2.5f;

            var brain = go.AddComponent<AI.BeastBrain>();
            brain.displayName = "Gravemaw";
            brain.noticeRange = 16f;
            brain.giveUpRange = 35f;
            brain.walkSpeed = 2.0f;
            brain.jogSpeed = 4.2f;
            brain.turnSpeed = 110f;
            brain.trackSpeed = 80f;
            brain.lungeStopDistance = 2.0f;
            brain.maxPoise = 220f;
            brain.staggerTime = 1.8f;
            brain.staggerPush = 0.4f;
            brain.respawnDelay = 8f;
            brain.swipeR = BeastAttacks.SwipeR();
            brain.swipeL = BeastAttacks.SwipeL();
            brain.crush = BeastAttacks.Crush();
            brain.bite = BeastAttacks.Bite();
            brain.groundPound = BeastAttacks.GroundPound();
            brain.tailSweep = BeastAttacks.TailSweep();
            brain.leapSlam = BeastAttacks.LeapSlam();
            brain.charge = BeastAttacks.Charge();
            brain.roar = BeastAttacks.Roar();
            return brain;
        }

        static void AddLockPoint(GameObject go, BodyRig rig)
        {
            var point = new GameObject("LockPoint") { layer = go.layer }.transform;   // chest, moves with the body
            point.SetParent(rig[Bone.Spine], false);
            point.localPosition = new Vector3(0f, 0.25f, 0f);
            go.AddComponent<LockOnTarget>().point = point;
        }

        static BodyPalette Palette(string prefix, string head, string visor, string neck, string chest, string pelvis,
                                   string upperArm, string forearm, string hand, string thigh, string shin, string foot)
        {
            Material M(string part, string hex) => Mat($"Body/{prefix}_{part}", LIT, Hex(hex));
            var blade = Mat("Body/Sword_Blade", LIT, Hex("#CFD6DE"), 0.75f);
            blade.SetFloat("_Metallic", 0.9f);
            var guard = Mat("Body/Sword_Guard", LIT, Hex("#B08D3C"), 0.6f);
            guard.SetFloat("_Metallic", 0.8f);
            return new BodyPalette
            {
                head = M("Head", head), visor = M("Visor", visor), neck = M("Neck", neck), chest = M("Chest", chest),
                pelvis = M("Pelvis", pelvis), upperArm = M("UpperArm", upperArm), forearm = M("Forearm", forearm),
                hand = M("Hand", hand), thigh = M("Thigh", thigh), shin = M("Shin", shin), foot = M("Foot", foot),
                blade = blade, guard = guard, grip = Mat("Body/Sword_Grip", LIT, Hex("#5A3A22")),
            };
        }

        static Material Mat(string name, string shader, Color color, float smoothness = 0.25f)
        {
            string path = $"{MAT_DIR}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(Shader.Find(shader));
                AssetDatabase.CreateAsset(m, path);
            }
            else if (m.shader == null || m.shader.name != shader) m.shader = Shader.Find(shader);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
            EditorUtility.SetDirty(m);
            return m;
        }

        static void Trail(GameObject go, Color color)
        {
            var mat = Mat("Trail", "Combat/Particle", Color.white);
            mat.SetFloat("_SrcBlend", (float)BlendMode.One);
            mat.SetFloat("_DstBlend", (float)BlendMode.One);
            var t = go.AddComponent<WeaponTrail>();
            t.attacker = go.GetComponent<MeleeAttacker>();
            t.material = mat;
            t.color = color;
        }

        static VolumeProfile Profile(string name, System.Action<VolumeProfile> fill)
        {
            Directory.CreateDirectory(ROOT + "/Settings");
            string path = $"{ROOT}/Settings/{name}.asset";
            if (AssetDatabase.LoadAssetAtPath<VolumeProfile>(path)) AssetDatabase.DeleteAsset(path);
            var p = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(p, path);
            fill(p);
            foreach (var c in p.components) AssetDatabase.AddObjectToAsset(c, p);
            EditorUtility.SetDirty(p);
            AssetDatabase.SaveAssets();
            return p;
        }

        // 512 px = one 4 m tile of grass: tileable value noise in a few greens with dry patches,
        // speckles, and a faint line every 2 m so movement still reads
        static Texture2D GrassTexture(string path)
        {
            const int N = 512;
            var tex = new Texture2D(N, N, TextureFormat.RGB24, false);
            var px = new Color[N * N];
            Color deep = Hex("#5E8A47"), mid = Hex("#77A057"), light = Hex("#8FB565"), dry = Hex("#A3A060"), line = Hex("#5F7F4A");
            // noise that wraps at the tile edge: blend four shifted copies
            float Tile(float x, float y, float s)
            {
                float u = x / N, v = y / N;
                float a = Mathf.PerlinNoise(x * s, y * s), b = Mathf.PerlinNoise((x - N) * s, y * s);
                float c = Mathf.PerlinNoise(x * s, (y - N) * s), d = Mathf.PerlinNoise((x - N) * s, (y - N) * s);
                return Mathf.Lerp(Mathf.Lerp(a, b, u), Mathf.Lerp(c, d, u), v);
            }
            var rnd = new System.Random(3);
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float big = Tile(x, y, 0.012f), mids = Tile(x + 100, y + 50, 0.045f), fine = Tile(x + 7, y + 300, 0.18f);
                    float g = big * 0.5f + mids * 0.35f + fine * 0.15f;
                    Color c = g < 0.5f ? Color.Lerp(deep, mid, g * 2f) : Color.Lerp(mid, light, (g - 0.5f) * 2f);
                    c = Color.Lerp(c, dry, Mathf.SmoothStep(0f, 1f, (Tile(x + 900, y + 900, 0.008f) - 0.55f) * 4f) * 0.6f);
                    if (rnd.NextDouble() < 0.02) c *= 0.82f;                        // speckles: tiny shadows between blades
                    if (x % 256 < 2 || y % 256 < 2) c = Color.Lerp(c, line, 0.45f);  // faint 2 m grid
                    px[y * N + x] = c;
                }
            tex.SetPixels(px);
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.wrapMode = TextureWrapMode.Repeat;
            imp.filterMode = FilterMode.Trilinear;
            imp.anisoLevel = 8;
            imp.mipmapEnabled = true;
            imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        // 256 px = one 2 m tile: a 1 m checker in two close greens, a darker line on the tile edge
        static Texture2D GridTexture(string path)
        {
            const int N = 256;
            var tex = new Texture2D(N, N, TextureFormat.RGB24, false);
            Color a = Hex("#86A86F"), b = Hex("#7EA067"), line = Hex("#62824F");
            var px = new Color[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                    px[y * N + x] = x < 3 || y < 3 ? line : ((x / 128 + y / 128) % 2 == 0 ? a : b);
            tex.SetPixels(px);
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.wrapMode = TextureWrapMode.Repeat;
            imp.filterMode = FilterMode.Trilinear;
            imp.anisoLevel = 8;
            imp.mipmapEnabled = true;
            imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        // name a free user layer (8..30; 31 is used by the Town minimap icons)
        static int EnsureLayer(string name)
        {
            int existing = LayerMask.NameToLayer(name);
            if (existing >= 0) return existing;
            var tagManager = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
            var layers = tagManager.FindProperty("layers");
            for (int i = 8; i <= 30; i++)
            {
                var p = layers.GetArrayElementAtIndex(i);
                if (!string.IsNullOrEmpty(p.stringValue)) continue;
                p.stringValue = name;
                tagManager.ApplyModifiedProperties();
                return i;
            }
            throw new System.InvalidOperationException("no free layer for " + name);
        }

        static Color Hex(string hex) => ColorUtility.TryParseHtmlString(hex, out var c) ? c : Color.magenta;
    }
}
