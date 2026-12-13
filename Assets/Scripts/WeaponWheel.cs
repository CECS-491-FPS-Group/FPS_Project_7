using StarterAssets;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public class WeaponWheel : MonoBehaviour
{
    public GameObject wheelPanel;
    public HitscanShooter shooter;
    public FirstPersonController controller;

    public Button sidearmButton;
    public Button rifleButton;
    public Button shotgunButton;

    private bool isOpen;
    private int selectedWeapon;

    void Start()
    {
        wheelPanel.SetActive(false);
    }

    void Update()
    {
        if (shooter == null || !shooter.IsClientInitialized
            || !shooter.IsOwner)
            return;

        if (Keyboard.current == null)
            return;

        if (Keyboard.current.qKey.wasPressedThisFrame)
            OpenWheel();

        if (isOpen && Mouse.current != null)
        {
            Vector2 mouse = Mouse.current.position.ReadValue();

            if (RectTransformUtility.RectangleContainsScreenPoint(
                sidearmButton.GetComponent<RectTransform>(), mouse))
                selectedWeapon = 0;

            if (RectTransformUtility.RectangleContainsScreenPoint(
                rifleButton.GetComponent<RectTransform>(), mouse))
                selectedWeapon = 1;

            if (RectTransformUtility.RectangleContainsScreenPoint(
                shotgunButton.GetComponent<RectTransform>(), mouse))
                selectedWeapon = 2;

            sidearmButton.image.color = selectedWeapon == 0
                ? Color.cyan : Color.white;

            rifleButton.image.color = selectedWeapon == 1
                ? Color.cyan : Color.white;

            shotgunButton.image.color = selectedWeapon == 2
                ? Color.cyan : Color.white;
        }

        if (isOpen && Keyboard.current.qKey.wasReleasedThisFrame)
            CloseWheel();
    }

    void OpenWheel()
    {
        if (controller != null)
            controller.WeaponWheelOpen = true;
        isOpen = true;
        shooter.WeaponWheelOpen = true;
        selectedWeapon = shooter.SelectedWeaponIndex;

        wheelPanel.SetActive(true);
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    void CloseWheel()
    {
        if (controller != null)
            controller.WeaponWheelOpen = false;
        shooter.SelectWeapon(selectedWeapon);

        isOpen = false;
        shooter.WeaponWheelOpen = false;

        wheelPanel.SetActive(false);
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }
}
