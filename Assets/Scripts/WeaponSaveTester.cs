using UnityEngine;

public class WeaponSaveTester : MonoBehaviour
{
    [SerializeField] private WeaponInventory inventory;

    private void Awake()
    {
        if (inventory == null)
        {
            inventory = GetComponent<WeaponInventory>();
        }

        if (inventory == null)
        {
            Debug.LogError(
                "WeaponSaveTester could not find WeaponInventory."
            );
        }
    }

    public void AddIronSword()
    {
        if (inventory == null)
        {
            return;
        }

        inventory.AddWeapon("ar_colt_m4");
        PrintWeapons();
    }

    public void AddWoodenBow()
    {
        if (inventory == null)
        {
            return;
        }

        inventory.AddWeapon("ar_fn_scar_h");
        PrintWeapons();
    }

    public void AddLaserRifle()
    {
        if (inventory == null)
        {
            return;
        }

        inventory.AddWeapon("ar_famas");
        PrintWeapons();
    }

    public void SaveWeapons()
    {
        if (inventory == null)
        {
            return;
        }

        inventory.SaveWeapons();
        Debug.Log("Manual save requested.");
    }

    public void LoadWeapons()
    {
        if (inventory == null)
        {
            return;
        }

        inventory.LoadWeapons();
        Debug.Log("Manual load requested.");

        PrintWeapons();
    }

    public void RemoveIronSword()
    {
        if (inventory == null)
        {
            return;
        }

        inventory.RemoveWeapon("ar_colt_m4");
        PrintWeapons();
    }

    public void DeleteWeaponSave()
    {
        if (inventory == null)
        {
            return;
        }

        inventory.DeleteWeaponSave();
        PrintWeapons();
    }

    public void PrintWeapons()
    {
        if (inventory == null)
        {
            return;
        }

        Debug.Log(
            "Owned weapon count: " +
            inventory.ownedWeapons.Count
        );

        foreach (string weaponId in inventory.ownedWeapons)
        {
            Debug.Log("Owned weapon: " + weaponId);
        }
    }
}