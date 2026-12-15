using UnityEngine;

public class WeaponVisuals : MonoBehaviour
{
    public HitscanShooter shooter;

    public GameObject sidearm;
    public GameObject rifle;
    public GameObject shotgun;

    [Header("Pistol Customization")]
    public GameObject pistolScope;

    private bool scopeEquipped;

    public bool ScopeEquipped => scopeEquipped;

    public void TogglePistolScope()
    {
        scopeEquipped = !scopeEquipped;

        UpdateScope();
        SaveCustomization();
    }

    private void UpdateScope()
    {
        if (pistolScope != null)
            pistolScope.SetActive(scopeEquipped);
    }

    void Start()
    {
        if (shooter == null || !shooter.IsOwner)
            return;

        WeaponSaveData data = WeaponSaveManager.Load();

        scopeEquipped = data.pistolScopeEquipped;

        UpdateScope();
    }

    private bool customizationLoaded;

    void Update()
    {
        if (shooter == null)
            return;

        if (!customizationLoaded &&
            shooter.IsClientInitialized &&
            shooter.IsOwner)
        {
            customizationLoaded = true;

            scopeEquipped =
                WeaponSaveManager.Load().pistolScopeEquipped;

            UpdateScope();
        }
    }

    private void SaveCustomization()
    {
        WeaponSaveData data = WeaponSaveManager.Load();

        data.pistolScopeEquipped = scopeEquipped;

        WeaponSaveManager.Save(data);
    }
}