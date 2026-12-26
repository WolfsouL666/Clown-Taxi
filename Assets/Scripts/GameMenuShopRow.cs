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
        [SerializeField] private Image itemIcon; //supposed to be sprite

        public ShopItem Item => item;
        public Button PurchaseButton => purchaseButton;
        public Text PurchaseLabel => purchaseLabel;

        public void SetIconReference(Image image) => itemIcon = image;

        public void SetReferences(Text name, Text description, Button button, Text label)
        {
            itemName = name;
            itemDescription = description;
            purchaseButton = button;
            purchaseLabel = label;
        }

        public void Refresh()
        {
            if (itemName != null)
                itemName.text = item != null ? item.DisplayName : "Item Name";
            if (itemDescription != null)
                itemDescription.text = item != null ? item.Description : "Item description";
            if (item == null || item.Icon == null)
                return;
            foreach (Image image in GetComponentsInChildren<Image>(true))
                if (image.name == "Icon" && image.sprite == null)
                {
                    image.sprite = item.Icon;
                    image.preserveAspect = true;
                }
        }

        public void SetItem(ShopItem item)
        {
            this.item = item;
            Refresh();
            if (purchaseLabel != null)
                purchaseLabel.text = item != null ? $"{item.PurchaseVerb} / ${item.Price:0.00}" : "BUY";
            if (itemIcon != null)
            {
                itemIcon.sprite = item != null ? item.Icon : null;
                itemIcon.enabled = itemIcon.sprite != null;
            }
        }
    }
}
