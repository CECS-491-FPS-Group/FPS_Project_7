using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using TMPro;

public class WeaponCustomizationUI : MonoBehaviour
{
    public GameObject customizationPanel;
    public Button scopeButton;
    public TMP_Text scopeButtonText;

    private WeaponVisuals weaponVisuals;
    private HitscanShooter shooter;
    private bool isOpen;

    void Start()
    {
        customizationPanel.SetActive(false);
        scopeButton.onClick.AddListener(ToggleScope);
    }

    void Update()
    {
        // Find the local player after spawning
        if (shooter == null)
        {
            foreach (HitscanShooter player in
                     FindObjectsByType<HitscanShooter>(FindObjectsSortMode.None))
            {
                if (player.IsClientInitialized && player.IsOwner)
                {
                    shooter = player;
                    weaponVisuals = player.GetComponentInParent<WeaponVisuals>();

                    if (weaponVisuals == null)
                        weaponVisuals = player.GetComponentInChildren<WeaponVisuals>(true);

                    break;
                }
            }
        }

        if (shooter == null || weaponVisuals == null)
            return;

        if (Keyboard.current != null &&
            Keyboard.current.cKey.wasPressedThisFrame)
        {
            ToggleMenu();
        }
    }

    void ToggleMenu()
    {
        isOpen = !isOpen;
        customizationPanel.SetActive(isOpen);

        shooter.WeaponWheelOpen = isOpen;

        Cursor.lockState = isOpen
            ? CursorLockMode.None
            : CursorLockMode.Locked;

        Cursor.visible = isOpen;

        if (isOpen)
            UpdateButton();
    }

    void ToggleScope()
    {
        if (weaponVisuals == null)
            return;

        weaponVisuals.TogglePistolScope();
        UpdateButton();
    }

    void UpdateButton()
    {
        scopeButtonText.text = weaponVisuals.ScopeEquipped
            ? "Remove Scope"
            : "Equip Scope";
    }
}