using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace HitBoss.Items
{
    public sealed class CustomizationItemCard : MonoBehaviour
    {
        public Image preview;
        public Image lockIcon;
        public TMP_Text itemName;
        public TMP_Text stateText;
        public Outline selectionOutline;
        public Sprite[] categoryBackgrounds;
        PlayerCustomizationManager owner;
        PlayerCustomizationManager.Category category;
        string itemId;

        public void Setup(PlayerCustomizationManager manager, string name, Sprite fallback, string id, PlayerCustomizationManager.Category itemCategory)
        {
            owner = manager; itemId = id; category = itemCategory;
            itemName.text = string.IsNullOrEmpty(id) ? "NONE" : name.ToUpperInvariant();
            var background = GetComponent<Image>();
            int index = (int)category;
            if (categoryBackgrounds != null && index < categoryBackgrounds.Length && categoryBackgrounds[index] != null)
                background.sprite = categoryBackgrounds[index];
            preview.gameObject.SetActive(!string.IsNullOrEmpty(id));
            if (!string.IsNullOrEmpty(id))
            {
                preview.sprite = RuntimeItemIconRenderer.GetWheelIcon(manager, id) ?? fallback;
                preview.preserveAspect = true;
                preview.color = Color.white;
                preview.raycastTarget = false;
                RuntimeItemIconRenderer.ConfigureAnimation(preview, id, true);
            }
            RefreshState();
        }

        public void RefreshState()
        {
            if (owner == null) return;
            bool owned = string.IsNullOrEmpty(itemId) || ItemManager.Instance == null || ItemManager.Instance.IsOwned(itemId);
            bool equipped = owner.IsItemEquipped(category, itemId);
            bool selected = owner.IsItemSelected(itemId);
            stateText.text = !owned ? "LOCKED" : equipped ? "EQUIPPED" : selected ? "SELECTED" : "OWNED";
            stateText.color = equipped ? new Color(.05f,.18f,.35f) : new Color(.16f,.1f,.3f);
            lockIcon.gameObject.SetActive(!owned);
            selectionOutline.enabled = selected || equipped;
            selectionOutline.effectColor = equipped ? new Color(1,.86f,.12f,1) : new Color(.2f,1,1,1);
        }
    }
}
