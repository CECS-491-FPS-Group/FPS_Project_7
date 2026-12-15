using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using TMPro;

public class ShopMenuUI : MonoBehaviour
{
    [SerializeField] private ShopManager shopManager;
    [SerializeField] private GameObject shopPanel;
    [SerializeField] private GameObject confirmationPanel;
    [SerializeField] private TMP_Text selectedItemText;

    [SerializeField] private Transform itemListParent;
    [SerializeField] private Button itemButtonPrefab;

    [SerializeField] private TMP_Text currencyText;

    private int selectedItem = -1;
    private CursorLockMode previousLockMode;
    private bool previousCursorVisible;

    private void Start()
    {
        if (shopPanel == null || confirmationPanel == null ||
            shopManager == null || itemListParent == null ||
            itemButtonPrefab == null)
        {
            Debug.LogError("ShopMenuUI: Missing Inspector references!", this);
            enabled = false;
            return;
        }

        shopPanel.SetActive(false);
        confirmationPanel.SetActive(false);

        CreateItemButtons();
    }

    private void Update()
    {
        if (shopPanel.activeSelf)
            UpdateCurrencyText();

        if (Keyboard.current != null &&
            Keyboard.current.mKey.wasPressedThisFrame)
        {
            if (confirmationPanel.activeSelf)
                CancelSell();
            else
                ToggleShop();
        }
    }

    public void ToggleShop()
    {
        if (shopPanel.activeSelf)
            CloseShop();
        else
            OpenShop();
    }

    public void OpenShop()
    {
        // Remember gameplay cursor settings
        previousLockMode = Cursor.lockState;
        previousCursorVisible = Cursor.visible;

        shopPanel.SetActive(true);

        // Unlock cursor for UI interaction
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    public void CloseShop()
    {
        confirmationPanel.SetActive(false);
        shopPanel.SetActive(false);

        // Restore gameplay cursor settings
        Cursor.lockState = previousLockMode;
        Cursor.visible = previousCursorVisible;
    }

    private void CreateItemButtons()
    {
        for (int i = 0; i < shopManager.ShopItems.Count; i++)
        {
            int index = i;

            ShopManager.ShopItem item = shopManager.ShopItems[i];

            if (item.prefab == null && !item.isHealthItem)
                continue;

            string itemName = item.isHealthItem
                ? "Health +" + item.healAmount
                : item.prefab.name;

            Button button = Instantiate(
                itemButtonPrefab,
                itemListParent
            );

            TMP_Text text = button.GetComponentInChildren<TMP_Text>();

            if (text != null)
                text.text = $"{itemName} - ${item.price}";

            button.onClick.AddListener(() => SelectItem(index));
        }
    }

    public void SelectItem(int index)
    {
        if (index < 0 || index >= shopManager.ShopItems.Count)
            return;

        selectedItem = index;

        ShopManager.ShopItem item = shopManager.ShopItems[index];

        selectedItemText.text = $"Selected: {item.prefab.name}";
    }

    public void BuySelected()
    {
        if (selectedItem < 0)
            return;

        shopManager.BuyItem(selectedItem);
    }

    public void SellSelected()
    {
        if (selectedItem < 0)
            return;

        confirmationPanel.SetActive(true);
    }

    public void ConfirmSell()
    {
        confirmationPanel.SetActive(false);

        if (selectedItem >= 0)
            shopManager.SellItem(selectedItem);
    }

    public void CancelSell()
    {
        confirmationPanel.SetActive(false);
    }

    private void UpdateCurrencyText()
    {
        TrackPlayerCurrency currency = TrackPlayerCurrency.instance;

        if (currency == null || !currency.HasLocalBalance)
        {
            currencyText.text = "Currency: Loading...";
            return;
        }

        currencyText.text = $"Currency: ${currency.LocalBalance}";
    }
}