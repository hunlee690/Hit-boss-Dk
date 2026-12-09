using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;

namespace HitBoss.Items
{
    public sealed class ShopManager : MonoBehaviour
    {
        [Serializable]
        public class ShopOffer
        {
            public string itemId;
            public ShopCurrency currency;
            [Min(0)] public int price = 100;
            public bool available = true;
        }

        public PlayerCustomizationManager customization;
        public Transform content;
        public ShopItemRow rowPrefab;
        public ShopSpinCard spinCardPrefab;
        public HitBoss.Purchases.GemPackCard gemPackPrefab;
        public SpinManager spinManager;
        public MainMenu mainMenu;
        public TMP_Text statusText;
        [Header("Item Category Filters")]
        public GameObject categoryFilterRoot;
        public UnityEngine.UI.Button[] categoryFilterButtons;
        public List<ShopOffer> offers = new List<ShopOffer>();

        [SerializeField, HideInInspector]
        List<string> syncedItemIds = new List<string>();

        bool open;
        bool showingSpins;
        bool showingGemPacks;
        bool protectedPurchasePending;
        ShopCurrency spinCurrency;
        int selectedCategory = -1;
        void LateUpdate()
        {
            if (!open || content == null) return;
            var grid = content.GetComponent<UnityEngine.UI.GridLayoutGroup>();
            var viewport = content.parent as RectTransform;
            if (grid == null || viewport == null) return;
            int columns = Mathf.Clamp(Mathf.FloorToInt((viewport.rect.width - grid.padding.horizontal + grid.spacing.x) / (grid.cellSize.x + grid.spacing.x)), 1, 3);
            if (grid.constraintCount != columns) grid.constraintCount = columns;
        }

        void Awake()
        {
            if (categoryFilterButtons == null) return;
            for (int i = 0; i < categoryFilterButtons.Length; i++)
            {
                int category = i - 1;
                if (categoryFilterButtons[i] != null)
                    categoryFilterButtons[i].onClick.AddListener(() => SelectCategory(category));
            }
        }

        public void SelectCategory(int category)
        {
            selectedCategory = Mathf.Clamp(category, -1, 3);
            Refresh();
            var scroll = content != null ? content.GetComponentInParent<UnityEngine.UI.ScrollRect>() : null;
            if (scroll != null) { scroll.StopMovement(); scroll.verticalNormalizedPosition = 1; }
        }

        void RefreshFilters()
        {
            bool visible = open && !showingSpins && !showingGemPacks;
            if (categoryFilterRoot != null) categoryFilterRoot.SetActive(visible);
            if (categoryFilterButtons == null) return;
            for (int i = 0; i < categoryFilterButtons.Length; i++)
            {
                var button = categoryFilterButtons[i];
                if (button == null) continue;
                var text = button.GetComponentInChildren<TMP_Text>(true);
                if (text != null) text.color = i - 1 == selectedCategory ? new Color(1f,.88f,.25f) : Color.white;
            }
        }

        public bool SyncOffersFromCustomization()
        {
            if (customization == null)
                return false;

            if (offers == null)
                offers = new List<ShopOffer>();

            if (syncedItemIds == null)
                syncedItemIds = new List<string>();

            HashSet<string> currentIds = new HashSet<string>();

            CollectIds(customization.headAccessories, currentIds);
            CollectIds(customization.body, currentIds);
            CollectIds(customization.bags, currentIds);
            CollectIds(customization.skates, currentIds);

            syncedItemIds.RemoveAll(id => !currentIds.Contains(id));

            HashSet<string> existingOffers = new HashSet<string>(
                offers
                    .Where(x => x != null && !string.IsNullOrWhiteSpace(x.itemId))
                    .Select(x => x.itemId)
            );

            bool changed = false;

            foreach (string id in currentIds)
            {
                if (syncedItemIds.Contains(id))
                    continue;

                if (!existingOffers.Contains(id))
                {
                    offers.Add(new ShopOffer
                    {
                        itemId = id,
                        currency = ShopCurrency.Coins,
                        price = 100,
                        available = false
                    });

                    existingOffers.Add(id);
                    changed = true;
                }

                syncedItemIds.Add(id);
            }

            return changed;
        }

        void CollectIds(
            PlayerCustomizationManager.CategoryData category,
            HashSet<string> ids)
        {
            if (category?.items == null)
                return;

            foreach (var item in category.items)
            {
                if (item == null || string.IsNullOrWhiteSpace(item.itemId))
                    continue;

                ids.Add(item.itemId);
            }
        }

#if UNITY_EDITOR
        void OnValidate()
        {
            SyncOffersFromCustomization();
        }
#endif

        void OnEnable()
        {
            if (ItemManager.Instance != null)
                ItemManager.Instance.Changed += Refresh;

            if (open)
                Refresh();
        }

        void OnDisable()
        {
            if (ItemManager.Instance != null)
                ItemManager.Instance.Changed -= Refresh;
        }

        public void Open()
        {
            SyncOffersFromCustomization();

            open = true;
            showingSpins = false;
            showingGemPacks = false;

            if (content != null)
                content.gameObject.SetActive(true);

            Refresh();
        }

        public void OpenSpins(ShopCurrency currency)
        {
            open = true;
            showingSpins = true;
            showingGemPacks = false;
            spinCurrency = currency;

            if (content != null)
                content.gameObject.SetActive(true);

            Refresh();
        }

        public void OpenGemPacks()
        {
            open = true;
            showingSpins = false;
            showingGemPacks = true;
            if (content != null) content.gameObject.SetActive(true);
            Refresh();
            var manager = HitBoss.Purchases.GemPurchaseManager.Instance;
            if (manager != null) _ = manager.ConnectAsync();
        }

        public void Hide()
        {
            open = false;

            if (content != null)
                content.gameObject.SetActive(false);
        }

        public void Refresh()
        {
            if (!open || content == null)
                return;
            RefreshFilters();

            for (int i = content.childCount - 1; i >= 0; i--)
            {
                GameObject child = content.GetChild(i).gameObject;

                if ((rowPrefab != null && child == rowPrefab.gameObject) ||
                    (spinCardPrefab != null && child == spinCardPrefab.gameObject) ||
                    (gemPackPrefab != null && child == gemPackPrefab.gameObject))
                    continue;

                child.SetActive(false);
                Destroy(child);
            }

            if (showingGemPacks)
            {
                if (gemPackPrefab != null)
                    foreach (string id in HitBoss.Purchases.GemProducts.Ids)
                    {
                        var card = Instantiate(gemPackPrefab, content);
                        card.name = "Gem Pack - " + id;
                        card.gameObject.SetActive(true);
                        card.Setup(id);
                    }
                SetStatus("GEM PACKS");
                return;
            }

            if (showingSpins)
            {
                BuildSpinCards();
                return;
            }

            if (rowPrefab == null)
                return;

            var items = ItemManager.Instance;

            if (items == null || items.Catalog.Count == 0)
            {
                SetStatus("Loading items...");
                return;
            }

            int visible = 0;

            foreach (var offer in offers)
            {
                if (offer == null || !offer.available)
                    continue;

                var item = items.Find(offer.itemId);

                if (item == null)
                    continue;
                if (selectedCategory >= 0 && (int)item.category != selectedCategory)
                    continue;

                var row = Instantiate(rowPrefab, content);
                row.gameObject.SetActive(true);
                row.name = "Offer - " + item.name;

                row.Setup(
                    this,
                    offer,
                    item,
                    items.IsOwned(item.id)
                );

                visible++;
            }

            rowPrefab.gameObject.SetActive(false);

            SetStatus(
                visible == 0
                    ? "No items in this category."
                    : "ITEM SHOP"
            );
        }

        void BuildSpinCards()
        {
            if (spinManager == null || spinCardPrefab == null)
            {
                SetStatus("No spins are configured.");
                return;
            }

            int visible = 0;

            for (int i = 0; i < spinManager.spins.Count; i++)
            {
                var definition = spinManager.spins[i];

                if (definition == null ||
                    !definition.available ||
                    definition.currency != spinCurrency)
                    continue;

                var card = Instantiate(spinCardPrefab, content);

                card.gameObject.SetActive(true);
                card.name = "Spin - " + definition.spinName;

                card.Setup(this, i, definition);

                visible++;
            }

            spinCardPrefab.gameObject.SetActive(false);

            if (rowPrefab != null)
                rowPrefab.gameObject.SetActive(false);

            SetStatus(
                visible == 0
                    ? "No spins are available."
                    : spinCurrency == ShopCurrency.Coins
                        ? "COIN SPINS"
                        : "GEM SPINS"
            );
        }

        public void ChooseSpin(int spinIndex)
        {
            if (mainMenu != null)
                mainMenu.OpenSpin(spinIndex);
        }

        public async void Buy(ShopOffer offer)
        {
            if (offer == null || !offer.available || !offers.Contains(offer) || ItemManager.Instance == null)
                return;

            var backend = HitBoss.Purchases.HitBossPurchaseBackend.Instance;
            if (offer.currency == ShopCurrency.Gems && (backend == null || !backend.UsesProtectedEconomy))
            {
                SetStatus("Gem shop is unavailable until your account wallet is ready.");
                return;
            }
            if (backend != null && backend.UsesProtectedEconomy)
            {
                if (protectedPurchasePending) return;
                protectedPurchasePending = true;
                try
                {
                    await backend.BuyProtectedShopItemAsync(offer.itemId);
                    if (this != null) { Refresh(); SetStatus("Item unlocked."); }
                }
                catch (Exception)
                {
                    if (this != null) SetStatus("Could not buy this item. Check your balance and try again.");
                }
                finally { protectedPurchasePending = false; }
                return;
            }

            bool bought = ItemManager.Instance.TryPurchase(
                offer.itemId,
                offer.currency,
                Mathf.Max(0, offer.price),
                out string message
            );

            SetStatus(message);

            if (bought)
                Refresh();
        }

        void SetStatus(string message)
        {
            if (statusText != null)
                statusText.text = message;
        }
    }
}
