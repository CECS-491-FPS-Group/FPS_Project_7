using UnityEngine;

public static class WeaponSaveManager
{
    private const string SaveKey = "WeaponCustomization";

    public static void Save(WeaponSaveData data)
    {
        string json = JsonUtility.ToJson(data);

        PlayerPrefs.SetString(SaveKey, json);
        PlayerPrefs.Save();
    }

    public static WeaponSaveData Load()
    {
        if (!PlayerPrefs.HasKey(SaveKey))
            return new WeaponSaveData();

        string json = PlayerPrefs.GetString(SaveKey);

        return JsonUtility.FromJson<WeaponSaveData>(json)
               ?? new WeaponSaveData();
    }
}