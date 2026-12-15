using NUnit.Framework;
using System.Collections.Generic;
using UnityEngine;

public class ShopManager : MonoBehaviour
{
    //public string itemName;
    [SerializeField] private string itemName;
    [SerializeField] private GameObject itemPrefab;
    [SerializeField] private Transform spawnPoint;
    [SerializeField] private float spacing = 2f;

    private int invCount = 0;
    private List<GameObject> spawnItems = new List<GameObject>();

    public void BuyItem()
    {
        invCount++;
        Vector3 pos = (spawnPoint.position + new Vector3(-6,1,10)) + Vector3.right * ((invCount - 1) * spacing);
        GameObject obj = Instantiate(itemPrefab, pos, Quaternion.Euler(0, 90, 0), spawnPoint);

        spawnItems.Add(obj);
        Debug.Log($"Bought {itemName}. Owned: {invCount}");
    }

    public void SellItem()
    {
        if (invCount > 0)
        {
            Destroy(spawnItems[invCount - 1]);
            spawnItems.RemoveAt(invCount - 1);

            invCount--;

            Debug.Log($"Sold {itemName}. Owned: {invCount}");
        }
        else
        {
            Debug.Log("No items to sell");
        }
    }
}