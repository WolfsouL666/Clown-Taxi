using UnityEngine;
using UnityEngine.UI;

namespace ClownTaxi.Runtime
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(RectTransform))]
    [AddComponentMenu("UI/Game Menu Shop Row")]
    public sealed class GameMenuShopRow : MonoBehaviour
    {
        [SerializeField] private ShopItem item;
        [SerializeField] private Text itemName;
        [SerializeField] private Text itemDescription;
        [SerializeField] private Button purchaseButton;
        [SerializeField] private Text purchaseLabel;

        public ShopItem Item => item;
        public Button PurchaseButton => purchaseButton;
        public Text PurchaseLabel => purchaseLabel;

        public void SetReferences(Text name, Text description, Button button, Text label)
        {
            itemName = name;
            itemDescription = description;
            purchaseButton = button;
            purchaseLabel = label;
        }

        public void SetItem(ShopItem item)
        {
            this.item = item;
            if (itemName != null)
                itemName.text = item != null ? item.DisplayName : "Unavailable Upgrade";
            if (itemDescription != null)
                itemDescription.text = item != null ? item.Description : "This catalog entry has no upgrade assigned.";
            if (purchaseLabel != null)
                purchaseLabel.text = item != null ? $"INSTALL / ${item.Price:0.00}" : "UNAVAILABLE";
        }
    }
}
