using System.Collections.Generic;
using FishNet.Connection;
using FishNet.Object;
using UnityEngine;

public class ShopManager : NetworkBehaviour
{
    [SerializeField] private string itemName;
    [SerializeField] private GameObject itemPrefab;
    [SerializeField] private Transform spawnPoint;
    [SerializeField] private float spacing = 2f;
    [SerializeField] private int itemPrice = 100;
    [SerializeField, Range(0, 100)]
    private int refundPercentage = 50;
    [SerializeField] private GameObject sellConfirmationPanel;


    private int invCount = 0;

    private Dictionary<NetworkConnection, List<GameObject>> playerItems
        = new Dictionary<NetworkConnection, List<GameObject>>();

    public void BuyItem()
    {
        RequestBuyItem();
    }

    [ServerRpc(RequireOwnership = false)]
    private void RequestBuyItem(NetworkConnection connection = null)
    {
        if (connection == null || itemPrefab == null ||
            spawnPoint == null || itemPrice <= 0)
            return;

        if (!TrackPlayerCurrency.instance.TrySpendCurrency(connection, itemPrice))
        {
            Debug.Log($"Player {connection.ClientId} cannot afford {itemName}");
            return;
        }

        if (!playerItems.ContainsKey(connection))
            playerItems[connection] = new List<GameObject>();

        invCount++;

        Vector3 pos = (spawnPoint.position + new Vector3(-6, 1, 10))
            + Vector3.right * ((invCount - 1) * spacing);

        GameObject obj = Instantiate(
            itemPrefab,
            pos,
            Quaternion.Euler(0, 90, 0)
        );

        Spawn(obj, connection);

        playerItems[connection].Add(obj);

        Debug.Log($"Player {connection.ClientId} bought {itemName} for {itemPrice}");
    }

    public void SellItem()
    {
        sellConfirmationPanel.SetActive(true);
    }
    public void ConfirmSell()
    {
        sellConfirmationPanel.SetActive(false);
        RequestSellItem();
    }

    public void CancelSell()
    {
        sellConfirmationPanel.SetActive(false);
    }

    [ServerRpc(RequireOwnership = false)]
    private void RequestSellItem(NetworkConnection connection = null)
    {
        if (connection == null ||
            !playerItems.TryGetValue(connection, out List<GameObject> items) ||
            items.Count == 0)
        {
            Debug.Log("No items to sell");
            return;
        }

        int refund = itemPrice * refundPercentage / 100;

        if (!TrackPlayerCurrency.instance.AddCurrency(connection, refund))
        {
            Debug.Log("Refund failed");
            return;
        }

        GameObject obj = items[items.Count - 1];

        items.RemoveAt(items.Count - 1);

        Despawn(obj);

        Debug.Log($"Player {connection.ClientId} sold {itemName} for {refund} currency");
    }
}