// Keyboard + mouse bindings in one place (Input System, read directly from the devices).
//   WASD / arrows  move          Shift  run          Ctrl  roll          Space  jump
//   Q / wheel click  lock on / off    flick the mouse sideways while locked  switch target
//   left click  light attack / airborne overhead slash (the first click only captures the mouse)
//   hold left click / right click  heavy attack
//   F  space cut (skill, needs a full Focus gauge)    Esc  release the mouse
//   H  hit/hurt box debug view    G  physics body (muscles + physical legs) on / off    [ ]  leg strength
using UnityEngine;
using UnityEngine.InputSystem;

namespace Combat
{
    public static class CombatInput
    {
        public static Vector2 Move
        {
            get
            {
                var k = Keyboard.current;
                if (k == null) return Vector2.zero;
                float x = (k.dKey.isPressed || k.rightArrowKey.isPressed ? 1f : 0f) - (k.aKey.isPressed || k.leftArrowKey.isPressed ? 1f : 0f);
                float y = (k.wKey.isPressed || k.upArrowKey.isPressed ? 1f : 0f) - (k.sKey.isPressed || k.downArrowKey.isPressed ? 1f : 0f);
                var v = new Vector2(x, y);
                return v.sqrMagnitude > 1f ? v.normalized : v;
            }
        }

        public static bool RunHeld => Keyboard.current != null && Keyboard.current.leftShiftKey.isPressed;
        public static bool JumpPressed => Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame;
        public static bool RollPressed => Keyboard.current != null &&
            (Keyboard.current.leftCtrlKey.wasPressedThisFrame || Keyboard.current.rightCtrlKey.wasPressedThisFrame);

        public static bool LockOnPressed =>
            (Keyboard.current != null && Keyboard.current.qKey.wasPressedThisFrame) ||
            (Mouse.current != null && Mouse.current.middleButton.wasPressedThisFrame);

        /// <summary>Frame in which a click captured the mouse; that click is not an attack.</summary>
        public static int CursorLockFrame = -1;

        public static bool AttackPressed =>
            Cursor.lockState == CursorLockMode.Locked && Time.frameCount != CursorLockFrame &&
            Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;

        public static bool AttackHeld => Mouse.current != null && Mouse.current.leftButton.isPressed;

        public static bool HeavyPressed =>
            Cursor.lockState == CursorLockMode.Locked && Mouse.current != null && Mouse.current.rightButton.wasPressedThisFrame;

        public static bool SkillPressed => Keyboard.current != null && Keyboard.current.fKey.wasPressedThisFrame;

        /// <summary>-1 / +1 when [ / ] is pressed this frame (leg strength), else 0.</summary>
        public static int LegStrengthDelta =>
            Keyboard.current == null ? 0 :
            Keyboard.current.rightBracketKey.wasPressedThisFrame ? 1 :
            Keyboard.current.leftBracketKey.wasPressedThisFrame ? -1 : 0;

        /// <summary>V: switch the player between .anim clip playback and the code animation.</summary>
        public static bool AnimModeTogglePressed => Keyboard.current != null && Keyboard.current.vKey.wasPressedThisFrame;
        public static bool RagdollTogglePressed => Keyboard.current != null && Keyboard.current.gKey.wasPressedThisFrame;

        public static bool DebugTogglePressed => Keyboard.current != null && Keyboard.current.hKey.wasPressedThisFrame;

        /// <summary>Mouse movement in pixels this frame; zero while the cursor is free.</summary>
        public static Vector2 LookDelta =>
            Cursor.lockState == CursorLockMode.Locked && Mouse.current != null ? Mouse.current.delta.ReadValue() : Vector2.zero;
    }

    public static class Layers
    {
        public const string CharacterName = "Character";

        public static int Character => LayerMask.NameToLayer(CharacterName);

        /// <summary>Static world only: what the camera and line-of-sight tests collide with
        /// (not characters, not ragdolls).</summary>
        public static int EnvironmentMask
        {
            get
            {
                int mask = Physics.DefaultRaycastLayers;
                int c = Character;
                if (c >= 0) mask &= ~(1 << c);
                int r = LayerMask.NameToLayer(DeathRagdoll.LayerName);
                if (r >= 0) mask &= ~(1 << r);
                return mask;
            }
        }
    }
}
