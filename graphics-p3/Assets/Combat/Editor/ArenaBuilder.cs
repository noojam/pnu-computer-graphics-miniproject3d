// Combat > Build Arena Scene: builds Assets/Scenes/Arena.unity from code.
// A flat grassy plain with a grid (so movement reads). In the middle the hub: eight stone pillars
// (camera collision, line-of-sight), the primitive-shape player and three training dummies (A swings
// at the player, C patrols). Around it four walled boss rooms, north / east / south / west, each
// entered through a fog gate facing the hub and unlocked one after another (BossProgress):
// north the Knight of Overtime (FSM + behaviour tree), south Worrymaw, east and west not built yet.
// Plus the third-person camera, the HUD and the hit/hurt box debug view.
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
            Directory.CreateDirectory(MAT_DIR + "/Clock");
            Directory.CreateDirectory(MAT_DIR + "/Mirror");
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
            for (int i = 0; i < 8; i++)   // off the four paths to the rooms
            {
                float a = (i * 45f + 22.5f) * Mathf.Deg2Rad;
                var p = GameObject.CreatePrimitive(PrimitiveType.Cube);
                p.name = "Pillar " + (i + 1);
                p.transform.SetParent(env, false);
                p.transform.localPosition = new Vector3(Mathf.Sin(a) * 15f, 2f, Mathf.Cos(a) * 15f);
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

            // ---------------------------------------------------------- boss rooms around the hub
            var fogMat = Mat("FogGate", "Combat/FogGate", Color.white);
            var lampMat = Mat("Lamp", LIT, Hex("#FFD9A0"), 0.5f);
            lampMat.EnableKeyword("_EMISSION");
            lampMat.SetColor("_EmissionColor", new Color(3.2f, 2.2f, 1.2f));
            lampMat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            var roomsRoot = new GameObject("Boss Rooms").transform;
            roomsRoot.SetParent(env, false);

            var knightRoom = Room(roomsRoot, "Room N (Knight)", "Overtime Office", Vector3.forward, Hex("#7E8794"), fogMat, lampMat, stone);
            var knight = Knight(knightRoom.transform.position, 180f, Palette("Knight",   // steel helmet and greaves, a dark suit
                head: "#3C3F46", visor: "#FF2A2A", neck: "#2A2C31", chest: "#262B38", pelvis: "#1C2029",
                upperArm: "#2E3442", forearm: "#262B38", hand: "#2A2C31", thigh: "#262B38", shin: "#6A707E", foot: "#121212"), charLayer);
            knightRoom.boss = knight;

            var clockRoom = Room(roomsRoot, "Room E (Clock)", "Deadline Clock Tower", Vector3.right, Hex("#9A8A68"), fogMat, lampMat, stone);
            var clock = Clock(clockRoom.transform.position, -90f, charLayer);   // faces the gate
            clock.arenaRadius = RoomRadius - 3.5f;
            clockRoom.boss = clock;
            ClockTowerDecor(clockRoom.transform);

            var beastRoom = Room(roomsRoot, "Room S (Worrymaw)", "Den of Worry", Vector3.back, Hex("#6E6476"), fogMat, lampMat, stone);
            var beast = Beast(beastRoom.transform.position, 0f, charLayer);
            beast.arenaRadius = RoomRadius - 3.5f;
            beastRoom.boss = beast;

            var mirrorRoom = Room(roomsRoot, "Room W (Mirror)", "Hall of Mirrors", Vector3.left, Hex("#A9B2BC"), fogMat, lampMat, stone);
            Mat("Wall Hall of Mirrors", LIT, Hex("#A9B2BC"), 0.88f).SetFloat("_Metallic", 0.75f);   // polished walls
            var mirror = Mirror(mirrorRoom.transform.position, 90f, charLayer);   // faces the gate
            mirrorRoom.boss = mirror;
            mirror.wallMirrors = HallOfMirrorsDecor(mirrorRoom.transform);   // it dives in and out of them
            mirror.arenaRadius = RoomRadius - 2.5f;

            var hubSpawn = new GameObject("Hub Spawn").transform;
            hubSpawn.SetParent(env, false);
            hubSpawn.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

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
            var progress = game.AddComponent<BossProgress>();
            progress.player = pc;
            progress.rooms = new[] { knightRoom, clockRoom, beastRoom, mirrorRoom };   // unlock order
            progress.hubSpawn = hubSpawn;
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

            // the Mirror Self's own Space Cut: the same skill and the same show, turned on the player
            // (its brain starts it for free, and uses it to send the player's cut back)
            var mirrorSkill = mirror.gameObject.AddComponent<SpaceCutSkill>();
            mirrorSkill.attack = mirror.mirrorCut;
            mirrorSkill.startFocus = 0f;
            mirrorSkill.damage = mirror.cutDamage;
            mirrorSkill.impact = 2.5f;
            mirrorSkill.cinematicAmount = 0.6f;
            mirrorSkill.cam = tpc;
            mirrorSkill.cracks = cracks;
            mirrorSkill.clouds = cloudField;
            mirrorSkill.screen = screenCut;
            mirrorSkill.skillVolume = skillVol;
            mirror.spaceCut = mirrorSkill;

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
            var lenses = DressKnight(go, rig, pal);
            go.AddComponent<Health>().maxHp = 300f;
            go.AddComponent<MeleeAttacker>().hitboxes = new[]
            {
                Blade(rig, 1.05f, 0.06f),                                                              // AttackLibrary.KnightBlade
                new Hitbox("Stamp shockwave", go.transform, AttackLibrary.KnightStampCentre,
                           AttackLibrary.KnightStampCentre, AttackLibrary.KnightStampRadius),            // KnightStamp
                new Hitbox("Overtime blast", go.transform, new Vector3(0f, 1f, 0f), new Vector3(0f, 1f, 0f),
                           AttackLibrary.KnightBlastRadius),                                             // KnightBlast
            };
            go.AddComponent<BodyAnimator>();
            go.AddComponent<HitFlinch>();
            go.AddComponent<DeathRagdoll>().reviveAtBody = false;   // respawns at its spawn point
            var flash = go.AddComponent<WindupFlash>();
            flash.glow = lenses;
            flash.grow = 1.35f;
            go.AddComponent<HitFlashBody>();
            var shock = go.AddComponent<ShockwaveFx>();
            shock.hitboxes = new[] { AttackLibrary.KnightStamp, AttackLibrary.KnightBlast };
            shock.sealHitbox = AttackLibrary.KnightStamp;            // the approval seal on the ground
            shock.ringColor = new Color(2.4f, 0.7f, 0.45f, 1f);
            Trail(go, new Color(1.6f, 0.45f, 0.2f, 1f));
            AddLockPoint(go, rig);
            go.AddComponent<Projectiles>();
            var brain = go.AddComponent<AI.KnightBrain>();
            brain.displayName = "과로의 기사";
            brain.combo = AttackLibrary.EnemyCombo();
            brain.overtimeCombo = AttackLibrary.EnemyComboOvertime();
            brain.delayedSlam = AttackLibrary.EnemyDelayedSlam();
            brain.lungeSlash = AttackLibrary.EnemyLungeSlash();
            brain.quickJab = AttackLibrary.EnemyQuickJab();
            brain.approvalStamp = AttackLibrary.EnemyApprovalStamp();
            brain.approvalStampQuick = AttackLibrary.EnemyApprovalStamp(quick: true);
            brain.overtime = AttackLibrary.EnemyOvertime();
            brain.memoBarrage = AttackLibrary.KnightMemoBarrage();
            brain.deadlineThrow = AttackLibrary.KnightDeadlineThrow();
            brain.workload = AttackLibrary.KnightWorkload();
            brain.rushJob = new[] { AttackLibrary.KnightRushJob(1), AttackLibrary.KnightRushJob(2), AttackLibrary.KnightRushJob(3) };
            brain.weaponSocket = rig.weaponSocket;
            brain.paperMaterial = Mat("Body/Knight_Paper", LIT, Hex("#F3F1E9"), 0.1f);
            brain.boxMaterial = Mat("Body/Knight_FileBox", LIT, Hex("#A9824F"), 0.15f);
            return brain;
        }

        // The Knight of Overtime's outfit, all primitives on the humanoid's bones (bone space, before the
        // 1.25 body scale): glasses instead of the visor slit (the lenses glow and flash on a windup),
        // a stack of paperwork with a binder clip on the helmet, a white shirt and collar on the suit,
        // a red tie that swings (DanglingTie), an approval stamp in the left hand.
        static Renderer[] DressKnight(GameObject go, BodyRig rig, BodyPalette pal)
        {
            var head = rig[Bone.Head];
            var spine = rig[Bone.Spine];
            var paper = Mat("Body/Knight_Paper", LIT, Hex("#F3F1E9"), 0.1f);
            var shirt = Mat("Body/Knight_Shirt", LIT, Hex("#EDEDF0"), 0.2f);
            var tie = Mat("Body/Knight_Tie", LIT, Hex("#C41E2A"), 0.45f);
            var frame = Mat("Body/Knight_Frame", LIT, Hex("#101014"), 0.6f);
            var wood = Mat("Body/Knight_StampHandle", LIT, Hex("#6B4426"), 0.35f);
            var ink = Mat("Body/Knight_Ink", LIT, Hex("#D01818"), 0.3f);
            var lens = pal.visor;
            lens.EnableKeyword("_EMISSION");
            lens.SetColor("_EmissionColor", new Color(1.6f, 0.1f, 0.08f));
            lens.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            Object.DestroyImmediate(head.Find("Visor").gameObject);

            // glasses: a dark rim behind each glowing lens, a bridge, temples back to the ears
            var lenses = new List<Renderer>();
            var flat = Quaternion.Euler(90f, 0f, 0f);   // cylinder axis -> facing forward
            foreach (float sx in new[] { -1f, 1f })
            {
                PrimitiveBody.Part("Rim", PrimitiveType.Cylinder, head, new Vector3(0.055f * sx, 0.185f, 0.116f), new Vector3(0.098f, 0.004f, 0.098f), frame, flat);
                var l = PrimitiveBody.Part("Lens", PrimitiveType.Cylinder, head, new Vector3(0.055f * sx, 0.185f, 0.121f), new Vector3(0.08f, 0.004f, 0.08f), lens, flat);
                lenses.Add(l.GetComponent<Renderer>());
                PrimitiveBody.Part("Temple", PrimitiveType.Cube, head, new Vector3(0.112f * sx, 0.19f, 0.06f), new Vector3(0.008f, 0.008f, 0.12f), frame);
            }
            PrimitiveBody.Part("Bridge", PrimitiveType.Cube, head, new Vector3(0f, 0.19f, 0.124f), new Vector3(0.032f, 0.008f, 0.008f), frame);

            // paperwork on the helmet: seven slightly messy sheets and a binder clip
            for (int i = 0; i < 7; i++)
                PrimitiveBody.Part("Paper", PrimitiveType.Cube, head,
                    new Vector3(Mathf.Sin(i * 1.7f) * 0.012f, 0.292f + 0.014f * i, Mathf.Cos(i * 2.3f) * 0.012f),
                    new Vector3(0.17f, 0.011f, 0.22f), paper,
                    Quaternion.Euler(Mathf.Sin(i * 3.1f) * 4f, Mathf.Sin(i * 1.3f) * 9f, Mathf.Cos(i * 2.1f) * 4f));
            PrimitiveBody.Part("Clip", PrimitiveType.Cube, head, new Vector3(0f, 0.34f, 0.108f), new Vector3(0.05f, 0.11f, 0.02f), frame);

            // shirt and collar on the chest front (chest box: 0.40 x 0.46 x 0.22 around y 0.25)
            PrimitiveBody.Part("Shirt", PrimitiveType.Cube, spine, new Vector3(0f, 0.36f, 0.106f), new Vector3(0.13f, 0.24f, 0.02f), shirt);
            PrimitiveBody.Part("Collar", PrimitiveType.Cube, spine, new Vector3(-0.045f, 0.47f, 0.1f), new Vector3(0.075f, 0.04f, 0.05f), shirt, Quaternion.Euler(0f, 0f, -25f));
            PrimitiveBody.Part("Collar", PrimitiveType.Cube, spine, new Vector3(0.045f, 0.47f, 0.1f), new Vector3(0.075f, 0.04f, 0.05f), shirt, Quaternion.Euler(0f, 0f, 25f));
            PrimitiveBody.Part("Knot", PrimitiveType.Cube, spine, new Vector3(0f, 0.455f, 0.122f), new Vector3(0.045f, 0.04f, 0.025f), tie);

            // the tie: three segments that widen, a pointed tip, simulated by DanglingTie
            var dangle = go.AddComponent<DanglingTie>();
            dangle.chest = spine;
            dangle.anchor = new Vector3(0f, 0.44f, 0.124f);
            dangle.chestFront = 0.12f;
            dangle.segmentLength = 0.1f;
            float[] width = { 0.05f, 0.064f, 0.076f };
            dangle.segments = new Transform[width.Length];
            for (int i = 0; i < width.Length; i++)
            {
                var j = PrimitiveBody.Joint("Tie" + i, spine, dangle.anchor + Vector3.down * (0.1f * i), go.layer);
                PrimitiveBody.Part("TieCloth", PrimitiveType.Cube, j, new Vector3(0f, -0.05f, 0f), new Vector3(width[i], 0.102f, 0.012f), tie);
                dangle.segments[i] = j;
            }
            PrimitiveBody.Part("TieTip", PrimitiveType.Cube, dangle.segments[2], new Vector3(0f, -0.1f, 0f),
                               new Vector3(0.054f, 0.054f, 0.012f), tie, Quaternion.Euler(0f, 0f, 45f));

            // approval stamp hanging from the left fist: handle, block, red rubber face
            var handL = rig[Bone.LowerArmL].Find("HandL");
            PrimitiveBody.Part("StampHandle", PrimitiveType.Cylinder, handL, new Vector3(0f, -0.06f, 0f), new Vector3(0.045f, 0.06f, 0.045f), wood);
            PrimitiveBody.Part("StampBlock", PrimitiveType.Cube, handL, new Vector3(0f, -0.15f, 0f), new Vector3(0.13f, 0.05f, 0.13f), wood);
            PrimitiveBody.Part("StampFace", PrimitiveType.Cube, handL, new Vector3(0f, -0.178f, 0f), new Vector3(0.115f, 0.008f, 0.115f), ink);
            return lenses.ToArray();
        }

        // A boss room: a ring of wall blocks around a point RoomDistance from the hub in direction dir,
        // with one block left out on the side facing the hub. The gap is the doorway: two posts, a
        // lintel, the fog (a quad with the Combat/FogGate shader) and a box collider that blocks it.
        // Lamp posts line the path from the hub to the door.
        const float RoomDistance = 58f, RoomRadius = 18f, WallHeight = 7f;
        const int WallBlocks = 36;

        static BossRoom Room(Transform parent, string name, string title, Vector3 dir, Color wallTint,
                             Material fogMat, Material lampMat, Material stone)
        {
            var wallMat = Mat("Wall " + title, LIT, wallTint, 0.12f);
            var root = new GameObject(name).transform;
            root.SetParent(parent, false);
            root.SetPositionAndRotation(dir * RoomDistance, Quaternion.LookRotation(-dir));   // local +z = towards the hub

            float step = 360f / WallBlocks;
            float blockWidth = 2f * Mathf.PI * RoomRadius / WallBlocks;
            for (int i = 1; i < WallBlocks; i++)   // block 0 (towards the hub) is the doorway
            {
                float a = i * step;
                var w = Block(root, $"Wall {i}", wallMat,
                    Quaternion.Euler(0f, a, 0f) * new Vector3(0f, WallHeight / 2f, RoomRadius),
                    new Vector3(blockWidth * 1.06f, WallHeight, 1.4f), a);
                w.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.On;
            }

            // doorway
            var gate = new GameObject("Gate").transform;
            gate.SetParent(root, false);
            gate.localPosition = new Vector3(0f, 0f, RoomRadius);
            gate.rotation = Quaternion.LookRotation(dir);   // forward = into the room
            float half = blockWidth / 2f + 0.3f;
            Block(gate, "Post L", stone, new Vector3(-half, 4.5f, 0f), new Vector3(1.0f, 9f, 2.0f), 0f);
            Block(gate, "Post R", stone, new Vector3(half, 4.5f, 0f), new Vector3(1.0f, 9f, 2.0f), 0f);
            Block(gate, "Lintel", stone, new Vector3(0f, 8.4f, 0f), new Vector3(half * 2f + 1.2f, 1.2f, 2.2f), 0f);

            var fog = GameObject.CreatePrimitive(PrimitiveType.Quad);
            fog.name = "Fog";
            Object.DestroyImmediate(fog.GetComponent<Collider>());
            fog.transform.SetParent(gate, false);
            fog.transform.localPosition = new Vector3(0f, 3.9f, 0f);
            fog.transform.localScale = new Vector3(half * 2f - 0.9f, 7.9f, 1f);
            var fogRenderer = fog.GetComponent<MeshRenderer>();
            fogRenderer.sharedMaterial = fogMat;
            fogRenderer.shadowCastingMode = ShadowCastingMode.Off;
            fogRenderer.receiveShadows = false;
            var block = gate.gameObject.AddComponent<BoxCollider>();
            block.center = new Vector3(0f, 4f, 0f);
            block.size = new Vector3(half * 2f, 8f, 0.6f);

            // lamp posts along the path, both sides, from the hub's edge to the door
            for (float d = 18f; d < RoomDistance - RoomRadius - 2f; d += 6f)
                for (int side = -1; side <= 1; side += 2)
                {
                    Vector3 p = dir * d + Vector3.Cross(Vector3.up, dir) * (2.8f * side);
                    var post = Block(parent, "Lamp Post", stone, p + Vector3.up * 0.8f, new Vector3(0.25f, 1.6f, 0.25f), 0f);
                    post.transform.SetParent(root, true);
                    var lamp = Block(post.transform, "Lamp", lampMat, new Vector3(0f, 0.6f, 0f), new Vector3(1.8f, 0.18f, 1.8f), 0f);
                    Object.DestroyImmediate(lamp.GetComponent<Collider>());
                }

            var room = root.gameObject.AddComponent<BossRoom>();
            room.title = title switch   // shown in the HUD (Korean); the English title names the assets
            {
                "Overtime Office" => "야근 사무실",
                "Deadline Clock Tower" => "마감 시계탑",
                "Den of Worry" => "걱정의 소굴",
                "Hall of Mirrors" => "거울의 방",
                _ => title,
            };
            room.gate = gate;
            room.fog = fogRenderer;
            room.gateBlock = block;
            room.radius = RoomRadius;
            return room;
        }

        // a cube under parent at a local position / scale, turned yaw degrees about up
        static GameObject Block(Transform parent, string name, Material mat, Vector3 localPos, Vector3 scale, float yaw)
        {
            var b = GameObject.CreatePrimitive(PrimitiveType.Cube);
            b.name = name;
            b.transform.SetParent(parent, false);
            b.transform.localPosition = localPos;
            b.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            b.transform.localScale = scale;
            b.GetComponent<MeshRenderer>().sharedMaterial = mat;
            return b;
        }

        // the sword blade as a hitbox: from just past the guard to the tip, in socket space
        static Hitbox Blade(BodyRig rig, float length, float radius) =>
            new("Blade", rig.weaponSocket, new Vector3(0f, 0f, PrimitiveBody.BladeStart + 0.02f),
                new Vector3(0f, 0f, PrimitiveBody.BladeStart + length), radius);

        static AI.BeastBrain Beast(Vector3 pos, float yaw, int layer)
        {
            var go = new GameObject("Worrymaw") { layer = layer };
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
            var cc = go.AddComponent<CharacterController>();
            cc.height = 3.0f;
            cc.radius = 1.3f;
            cc.center = new Vector3(0f, 1.5f, 0f);
            cc.stepOffset = 0.4f;
            cc.skinWidth = 0.05f;
            Material B(string n, string hex, float smooth = 0.2f) => Mat("Beast/" + n, LIT, Hex(hex), smooth);
            // the worry monster: purple and black, yellow eyes everywhere
            var pal = new BeastPalette
            {
                main = B("Main", "#3B2A52"), dark = B("Dark", "#24182F"), belly = B("Belly", "#5B4A75"), head = B("Head", "#44305F"),
                jaw = B("Jaw", "#24182F"), spikes = B("Spikes", "#140D1C", 0.4f), horn = B("Horn", "#C9B8E8", 0.5f),
                claw = B("Claw", "#E2D8F0", 0.5f), teeth = B("Teeth", "#F1ECF8", 0.6f), eye = B("Eye", "#FFD84A", 0.9f),
            };
            pal.eye.EnableKeyword("_EMISSION");
            pal.eye.SetColor("_EmissionColor", new Color(1.5f, 1.1f, 0.25f));
            pal.eye.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            var rig = BeastBody.Build(go.transform, pal);
            var eyeballs = new List<Renderer>(rig.eyes);
            var eyes = go.AddComponent<WatchingEyes>();
            var pupil = B("Pupil", "#0A0508", 0.9f);
            eyes.eyes = BeastBody.AddEyes(rig, pal.eye, pupil, eyeballs);
            // bat wings, folded on its back until it takes off (each with two more eyes)
            var wings = go.AddComponent<BeastWings>();
            (wings.left, wings.right) = BeastBody.AddWings(rig, pal.horn, B("Membrane", "#2A1B3A", 0.35f), pal.eye, eyeballs);
            Material Glow(string n, string hex, Color emission)
            {
                var m = B(n, hex, 0.9f);
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", emission);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
                return m;
            }
            var boltMat = Glow("Bolt", "#FFE07A", new Color(2.6f, 1.7f, 0.35f));
            go.AddComponent<Health>().maxHp = 600f;
            go.AddComponent<MeleeAttacker>().hitboxes = BeastBody.Hitboxes(rig, go.transform);
            go.AddComponent<BeastAnimator>();
            go.AddComponent<HitFlashBody>();
            var flash = go.AddComponent<WindupFlash>();
            flash.glow = eyeballs.ToArray();   // every eye flashes as an attack starts
            flash.grow = 1.6f;
            var shock = go.AddComponent<ShockwaveFx>();
            shock.hitboxes = new[] { BeastBody.Shockwave, BeastBody.Pulse, BeastBody.Crash };
            shock.ringColor = new Color(1.6f, 0.9f, 2.6f, 1f);
            go.AddComponent<Projectiles>();
            // Dread Gaze: a glowing cylinder stretched along the gaze hitbox
            var beam = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            beam.name = "Gaze Beam";
            beam.layer = layer;
            Object.DestroyImmediate(beam.GetComponent<Collider>());
            beam.transform.SetParent(go.transform, false);
            var beamRenderer = beam.GetComponent<MeshRenderer>();
            beamRenderer.sharedMaterial = Glow("Beam", "#FFF1B0", new Color(4f, 2.8f, 0.8f));
            beamRenderer.shadowCastingMode = ShadowCastingMode.Off;
            var beamFx = go.AddComponent<BeamFx>();
            beamFx.hitbox = BeastBody.Gaze;
            beamFx.beam = beam.transform;

            var point = new GameObject("LockPoint") { layer = layer }.transform;
            point.SetParent(rig[BeastPart.Torso], false);
            point.localPosition = new Vector3(0f, 0.3f, 1.0f);
            var target = go.AddComponent<LockOnTarget>();
            target.point = point;
            target.cameraDistanceBonus = 2.5f;

            var brain = go.AddComponent<AI.BeastBrain>();
            brain.displayName = "걱정아귀";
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
            brain.dreadPulse = BeastAttacks.DreadPulse();
            brain.spiralThought = BeastAttacks.SpiralThought();
            brain.chargeAgain = BeastAttacks.PanicRushAgain();
            brain.dreadGaze = BeastAttacks.DreadGaze();
            brain.dreadGazeBack = BeastAttacks.DreadGazeBack();
            brain.crashLanding = BeastAttacks.CrashLanding();
            brain.pryingEyes = BeastAttacks.PryingEyes();
            brain.racingThoughts = BeastAttacks.RacingThoughts();
            brain.boltMaterial = boltMat;
            brain.eyeMaterial = pal.eye;
            brain.pupilMaterial = pupil;
            return brain;
        }

        static AI.ClockBrain Clock(Vector3 pos, float yaw, int layer)
        {
            var go = new GameObject("Deadline Clock") { layer = layer };
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
            var cc = go.AddComponent<CharacterController>();
            cc.height = 3.6f;
            cc.radius = 1.35f;
            cc.center = new Vector3(0f, 1.8f, 0f);
            cc.stepOffset = 0.4f;
            cc.skinWidth = 0.05f;
            Material C(string n, string hex, float smooth = 0.3f, float metal = 0f)
            {
                var m = Mat("Clock/" + n, LIT, Hex(hex), smooth);
                m.SetFloat("_Metallic", metal);
                return m;
            }
            // a red alarm clock: brass bells and bezel, a cream face, black hands
            var pal = new ClockPalette
            {
                casing = C("Casing", "#B3261E", 0.4f, 0f), brass = C("Brass", "#C9A13B", 0.7f, 0.85f),
                face = C("Face", "#F2E8CF", 0.2f), ink = C("Ink", "#16130F", 0.4f), red = C("Red", "#E0281E", 0.4f),
                foot = C("Foot", "#2B211A", 0.3f),
            };
            pal.red.EnableKeyword("_EMISSION");
            pal.red.SetColor("_EmissionColor", new Color(1.2f, 0.12f, 0.08f));
            pal.red.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            var rig = ClockBody.Build(go.transform, pal);
            go.AddComponent<Health>().maxHp = 500f;
            go.AddComponent<MeleeAttacker>().hitboxes = ClockBody.Hitboxes(rig, go.transform);
            go.AddComponent<ClockAnimator>();
            go.AddComponent<HitFlashBody>();
            var flash = go.AddComponent<WindupFlash>();
            flash.glow = rig.marks;   // the hour marks flash as an attack starts
            flash.grow = 1.5f;
            var shock = go.AddComponent<ShockwaveFx>();
            shock.hitboxes = new[] { ClockBody.BodySlam, ClockBody.Blast };
            shock.ringColor = new Color(2.4f, 1.7f, 0.6f, 1f);
            shock.shake = 0.5f;
            go.AddComponent<GroundHazards>();
            Trail(go, new Color(2.0f, 1.5f, 0.6f, 1f));                     // minute hand
            var hourTrail = go.AddComponent<WeaponTrail>();                  // hour hand
            hourTrail.attacker = go.GetComponent<MeleeAttacker>();
            hourTrail.material = go.GetComponent<WeaponTrail>().material;
            hourTrail.color = new Color(2.0f, 1.5f, 0.6f, 1f);
            hourTrail.hitbox = ClockBody.HourHand;

            var point = new GameObject("LockPoint") { layer = layer }.transform;
            point.SetParent(rig.body, false);
            point.localPosition = new Vector3(0f, 0f, 0.6f);
            var target = go.AddComponent<LockOnTarget>();
            target.point = point;
            target.cameraDistanceBonus = 2.5f;

            var brain = go.AddComponent<AI.ClockBrain>();
            brain.displayName = "마감 시계";
            brain.noticeRange = 16f;
            brain.giveUpRange = 35f;
            brain.walkSpeed = 1.5f;
            brain.jogSpeed = 2.7f;
            brain.turnSpeed = 120f;
            brain.trackSpeed = 90f;
            brain.lungeStopDistance = 2.0f;
            brain.maxPoise = 170f;
            brain.staggerTime = 1.6f;
            brain.staggerPush = 0.4f;
            brain.respawnDelay = 8f;
            brain.tick = ClockAttacks.Tick();
            brain.tock = ClockAttacks.Tock();
            brain.tickAgain = ClockAttacks.TickAgain();
            brain.sweep = ClockAttacks.MinuteSweep(false);
            brain.sweepOverdue = ClockAttacks.MinuteSweep(true);
            brain.timesUp = ClockAttacks.TimesUp();
            brain.countdown = ClockAttacks.Countdown();
            brain.alarm = ClockAttacks.Alarm();
            brain.overdueBlast = ClockAttacks.Overdue();
            brain.skipChop = ClockAttacks.SkipChop();
            return brain;
        }

        // Mirror Self: the player's own body and greatsword, in chrome. Rolls, leaps and cuts like the
        // player; shatters into glass when it dies (no ragdoll); cracks glow in its second phase.
        static AI.MirrorBrain Mirror(Vector3 pos, float yaw, int layer)
        {
            var go = new GameObject("Mirror Self") { layer = layer };
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
            var cc = go.AddComponent<CharacterController>();
            cc.height = 1.8f;
            cc.radius = 0.35f;
            cc.center = new Vector3(0f, 0.9f, 0f);
            cc.stepOffset = 0.3f;
            cc.skinWidth = 0.03f;
            Material Chrome(string n, string hex, float smooth = 0.92f, float metal = 0.95f)
            {
                var m = Mat("Mirror/" + n, LIT, Hex(hex), smooth);
                m.SetFloat("_Metallic", metal);
                return m;
            }
            Material Glow(string n, string hex, Color emission)
            {
                var m = Mat("Mirror/" + n, LIT, Hex(hex), 0.9f);
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", emission);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
                return m;
            }
            var chrome = Chrome("Chrome", "#D9DEE6");
            var dark = Chrome("DarkChrome", "#7A8292", 0.85f, 0.9f);
            var tint = Chrome("TintChrome", "#B8B0D8", 0.9f, 0.95f);
            var pal = new BodyPalette
            {
                head = chrome, visor = Glow("Visor", "#C9A2FF", new Color(1.5f, 0.7f, 2.6f)), neck = dark, chest = tint, pelvis = dark,
                upperArm = chrome, forearm = tint, hand = chrome, thigh = dark, shin = chrome, foot = dark,
                blade = Chrome("Blade", "#F0F3F8", 0.96f, 1f), guard = dark, grip = dark,
            };
            var rig = PrimitiveBody.Build(go.transform, pal, 1f, bladeLength: 1.65f, bladeWidth: 0.095f);   // the player's greatsword

            // cracks: thin glowing lines over the chrome, hidden until it shatters (second phase)
            var crackMat = Glow("Crack", "#FFFFFF", new Color(2.4f, 1.7f, 3.6f));
            var cracks = new List<Renderer>();
            void Crack(Bone bone, Vector3 at, float length, float angle) =>
                cracks.Add(PrimitiveBody.Part("Crack", PrimitiveType.Cube, rig[bone], at, new Vector3(0.012f, length, 0.006f), crackMat,
                                              Quaternion.Euler(0f, 0f, angle)).GetComponent<Renderer>());
            Crack(Bone.Spine, new Vector3(-0.07f, 0.36f, 0.113f), 0.16f, 28f);    // chest front: a zig-zag
            Crack(Bone.Spine, new Vector3(-0.02f, 0.24f, 0.113f), 0.15f, -32f);
            Crack(Bone.Spine, new Vector3(0.05f, 0.13f, 0.113f), 0.14f, 22f);
            Crack(Bone.Spine, new Vector3(0.11f, 0.34f, 0.113f), 0.12f, -62f);
            Crack(Bone.Spine, new Vector3(0.04f, 0.30f, -0.113f), 0.22f, 30f);    // back
            Crack(Bone.Head, new Vector3(0.05f, 0.23f, 0.103f), 0.09f, -30f);     // face
            Crack(Bone.Head, new Vector3(-0.04f, 0.12f, 0.112f), 0.07f, 40f);
            Crack(Bone.UpperArmL, new Vector3(0f, -0.14f, 0.054f), 0.14f, 15f);
            Crack(Bone.UpperArmR, new Vector3(0f, -0.12f, 0.054f), 0.12f, -20f);
            Crack(Bone.ThighL, new Vector3(0f, -0.2f, 0.074f), 0.16f, -12f);
            Crack(Bone.ThighR, new Vector3(0f, -0.25f, 0.074f), 0.14f, 18f);

            go.AddComponent<Health>().maxHp = 650f;
            go.AddComponent<MeleeAttacker>().hitboxes = new[]
            {
                Blade(rig, 1.65f, 0.07f),                                                                      // MirrorAttacks.Blade
                new Hitbox("Mirror cut", go.transform, new Vector3(0f, MirrorAttacks.CutHeight, 0.6f),
                           new Vector3(0f, MirrorAttacks.CutHeight, MirrorAttacks.CutLength), MirrorAttacks.CutRadius),   // Cut
                new Hitbox("Shatter blast", go.transform, new Vector3(0f, 1f, 0f), new Vector3(0f, 1f, 0f),
                           MirrorAttacks.BlastRadius),                                                         // Blast
                new Hitbox("Dash body", go.transform, new Vector3(0f, 0.9f, -0.2f), new Vector3(0f, 0.9f, 0.5f),
                           MirrorAttacks.DashRadius),                                                          // DashBody
            };
            go.AddComponent<BodyAnimator>();
            go.AddComponent<ActiveRagdoll>();   // loose, physical motion like the player's (and its hit flinch)
            go.AddComponent<PhysicalLegs>();    // planted feet and balance steps, like the player's
            go.AddComponent<MirrorBodySync>();  // ...with the player's settings, copied every frame
            var glass = go.AddComponent<MirrorShatter>();
            glass.shardMaterial = chrome;
            glass.cracks = cracks.ToArray();
            var flash = go.AddComponent<WindupFlash>();
            flash.glow = new[] { rig[Bone.Head].Find("Visor").GetComponent<Renderer>() };
            flash.flashColor = new Color(1f, 0.85f, 1f);
            flash.grow = 1.4f;
            go.AddComponent<HitFlashBody>();
            var shock = go.AddComponent<ShockwaveFx>();
            shock.hitboxes = new[] { MirrorAttacks.Blast };
            shock.ringColor = new Color(1.6f, 1.2f, 2.8f, 1f);
            Trail(go, new Color(1.3f, 1.0f, 2.2f, 1f));
            AddLockPoint(go, rig);

            var brain = go.AddComponent<AI.MirrorBrain>();
            brain.displayName = "거울 속의 나";
            brain.noticeRange = 16f;
            brain.giveUpRange = 35f;
            brain.walkSpeed = 2.4f;
            brain.jogSpeed = 4.4f;
            brain.turnSpeed = 420f;
            brain.trackSpeed = 220f;
            brain.lungeStopDistance = 1.0f;
            brain.maxPoise = 170f;
            brain.staggerTime = 1.2f;
            brain.staggerPush = 0.6f;
            brain.respawnDelay = 8f;
            brain.slash1 = MirrorAttacks.Slash1();
            brain.slash2 = MirrorAttacks.Slash2();
            brain.heavy = MirrorAttacks.Heavy();
            brain.leap = MirrorAttacks.Leap();
            brain.mirrorCut = MirrorAttacks.MirrorCut();
            brain.shatter = MirrorAttacks.Shatter();
            brain.reflectedCut = MirrorAttacks.ReflectedCut();
            brain.dash = MirrorAttacks.Dash();
            brain.blinkSlash = MirrorAttacks.BlinkSlash();

            // reflections it calls up (built inactive): the same chrome body, sword and loose physics
            var reflections = new List<MirrorClone>();
            for (int i = 0; i < 4; i++)
            {
                var c = new GameObject($"Mirror Reflection {i + 1}") { layer = layer };
                c.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
                var ccc = c.AddComponent<CharacterController>();
                ccc.height = 1.8f;
                ccc.radius = 0.35f;
                ccc.center = new Vector3(0f, 0.9f, 0f);
                ccc.stepOffset = 0.3f;
                ccc.skinWidth = 0.03f;
                var crig = PrimitiveBody.Build(c.transform, pal, 1f, bladeLength: 1.65f, bladeWidth: 0.095f);
                c.AddComponent<Health>();
                c.AddComponent<MeleeAttacker>().hitboxes = new[] { Blade(crig, 1.65f, 0.07f) };
                c.AddComponent<BodyAnimator>();
                c.AddComponent<ActiveRagdoll>();
                c.AddComponent<MirrorBodySync>();
                var cflash = c.AddComponent<WindupFlash>();
                cflash.glow = new[] { crig[Bone.Head].Find("Visor").GetComponent<Renderer>() };
                cflash.flashColor = new Color(1f, 0.85f, 1f);
                cflash.grow = 1.4f;
                c.AddComponent<HitFlashBody>();
                Trail(c, new Color(1.3f, 1.0f, 2.2f, 1f));
                var clone = c.AddComponent<MirrorClone>();
                clone.owner = brain;
                c.SetActive(false);
                reflections.Add(clone);
            }
            brain.clones = reflections.ToArray();

            // Mirror Mimicry / Mirror Dive: a shimmering pane of glass (hidden until used)
            var paneMat = Mat("Mirror/Pane", "Combat/FogGate", Color.white);
            paneMat.SetColor("_Color", new Color(1.3f, 1.2f, 2.4f, 1f));
            paneMat.SetFloat("_Alpha", 0f);
            paneMat.SetFloat("_Speed", 0.6f);
            paneMat.SetFloat("_Scale", 5f);
            var paneGo = GameObject.CreatePrimitive(PrimitiveType.Quad);
            paneGo.name = "Mirror Pane";
            Object.DestroyImmediate(paneGo.GetComponent<Collider>());
            var paneRenderer = paneGo.GetComponent<MeshRenderer>();
            paneRenderer.sharedMaterial = paneMat;
            paneRenderer.shadowCastingMode = ShadowCastingMode.Off;
            paneRenderer.enabled = false;
            brain.pane = paneRenderer;
            return brain;
        }

        // giant brass gears on the clock tower's walls, turning in ticks (neighbours the other way)
        static void ClockTowerDecor(Transform room)
        {
            var brass = Mat("Clock/Brass", LIT, Hex("#C9A13B"), 0.7f);
            brass.SetFloat("_Metallic", 0.85f);
            var dark = Mat("Clock/Ink", LIT, Hex("#16130F"), 0.4f);
            float[] angles = { 70f, 125f, 180f, 235f, 290f };
            for (int g = 0; g < angles.Length; g++)
            {
                float radius = g % 2 == 0 ? 2.6f : 1.8f;
                Vector3 dir = Quaternion.Euler(0f, angles[g], 0f) * Vector3.forward;
                var gear = new GameObject("Wall Gear").transform;
                gear.SetParent(room, false);
                gear.localPosition = dir * (RoomRadius - 0.85f) + Vector3.up * (g % 2 == 0 ? 4.2f : 3.2f);
                gear.localRotation = Quaternion.LookRotation(-dir);   // faces the middle of the room
                var flat = Quaternion.Euler(90f, 0f, 0f);
                PrimitiveBody.Part("Disc", PrimitiveType.Cylinder, gear, Vector3.zero, new Vector3(2f * radius, 0.12f, 2f * radius), brass, flat);
                PrimitiveBody.Part("Hub", PrimitiveType.Cylinder, gear, new Vector3(0f, 0f, 0.1f), new Vector3(0.7f, 0.12f, 0.7f), dark, flat);
                int teeth = Mathf.RoundToInt(radius * 7f);
                for (int i = 0; i < teeth; i++)
                {
                    var rot = Quaternion.AngleAxis(i * 360f / teeth, Vector3.forward);
                    PrimitiveBody.Part("Tooth", PrimitiveType.Cube, gear, rot * new Vector3(0f, radius + 0.15f, 0f), new Vector3(0.36f, 0.4f, 0.22f), brass, rot);
                }
                for (int s = 0; s < 4; s++)   // spokes cut out of the disc
                {
                    var rot = Quaternion.AngleAxis(s * 45f, Vector3.forward);
                    PrimitiveBody.Part("Spoke", PrimitiveType.Cube, gear, new Vector3(0f, 0f, 0.08f), new Vector3(0.16f, 2f * radius * 0.82f, 0.06f), dark, rot);
                }
                var spin = gear.gameObject.AddComponent<Spinner>();
                spin.speed = (g % 2 == 0 ? 1f : -1f) * 360f / teeth;   // one tooth per tick
                spin.tickEvery = 1f;
            }
        }

        // tall mirrors standing around the hall's walls (chrome glass in dark frames). The glass can glow
        // (emission on, black; the Mirror Self lights one up per renderer before it comes out of it).
        static Transform[] HallOfMirrorsDecor(Transform room)
        {
            var glass = Mat("Mirror/Glass", LIT, Hex("#E6EBF2"), 0.97f);
            glass.SetFloat("_Metallic", 1f);
            glass.EnableKeyword("_EMISSION");
            glass.SetColor("_EmissionColor", new Color(0.004f, 0.004f, 0.006f));   // not pure black: URP would drop the keyword
            glass.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            var frame = Mat("Mirror/Frame", LIT, Hex("#2A2433"), 0.5f);
            var mirrors = new List<Transform>();
            for (float a = 45f; a <= 315f; a += 30f)
            {
                Vector3 dir = Quaternion.Euler(0f, a, 0f) * Vector3.forward;
                var m = new GameObject("Wall Mirror").transform;
                m.SetParent(room, false);
                m.localPosition = dir * (RoomRadius - 0.8f);
                m.localRotation = Quaternion.LookRotation(-dir);
                PrimitiveBody.Part("Frame", PrimitiveType.Cube, m, new Vector3(0f, 2.9f, 0f), new Vector3(2.5f, 5.6f, 0.2f), frame);
                PrimitiveBody.Part("Arch", PrimitiveType.Cylinder, m, new Vector3(0f, 5.7f, 0f), new Vector3(2.5f, 0.1f, 2.5f), frame, Quaternion.Euler(90f, 0f, 0f));
                PrimitiveBody.Part("Glass", PrimitiveType.Cube, m, new Vector3(0f, 2.9f, 0.08f), new Vector3(2.15f, 5.25f, 0.1f), glass);
                PrimitiveBody.Part("GlassArch", PrimitiveType.Cylinder, m, new Vector3(0f, 5.7f, 0.08f), new Vector3(2.15f, 0.06f, 2.15f), glass, Quaternion.Euler(90f, 0f, 0f));
                mirrors.Add(m);
            }
            return mirrors.ToArray();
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
