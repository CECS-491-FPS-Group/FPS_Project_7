using System.Collections.Generic;
using UnityEngine;

public class WeaponInventory : MonoBehaviour
{
    private const string SaveKey = "WeaponInventory";

    public List<string> ownedWeapons = new List<string>();

    private void Start()
    {
        LoadWeapons();
    }

    public void AddWeapon(string weaponId)
    {
        if (!ownedWeapons.Contains(weaponId))
        {
            ownedWeapons.Add(weaponId);
            SaveWeapons();

            Debug.Log("Weapon added: " + weaponId);
        }
    }

    public bool HasWeapon(string weaponId)
    {
        return ownedWeapons.Contains(weaponId);
    }

    public void RemoveWeapon(string weaponId)
    {
        if (ownedWeapons.Remove(weaponId))
        {
            SaveWeapons();

            Debug.Log("Weapon removed: " + weaponId);
        }
    }

    public void SaveWeapons()
    {
        WeaponSaveData saveData = new WeaponSaveData();
        saveData.WeaponIDs = new List<string>(ownedWeapons);

        string json = JsonUtility.ToJson(saveData);

        PlayerPrefs.SetString(SaveKey, json);
        PlayerPrefs.Save();

        Debug.Log("Weapons saved: " + json);
    }

    public void LoadWeapons()
    {
        if (!PlayerPrefs.HasKey(SaveKey))
        {
            Debug.Log("No weapon save found.");
            return;
        }

        string json = PlayerPrefs.GetString(SaveKey);
        WeaponSaveData saveData = JsonUtility.FromJson<WeaponSaveData>(json);

        if (saveData != null && saveData.WeaponIDs != null)
        {
            ownedWeapons = new List<string>(saveData.WeaponIDs);
        }

        Debug.Log("Weapons loaded.");
    }

    public void DeleteWeaponSave()
    {
        PlayerPrefs.DeleteKey(SaveKey);
        PlayerPrefs.Save();

        ownedWeapons.Clear();

        Debug.Log("Weapon save deleted.");
    }
}