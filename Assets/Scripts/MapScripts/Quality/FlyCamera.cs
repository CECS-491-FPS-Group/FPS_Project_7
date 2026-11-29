using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>Free-flying camera for inspecting maps in the rating scene. Hold the right mouse button to look, WASD to move, Q and E to go down and up, Shift to go fast, and G to drop to standing height on the ground.</summary>
public class FlyCamera : MonoBehaviour
{
    public float speed = 18f;
    public float fastMultiplier = 5f;
    public float lookSensitivity = 0.12f;
    public TerrainGenerator terrainGenerator;

    float yaw;
    float pitch;

    void OnEnable()
    {
        Vector3 euler = transform.eulerAngles;
        yaw = euler.y;
        pitch = euler.x > 180f ? euler.x - 360f : euler.x;
    }

    void Update()
    {
        Keyboard keyboard = Keyboard.current;
        Mouse mouse = Mouse.current;
        if (keyboard == null || mouse == null)
        {
            return;
        }

        if (mouse.rightButton.isPressed)
        {
            Vector2 delta = mouse.delta.ReadValue();
            yaw += delta.x * lookSensitivity;
            pitch = Mathf.Clamp(pitch - delta.y * lookSensitivity, -89f, 89f);
            transform.rotation = Quaternion.Euler(pitch, yaw, 0f);
        }

        // While a text box on the rating panel has focus, keys are typing, not flying.
        if (GUIUtility.keyboardControl != 0)
        {
            return;
        }

        Vector3 move = Vector3.zero;
        if (keyboard.wKey.isPressed) move += transform.forward;
        if (keyboard.sKey.isPressed) move -= transform.forward;
        if (keyboard.dKey.isPressed) move += transform.right;
        if (keyboard.aKey.isPressed) move -= transform.right;
        if (keyboard.eKey.isPressed) move += Vector3.up;
        if (keyboard.qKey.isPressed) move -= Vector3.up;

        float current = speed * (keyboard.leftShiftKey.isPressed ? fastMultiplier : 1f);
        transform.position += move * current * Time.unscaledDeltaTime;

        if (keyboard.gKey.wasPressedThisFrame && terrainGenerator != null)
        {
            float height;
            if (terrainGenerator.TrySampleHeight(transform.position, out height))
            {
                transform.position = new Vector3(transform.position.x, Mathf.Max(height, terrainGenerator.WaterLevel) + 1.7f, transform.position.z);
            }
        }
    }

    public void LookFrom(Vector3 position, Vector3 target)
    {
        transform.position = position;
        transform.rotation = Quaternion.LookRotation(target - position);
        OnEnable();
    }
}
