using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace HitBoss.Purchases
{
    public sealed class GemPackCard : MonoBehaviour
    {
        public TMP_Text packName, price, buttonLabel;
        public Button buyButton;
        string productId;
        GemPurchaseManager manager;
        public void Setup(string id)
        {
            productId = id;
            packName.text = GemProducts.Amount(id).ToString("N0") + " GEMS";
            if (manager != null) manager.Changed -= Refresh;
            manager = GemPurchaseManager.Instance;
            if (manager != null) manager.Changed += Refresh;
            buyButton.onClick.RemoveAllListeners();
            buyButton.onClick.AddListener(() => manager?.Buy(productId));
            Refresh();
        }
        void Refresh()
        {
            price.text = manager != null ? manager.Price(productId) : "UNAVAILABLE";
            buyButton.interactable = manager != null && manager.CanBuy(productId);
            buttonLabel.text = manager != null ? manager.BuyLabel(productId) : "UNAVAILABLE";
        }
        void OnDestroy() { if (manager != null) manager.Changed -= Refresh; }
    }
}
