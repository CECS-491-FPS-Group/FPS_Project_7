using System.Collections.Generic;
using FishNet.Connection;
using FishNet.Object;
using UnityEngine;

public class ShopManager : NetworkBehaviour
{
    [System.Serializable]
    public class ShopItem
    {
        public GameObject prefab;
        public int price = 100;

        public bool isHealthItem;
        public int healAmount = 50;
    }

    [SerializeField] private List<ShopItem> shopItems = new();

    public IReadOnlyList<ShopItem> ShopItems => shopItems;

    [SerializeField] private float spacing = 2f;

    [SerializeField, Range(0, 100)]
    private int refundPercentage = 50;

    private class PurchasedItem
    {
        public int itemIndex;
        public int purchasePrice;
        public GameObject obj;
    }

    private readonly Dictionary<NetworkConnection, List<PurchasedItem>>
        playerItems = new();

    public void BuyItem(int index)
    {
        RequestBuyItem(index);
    }

    [ServerRpc(RequireOwnership = false)]
    private void RequestBuyItem(
        int index,
        NetworkConnection connection = null)
    {
        if (connection == null ||
            index < 0 || index >= shopItems.Count)
            return;

        ShopItem item = shopItems[index];

        if (!item.isHealthItem && item.prefab == null)
            return;

        NetworkObject player = connection.FirstObject;

        if (player == null)
            return;

        TrackPlayerCurrency currency = TrackPlayerCurrency.instance;

        if (currency == null ||
            !currency.TrySpendCurrency(connection, item.price))
        {
            Debug.Log("Not enough currency");
            return;
        }

        if (item.isHealthItem)
        {
            player.GetComponent<Health>().Heal(item.healAmount);
            return;
        }

        PlayerItemSpawn playerSpawn =
            player.GetComponent<PlayerItemSpawn>();

        if (playerSpawn == null || playerSpawn.SpawnPoint == null)
            return;

        if (!playerItems.ContainsKey(connection))
            playerItems[connection] = new List<PurchasedItem>();

        List<PurchasedItem> items = playerItems[connection];

        Vector3 position = playerSpawn.SpawnPoint.position
            + playerSpawn.SpawnPoint.right * (items.Count * spacing);

        GameObject obj = Instantiate(
            item.prefab,
            position,
            playerSpawn.SpawnPoint.rotation
        );

        Spawn(obj, connection);

        items.Add(new PurchasedItem
        {
            itemIndex = index,
            purchasePrice = item.price,
            obj = obj
        });

        int count = items.FindAll(x => x.itemIndex == index).Count;

        UpdateLocalOwnership(connection, index, count);

        Debug.Log($"Bought {item.prefab.name} for {item.price}");
    }

    public void SellItem(int index)
    {
        RequestSellItem(index);
    }

    [ServerRpc(RequireOwnership = false)]
    private void RequestSellItem(
        int index,
        NetworkConnection connection = null)
    {
        if (connection == null ||
            index < 0 || index >= shopItems.Count ||
            !playerItems.TryGetValue(connection, out var items))
            return;

        for (int i = items.Count - 1; i >= 0; i--)
        {
            PurchasedItem purchased = items[i];

            if (purchased.itemIndex != index)
                continue;

            int refund = (int)(
                (long)purchased.purchasePrice * refundPercentage / 100
            );

            if (refund > 0 &&
                (TrackPlayerCurrency.instance == null ||
                 !TrackPlayerCurrency.instance.AddCurrency(connection, refund)))
            {
                Debug.Log("Refund failed");
                return;
            }

            if (purchased.obj != null)
                Despawn(purchased.obj);

            items.RemoveAt(i);

            int count = items.FindAll(x => x.itemIndex == index).Count;

            UpdateLocalOwnership(connection, index, count);

            Debug.Log($"Sold {shopItems[index].prefab.name} for {refund}");

            return;
        }

        Debug.Log("Player does not own this item");
    }

    private readonly Dictionary<int, int> localOwnedItems = new();

    public bool HasLocalItem(int index)
    {
        return localOwnedItems.TryGetValue(index, out int count)
            && count > 0;
    }

    [TargetRpc]
    private void UpdateLocalOwnership(
        NetworkConnection connection,
        int index,
        int count)
    {
        localOwnedItems[index] = count;
    }
}
