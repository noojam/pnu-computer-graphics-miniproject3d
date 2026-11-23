// Scene-level setup for the arena: ambient light from the sky, mouse capture.
using UnityEngine;
using UnityEngine.InputSystem;

namespace Combat
{
    public class ArenaGame : MonoBehaviour
    {
        void Start()
        {
            DynamicGI.UpdateEnvironment();   // ambient light from the skybox, without a lighting bake
        }

        void Update()
        {
            var mouse = Mouse.current;
            var keys = Keyboard.current;
            if (Cursor.lockState != CursorLockMode.Locked && mouse != null && mouse.leftButton.wasPressedThisFrame)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
                CombatInput.CursorLockFrame = Time.frameCount;
            }
            if (keys != null && keys.escapeKey.wasPressedThisFrame)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
        }
    }
}
