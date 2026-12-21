using UnityEngine;

namespace ClownTaxi.Runtime
{
    [DisallowMultipleComponent]
    [AddComponentMenu("Clown Taxi/Shop")]
    [DefaultExecutionOrder(200)]
    public sealed class Shop : CarShop
    {
        [SerializeField] private ShopMenuView menuTemplate;

        public ShopMenuView MenuTemplate => menuTemplate;

        private void Reset() => InitializeEmptyShop();

        protected override void OnValidate()
        {
            InitializeEmptyShop();
            base.OnValidate();
        }

        protected override void Awake()
        {
            InitializeEmptyShop();
            Transform items = ItemsRoot != null ? ItemsRoot : transform.Find("Items");
            if (items == null)
            {
                items = new GameObject("Items").transform;
                items.SetParent(transform, false);
            }
            ShopMenuView view = MenuView != null ? MenuView : GetComponentInChildren<ShopMenuView>(true);
            if (view == null && menuTemplate != null)
            {
                view = Instantiate(menuTemplate, transform, false);
                view.name = "Shop UI";
            }
            ConfigureHierarchy(items, view);
            base.Awake();
        }
    }
}
