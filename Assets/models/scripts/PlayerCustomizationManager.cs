using UnityEngine;
using UnityEngine.UI;
using TMPro;
using HitBoss.Items;

public class PlayerCustomizationManager : MonoBehaviour
{
    public enum Category
    {
        Head,
        Body,
        Bag,
        Skates
    }

    [System.Serializable]
    public class CustomizationItem
    {
        [Tooltip("Stable save ID. Do not change it after players own this item.")]
        [HideInInspector]
        public string itemId;
        public string itemName;

        // Automatically generated from the model; never configured or saved by hand.
        [System.NonSerialized]
        public Sprite icon;

        [Tooltip("Tick ONE item per category if it should start equipped. A category with a default item can never become empty.")]
        public bool equippedByDefault;

        [Tooltip("Only put objects belonging to THIS category/item here. Avoid shared parent objects.")]
        public GameObject[] objectsToEnable;
    }

    [System.Serializable]
    public class CategoryData
    {
        [Tooltip("If a default item is ticked, None is automatically disabled for that category.")]
        public bool allowNone = true;
        public CustomizationItem[] items;
    }

    [System.Serializable]
    public class ItemPreviewSettings
    {
        [HideInInspector] public int settingsVersion;
        [Tooltip("Vertical camera angle. Use 0 for a straight view, positive values for a view from above.")]
        [Range(-60f, 60f)] public float cameraPitch = 0f;
        [Range(0f, 360f)] public float startingYaw = 315f;
        [Range(.6f, 2f)] public float zoom = 1.15f;
        [Range(15f, 60f)] public float fieldOfView = 30f;

        [Header("Camera Distance By Category")]
        [Range(2f, 10f)] public float headDistance = 4f;
        [Range(2f, 10f)] public float bodyDistance = 4.5f;
        [Range(2f, 10f)] public float bagDistance = 4f;
        [Range(2f, 10f)] public float skatesDistance = 4f;

        [Header("Spin")]
        [Range(0f, 360f)] public float spinDegreesPerSecond = 180f;
        public bool clockwise = true;
        [Range(96, 512)] public int resolution = 192;
        public Color backgroundColor = new Color(.055f, .07f, .1f, 1f);

        public float Distance(Category category)
        {
            switch (category)
            {
                case Category.Head: return headDistance;
                case Category.Body: return bodyDistance;
                case Category.Bag: return bagDistance;
                case Category.Skates: return skatesDistance;
                default: return 4f;
            }
        }
    }

    [Header("Player")]
    public PlayerController playerController;

    [Header("Category Buttons")]
    public Button headButton;
    public Button bodyButton;
    public Button bagButton;
    public Button skatesButton;

    [Header("Scroll View")]
    public Transform itemContent;
    public Button itemButtonPrefab;

    [Header("Selected Item")]
    public TMP_Text selectedItemNameText;
    public Button equipButton;
    public TMP_Text equipButtonText;
    public TMP_Text collectionTitle;
    public TMP_Text collectionCount;

    [Header("Item Preview Settings")]
    public ItemPreviewSettings itemPreviewSettings = new ItemPreviewSettings();

    [Header("Head Accessories")]
    public CategoryData headAccessories;

    [Header("Body")]
    public CategoryData body;

    [Header("Bags")]
    public CategoryData bags;

    [Header("Skates")]
    public CategoryData skates;

    Category currentCategory;
    bool categoryInitialized;
    bool initialized;

    int selectedItem = -1;

    int equippedHead = -1;
    int equippedBody = -1;
    int equippedBag = -1;
    int equippedSkates = -1;


    // =====================================================
    // SETUP
    // =====================================================

    void Awake()
    {
        if (headButton != null)
            headButton.onClick.AddListener(ShowHeadAccessories);

        if (bodyButton != null)
            bodyButton.onClick.AddListener(ShowBody);

        if (bagButton != null)
            bagButton.onClick.AddListener(ShowBags);

        if (skatesButton != null)
            skatesButton.onClick.AddListener(ShowSkates);

        if (equipButton != null)
            equipButton.onClick.AddListener(EquipSelectedItem);

        if (equipButtonText == null && equipButton != null)
            equipButtonText = equipButton.GetComponentInChildren<TMP_Text>(true);
    }

    void Start()
    {
        InitializeCustomization();
    }

    public void InitializeCustomization()
    {
        if (initialized)
            return;

        initialized = true;
        if (itemPreviewSettings != null && itemPreviewSettings.settingsVersion < 1)
        {
            itemPreviewSettings.cameraPitch = 0f;
            itemPreviewSettings.settingsVersion = 1;
        }
        RuntimeItemIconRenderer.EnsureIcons(this);

        equippedHead = GetStartingItem(headAccessories);
        equippedBody = GetStartingItem(body);
        equippedBag = GetStartingItem(bags);
        equippedSkates = GetStartingItem(skates);

        ApplyCategory(headAccessories, equippedHead);
        ApplyCategory(body, equippedBody);
        ApplyCategory(bags, equippedBag);

        // Equipped skates stay hidden until skate mode or customization preview.
        ApplyCategory(skates, -1);

        ApplyEquippedItemsToPlayer();

        if (ItemManager.Instance != null)
            ItemManager.Instance.Sync();
    }

    int GetStartingItem(CategoryData category)
    {
        int defaultIndex = FindDefaultItem(category);

        if (defaultIndex >= 0)
            return defaultIndex;

        // If None is not allowed, automatically use the first item.
        if (category != null &&
            !category.allowNone &&
            category.items != null &&
            category.items.Length > 0)
        {
            return 0;
        }

        return -1;
    }

    int FindDefaultItem(CategoryData category)
    {
        if (category == null || category.items == null)
            return -1;

        for (int i = 0; i < category.items.Length; i++)
        {
            if (category.items[i].equippedByDefault)
                return i;
        }

        return -1;
    }

    bool CategoryMustHaveItem(CategoryData category)
    {
        if (category == null)
            return false;

        // A default item means this category can never be empty.
        return FindDefaultItem(category) >= 0 || !category.allowNone;
    }


    // =====================================================
    // PLAYER
    // =====================================================

    public void ApplyEquippedItemsToPlayer()
    {
        if (playerController == null)
            return;

        playerController.SetEquippedSkate(
            GetItemObjects(skates, equippedSkates)
        );
    }


    // =====================================================
    // CATEGORIES
    // =====================================================

    public void ShowHeadAccessories()
    {
        OpenCategory(Category.Head, headAccessories);
    }

    public void ShowBody()
    {
        OpenCategory(Category.Body, body);
    }

    public void ShowBags()
    {
        OpenCategory(Category.Bag, bags);
    }

    public void ShowSkates()
    {
        OpenCategory(Category.Skates, skates);
    }

    void OpenCategory(Category category, CategoryData data)
    {
        // Remove preview from the previous category and put its real equipped item back.
        // This does NOT touch the other categories.
        if (categoryInitialized)
            RestoreCategory(currentCategory);

        currentCategory = category;
        categoryInitialized = true;

        selectedItem = GetEquippedIndex();

        BuildButtons(data);

        if (selectedItem >= 0)
            PreviewSelectedItem();
        else
            RestoreCategory(currentCategory);

        RefreshUI();
    }


    // =====================================================
    // BUTTONS
    // =====================================================

    void BuildButtons(CategoryData category)
    {
        ClearButtons();

        if (category == null ||
            category.items == null ||
            itemButtonPrefab == null ||
            itemContent == null)
            return;

        // Do not show NONE if this category has a default item
        // or allowNone is disabled.
        if (category.allowNone && !CategoryMustHaveItem(category))
        {
            Button button = Instantiate(itemButtonPrefab, itemContent);
            button.gameObject.SetActive(true);
            button.name = "None";

            SetButtonVisual(button, "None", null, null);
            button.onClick.AddListener(SelectNone);
        }

        for (int i = 0; i < category.items.Length; i++)
        {
            int index = i;
            CustomizationItem item = category.items[index];

            Button button = Instantiate(itemButtonPrefab, itemContent);
            button.gameObject.SetActive(true);
            button.name = item.itemName;

            SetButtonVisual(button, item.itemName, item.icon, item.itemId);
            button.onClick.AddListener(() => SelectItem(index));
        }
    }

    void SetButtonVisual(Button button, string itemName, Sprite icon, string itemId)
    {
        var card = button.GetComponent<CustomizationItemCard>();
        if (card != null)
        {
            card.Setup(this, itemName, icon, itemId, currentCategory);
            return;
        }
        TMP_Text text = button.GetComponentInChildren<TMP_Text>(true);

        if (text != null)
        {
            text.text = itemName;
            text.gameObject.SetActive(true);
        }
        else
        {
            Text legacyText = button.GetComponentInChildren<Text>(true);
            if (legacyText != null)
            {
                legacyText.text = itemName;
                legacyText.gameObject.SetActive(true);
            }
        }

        Image[] images = button.GetComponentsInChildren<Image>(true);
        Image iconImage = null;

        foreach (Image image in images)
        {
            if (image.gameObject != button.gameObject)
            {
                iconImage = image;
                break;
            }
        }

        if (iconImage == null && icon != null)
        {
            var preview = new GameObject("Item Preview", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            preview.layer = button.gameObject.layer;
            preview.transform.SetParent(button.transform, false);
            RectTransform rect = preview.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(.08f, .08f);
            rect.anchorMax = new Vector2(.92f, .92f);
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            iconImage = preview.GetComponent<Image>();
        }

        if (iconImage != null)
        {
            bool isButtonBackground = iconImage.gameObject == button.gameObject;
            if (!isButtonBackground)
                iconImage.gameObject.SetActive(icon != null);

            if (icon != null)
            {
                iconImage.sprite = icon;
                iconImage.type = Image.Type.Simple;
                iconImage.preserveAspect = true;
                iconImage.raycastTarget = false;
                RuntimeItemIconRenderer.ConfigureAnimation(iconImage, itemId);
            }
        }
    }

    void ClearButtons()
    {
        if (itemContent == null)
            return;

        for (int i = itemContent.childCount - 1; i >= 0; i--)
        {
            itemContent.GetChild(i).gameObject.SetActive(false);
            Destroy(itemContent.GetChild(i).gameObject);
        }
    }


    // =====================================================
    // SELECTION / PREVIEW
    // =====================================================

    void SelectItem(int index)
    {
        CategoryData data = GetCurrentCategory();

        if (data == null ||
            data.items == null ||
            index < 0 ||
            index >= data.items.Length)
            return;

        selectedItem = index;

        // Only objects from CURRENT category are changed here.
        PreviewSelectedItem();
        RefreshUI();
    }

    void PreviewSelectedItem()
    {
        CategoryData data = GetCurrentCategory();

        if (data == null ||
            data.items == null ||
            selectedItem < 0 ||
            selectedItem >= data.items.Length)
            return;

        CustomizationItem item = data.items[selectedItem];

        if (currentCategory == Category.Skates)
        {
            if (playerController != null)
            {
                playerController.SetCustomizationSkatePreview(
                    item.objectsToEnable,
                    true
                );
            }
            else
            {
                ApplyCategory(skates, selectedItem);
            }

            return;
        }

        // Head selection only swaps Head objects.
        // Body selection only swaps Body objects.
        // Bag selection only swaps Bag objects.
        ApplyCategory(data, selectedItem);
    }

    void SelectNone()
    {
        CategoryData data = GetCurrentCategory();

        // Category with a default item can NEVER become empty.
        if (CategoryMustHaveItem(data))
            return;

        selectedItem = -1;
        SetEquippedIndex(-1);
        ItemManager.Instance?.Equip(currentCategory, "");

        if (currentCategory == Category.Skates)
        {
            if (playerController != null)
            {
                playerController.SetEquippedSkate(null);
                playerController.SetCustomizationSkatePreview(null, false);
            }
            else
            {
                ApplyCategory(skates, -1);
            }
        }
        else
        {
            ApplyCategory(data, -1);
        }

        RefreshUI();
    }


    // =====================================================
    // EQUIP
    // =====================================================

    void EquipSelectedItem()
    {
        CategoryData data = GetCurrentCategory();

        if (data == null ||
            data.items == null ||
            selectedItem < 0 ||
            selectedItem >= data.items.Length)
            return;

        CustomizationItem selected = data.items[selectedItem];
        if (ItemManager.Instance != null && !ItemManager.Instance.IsOwned(selected.itemId))
        {
            RefreshUI();
            return;
        }

        // Clicking EQUIP on the already equipped item does nothing.
        // There is no UNEQUIP toggle anymore.
        if (GetEquippedIndex() == selectedItem)
        {
            PreviewSelectedItem();
            RefreshUI();
            return;
        }

        SetEquippedIndex(selectedItem);
        ItemManager.Instance?.Equip(currentCategory, selected.itemId);

        if (currentCategory == Category.Skates && playerController != null)
        {
            playerController.SetEquippedSkate(
                data.items[selectedItem].objectsToEnable
            );
        }

        PreviewSelectedItem();
        RefreshUI();
    }


    // =====================================================
    // RESTORE EQUIPPED ITEMS
    // =====================================================

    void RestoreCategory(Category category)
    {
        CategoryData data = GetCategoryData(category);
        int equipped = GetEquippedIndex(category);

        if (category == Category.Skates)
        {
            if (playerController != null)
            {
                playerController.SetCustomizationSkatePreview(null, false);
                playerController.SetEquippedSkate(
                    GetItemObjects(skates, equippedSkates)
                );
            }
            else
            {
                ApplyCategory(skates, -1);
            }

            return;
        }

        ApplyCategory(data, equipped);
    }

    void RestoreAllEquipped()
    {
        ApplyCategory(headAccessories, equippedHead);
        ApplyCategory(body, equippedBody);
        ApplyCategory(bags, equippedBag);

        if (playerController != null)
        {
            playerController.SetCustomizationSkatePreview(null, false);
            playerController.SetEquippedSkate(
                GetItemObjects(skates, equippedSkates)
            );
        }
    }

    void OnDisable()
    {
        RestoreAllEquipped();
        categoryInitialized = false;
    }


    // =====================================================
    // CATEGORY VISIBILITY
    // =====================================================

    void ApplyCategory(CategoryData category, int index)
    {
        if (category == null || category.items == null)
            return;

        // IMPORTANT:
        // This loops ONLY through the supplied category.
        // It does not disable Head when changing Body, etc.
        for (int i = 0; i < category.items.Length; i++)
        {
            bool active = i == index;
            SetItemActive(category.items[i], active, category);
        }
    }

    void SetItemActive(
        CustomizationItem item,
        bool active,
        CategoryData changingCategory)
    {
        if (item == null || item.objectsToEnable == null)
            return;

        foreach (GameObject obj in item.objectsToEnable)
        {
            if (obj == null)
                continue;

            // If the exact same object is also being used by an equipped item
            // in another category, never turn it off from this category.
            if (!active && IsUsedByAnotherEquippedCategory(obj, changingCategory))
                continue;

            obj.SetActive(active);
        }
    }

    bool IsUsedByAnotherEquippedCategory(
        GameObject obj,
        CategoryData changingCategory)
    {
        if (headAccessories != changingCategory &&
            ItemContainsObject(headAccessories, equippedHead, obj))
            return true;

        if (body != changingCategory &&
            ItemContainsObject(body, equippedBody, obj))
            return true;

        if (bags != changingCategory &&
            ItemContainsObject(bags, equippedBag, obj))
            return true;

        // Skates are handled by PlayerController because their visibility
        // also depends on skate mode / customization preview.

        return false;
    }

    bool ItemContainsObject(
        CategoryData category,
        int index,
        GameObject obj)
    {
        GameObject[] objects = GetItemObjects(category, index);

        if (objects == null)
            return false;

        foreach (GameObject itemObject in objects)
        {
            if (itemObject == obj)
                return true;
        }

        return false;
    }

    GameObject[] GetItemObjects(CategoryData category, int index)
    {
        if (category == null ||
            category.items == null ||
            index < 0 ||
            index >= category.items.Length)
            return null;

        return category.items[index].objectsToEnable;
    }


    // =====================================================
    // UI
    // =====================================================

    void RefreshUI()
    {
        var currentData = GetCurrentCategory();
        if (collectionTitle != null) collectionTitle.text = new[] { "HEAD GEAR", "RACER BODIES", "BACKPACKS", "SKATES" }[(int)currentCategory];
        if (collectionCount != null) collectionCount.text = (currentData?.items?.Length ?? 0) + " STYLES";
        if (itemContent != null)
            foreach (var card in itemContent.GetComponentsInChildren<CustomizationItemCard>()) card.RefreshState();
        CategoryData data = GetCurrentCategory();

        if (selectedItem < 0)
        {
            if (selectedItemNameText != null)
                selectedItemNameText.text = "None";

            if (equipButtonText != null)
                equipButtonText.text = "EQUIP";

            if (equipButton != null)
                equipButton.interactable = false;

            return;
        }

        if (data == null ||
            data.items == null ||
            selectedItem >= data.items.Length)
            return;

        if (selectedItemNameText != null)
            selectedItemNameText.text = data.items[selectedItem].itemName;

        bool alreadyEquipped = GetEquippedIndex() == selectedItem;
        bool owned = ItemManager.Instance == null || ItemManager.Instance.IsOwned(data.items[selectedItem].itemId);

        if (equipButtonText != null)
        {
            equipButtonText.text = !owned ? "LOCKED" : alreadyEquipped ? "EQUIPPED" : "EQUIP";
        }

        // Already-equipped item cannot be deselected using the Equip button.
        if (equipButton != null)
            equipButton.interactable = owned && !alreadyEquipped;
    }


    // =====================================================
    // DATA HELPERS
    // =====================================================

    CategoryData GetCurrentCategory()
    {
        return GetCategoryData(currentCategory);
    }

    public bool IsItemSelected(string itemId)
    {
        if (selectedItem < 0) return string.IsNullOrEmpty(itemId);
        var data = GetCurrentCategory();
        return data?.items != null && selectedItem < data.items.Length && data.items[selectedItem]?.itemId == itemId;
    }

    public bool IsItemEquipped(Category category, string itemId)
    {
        var data = GetCategoryData(category);
        int index = GetEquippedIndex(category);
        if (index < 0) return string.IsNullOrEmpty(itemId);
        return data?.items != null && index < data.items.Length && data.items[index]?.itemId == itemId;
    }

    CategoryData GetCategoryData(Category category)
    {
        switch (category)
        {
            case Category.Head:
                return headAccessories;

            case Category.Body:
                return body;

            case Category.Bag:
                return bags;

            case Category.Skates:
                return skates;
        }

        return null;
    }

    int GetEquippedIndex()
    {
        return GetEquippedIndex(currentCategory);
    }

    public int GetEquippedIndex(Category category)
    {
        switch (category)
        {
            case Category.Head:
                return equippedHead;

            case Category.Body:
                return equippedBody;

            case Category.Bag:
                return equippedBag;

            case Category.Skates:
                return equippedSkates;
        }

        return -1;
    }

    void SetEquippedIndex(int index)
    {
        switch (currentCategory)
        {
            case Category.Head:
                equippedHead = index;
                break;

            case Category.Body:
                equippedBody = index;
                break;

            case Category.Bag:
                equippedBag = index;
                break;

            case Category.Skates:
                equippedSkates = index;
                break;
        }
    }

    public void RefreshFromInventory()
    {
        if (!initialized || ItemManager.Instance == null) return;
        equippedHead = StoredIndex(Category.Head, headAccessories, equippedHead);
        equippedBody = StoredIndex(Category.Body, body, equippedBody);
        equippedBag = StoredIndex(Category.Bag, bags, equippedBag);
        equippedSkates = StoredIndex(Category.Skates, skates, equippedSkates);
        ApplyCategory(headAccessories, equippedHead);
        ApplyCategory(body, equippedBody);
        ApplyCategory(bags, equippedBag);
        ApplyEquippedItemsToPlayer();
        if (categoryInitialized)
        {
            selectedItem = GetEquippedIndex();
            BuildButtons(GetCurrentCategory());
            RefreshUI();
        }
    }

    int StoredIndex(Category category, CategoryData data, int fallback)
    {
        string id = ItemManager.Instance.EquippedId(category);
        if (string.IsNullOrEmpty(id)) return -1;
        if (data?.items == null) return fallback;
        for (int i = 0; i < data.items.Length; i++)
            if (data.items[i]?.itemId == id && ItemManager.Instance.IsOwned(id)) return i;
        return fallback;
    }
}
