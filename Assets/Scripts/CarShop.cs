using System.Collections.Generic;
using UnityEngine;

namespace ClownTaxi.Runtime
{
    [DisallowMultipleComponent]
    [AddComponentMenu("Clown Taxi/Car Shop")]
    [DefaultExecutionOrder(200)]
    public class CarShop : MonoBehaviour
    {
        [SerializeField] private List<ShopItem> catalog = new List<ShopItem>();
        [SerializeField, HideInInspector] private bool catalogInitialized;
        [SerializeField, HideInInspector] private bool useHierarchyCatalog;
        [SerializeField] private Transform itemsRoot;
        [SerializeField] private ShopMenuView menuView;
        [Header("Shop Entrance")]
        [SerializeField] private Collider entranceCollider;
        [SerializeField] private bool openOnContact = true;
        [SerializeField] private bool allowOnFoot = true;
        [SerializeField, Min(0f)] private float contactDistance = 1f;
        [SerializeField, Min(0.1f)] private float interactionDistance = 5f;
        [SerializeField, Min(0f)] private float maximumTaxiSpeed = 2f;

        private static readonly List<CarShop> shops = new List<CarShop>();
        private static readonly HashSet<ShopItem> owned = new HashSet<ShopItem>();
        private static CarShop instance;
        private static float speedMultiplier = 1f;
        private static float accelerationMultiplier = 1f;
        private static int comfortBonus;
        private static float collisionPenaltyMultiplier = 1f;
        private static float rideQualityBonus;
        private static bool hasClownHorn;
        private static ShopItem sharedHornUpgrade;
        private static int favorPoints;
        private readonly List<ShopItem> hierarchyCatalog = new List<ShopItem>();
        private readonly List<ShopItem> defaultCatalog = new List<ShopItem>();
        private readonly List<GameObject> interiorVisuals = new List<GameObject>();
        private TaxiController taxi;
        private bool visitUsed;
        private FirstPersonPlayer player;

        public static CarShop Instance
        {
            get
            {
                if (GameMenu.IsPlaying && (instance == null || !instance.CanOpen))
                {
                    foreach (CarShop shop in shops)
                    {
                        if (shop != null && shop.CanOpen)
                        {
                            instance = shop;
                            break;
                        }
                    }
                }
                return instance;
            }
        }
        public IReadOnlyList<ShopItem> Catalog
        {
            get
            {
                if (!useHierarchyCatalog)
                {
                    defaultCatalog.Clear();
                    bool hasHorn = false;
                    foreach (ShopItem item in catalog)
                    {
                        if (item == null)
                            continue;
                        defaultCatalog.Add(item);
                        hasHorn |= item.UpgradesHorn;
                    }
                    if (!hasHorn)
                    {
                        if (sharedHornUpgrade == null)
                            sharedHornUpgrade = Resources.Load<ShopItem>("Clown Horn");
                        if (sharedHornUpgrade != null && !defaultCatalog.Contains(sharedHornUpgrade))
                            defaultCatalog.Add(sharedHornUpgrade);
                    }
                    return defaultCatalog;
                }
                hierarchyCatalog.Clear();
                foreach (ShopItem item in catalog)
                    if (item != null && !hierarchyCatalog.Contains(item))
                        hierarchyCatalog.Add(item);
                if (itemsRoot != null)
                {
                    foreach (ShopItem item in itemsRoot.GetComponentsInChildren<ShopItem>())
                        if (item.isActiveAndEnabled && item.GetComponentInParent<CarShop>() == this &&
                            !hierarchyCatalog.Contains(item))
                            hierarchyCatalog.Add(item);
                }
                return hierarchyCatalog;
            }
        }
        public bool UsesHierarchyCatalog => useHierarchyCatalog;
        public Transform ItemsRoot => itemsRoot;
        public ShopMenuView MenuView => menuView;
        public Collider EntranceCollider => entranceCollider;

        protected void InitializeEmptyShop()
        {
            useHierarchyCatalog = true;
            catalogInitialized = true;
        }

        public void ConfigureHierarchy(Transform items, ShopMenuView view)
        {
            InitializeEmptyShop();
            itemsRoot = items;
            menuView = view;
            if (entranceCollider == null)
                entranceCollider = GetComponentInChildren<Collider>();
        }
        public int FavorPoints => favorPoints;
        public float SpeedMultiplier => speedMultiplier;
        public float AccelerationMultiplier => accelerationMultiplier;
        public int ComfortBonus => comfortBonus;
        public float CollisionPenaltyMultiplier => collisionPenaltyMultiplier;
        public float RideQualityBonus => rideQualityBonus;
        public bool HasClownHorn => hasClownHorn;
        public static bool ClownHornUnlocked => hasClownHorn;
        private bool CanShop => isActiveAndEnabled && taxi != null && player != null && !taxi.HasPassenger &&
            !taxi.CutsceneActive && !DayNightSystem.IsResting && Mathf.Abs(taxi.Speed) <= maximumTaxiSpeed &&
            (taxi.IsOccupied || allowOnFoot);
        public bool CanOpen => !visitUsed && CanShop && (IsInContact() || IsLookTarget(player.ViewCamera));

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetInstance()
        {
            instance = null;
            shops.Clear();
            owned.Clear();
            speedMultiplier = accelerationMultiplier = collisionPenaltyMultiplier = 1f;
            comfortBonus = 0;
            favorPoints = 0;
            rideQualityBonus = 0f;
            hasClownHorn = false;
            sharedHornUpgrade = null;
        }

        protected virtual void Awake()
        {
            shops.Add(this);
            if (instance == null)
                instance = this;
            if (entranceCollider == null)
                entranceCollider = GetComponentInChildren<Collider>();
        }

        protected virtual void OnValidate()
        {
            if (!catalogInitialized && catalog != null && catalog.Count > 0)
                catalogInitialized = true;
        }

        protected virtual void Start()
        {
            taxi = TaxiController.Instance;
            player = FindAnyObjectByType<FirstPersonPlayer>();
            if (taxi == null)
            {
                Debug.LogWarning("Shop requires a taxi in the scene.", this);
                return;
            }
            GameMenu.EnsureInstance();
            if (entranceCollider == null)
                Debug.LogWarning("Assign an entrance collider to the shop for contact or raycast interaction.", this);
        }

        protected virtual void Update()
        {
            if (taxi == null || player == null)
                return;
            bool inContact = IsInContact();
            if (!inContact)
                visitUsed = false;
            if (openOnContact && inContact && GameMenu.IsPlaying && CanOpen)
            {
                instance = this;
                GameMenu.OpenShop();
            }
        }

        private bool IsInContact()
        {
            if (entranceCollider == null || !entranceCollider.enabled || !entranceCollider.gameObject.activeInHierarchy ||
                taxi == null || player == null)
                return false;
            Vector3 position = taxi.IsOccupied ? taxi.transform.position : player.transform.position;
            Vector3 entrance = entranceCollider.ClosestPoint(position);
            return taxi.IsOccupied ? taxi.IsNearPickupPoint(entrance, contactDistance) :
                allowOnFoot && Vector3.Distance(position, entrance) <= contactDistance;
        }

        private bool IsLookTarget(Camera camera)
        {
            if (camera == null || entranceCollider == null || !entranceCollider.enabled)
                return false;
            RaycastHit[] hits = Physics.RaycastAll(camera.transform.position, camera.transform.forward,
                interactionDistance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide);
            float nearest = float.PositiveInfinity;
            Collider target = null;
            foreach (RaycastHit hit in hits)
            {
                if (hit.collider.GetComponentInParent<TaxiController>() != null ||
                    hit.collider.GetComponentInParent<FirstPersonPlayer>() != null ||
                    (hit.collider.isTrigger && hit.collider != entranceCollider) || hit.distance >= nearest)
                    continue;
                nearest = hit.distance;
                target = hit.collider;
            }
            return target == entranceCollider;
        }

        public bool TryInteract(FirstPersonPlayer actor)
        {
            if (actor != player || !GameMenu.IsPlaying || !CanShop || !IsLookTarget(actor.ViewCamera))
                return false;
            visitUsed = false;
            instance = this;
            GameMenu.OpenShop();
            return GameMenu.IsShopOpen;
        }

        public bool HudPromptVisible => instance == this && CanShop && IsLookTarget(player.ViewCamera);

        private void OnDrawGizmosSelected()
        {
            Collider entrance = entranceCollider != null ? entranceCollider : GetComponentInChildren<Collider>();
            if (entrance == null)
                return;
            Gizmos.color = new Color(1f, 0.77f, 0.19f);
            Gizmos.DrawWireCube(entrance.bounds.center, entrance.bounds.size + Vector3.one * contactDistance * 2f);
        }

        internal void BeginVisit()
        {
            visitUsed = true;
        }

        public bool IsOwned(ShopItem item) => item != null && !item.IsConsumable && owned.Contains(item);

        public bool CanUse(ShopItem item)
        {
            if (item == null)
                return false;
            if (item.ForcesSleep)
                return DayNightSystem.EnsureInstance().CanForceSleep;
            return !item.IsConsumable || item.EnergyRestored <= 0f ||
                (DayNightSystem.Instance != null && !DayNightSystem.Instance.IsSleeping &&
                DayNightSystem.Instance.Energy < DayNightSystem.Instance.MaximumEnergy);
        }

        public bool TryPurchase(ShopItem item)
        {
            bool listed = false;
            foreach (ShopItem entry in Catalog)
                listed |= entry == item;
            if (item == null || !listed || IsOwned(item) || !CanUse(item) || instance != this ||
                !GameMenu.IsShopOpen || !CanShop || !BalanceAccount.EnsureInstance().TrySpend(item.Price))
                return false;
            if (item.ForcesSleep)
            {
                DayNightSystem.EnsureInstance().ForceSleep();
                return true;
            }
            if (item.EnergyRestored > 0f)
                DayNightSystem.EnsureInstance().RestoreEnergy(item.EnergyRestored);
            if (item.IsConsumable)
                return true;
            owned.Add(item);
            speedMultiplier *= item.SpeedMultiplier;
            accelerationMultiplier *= item.AccelerationMultiplier;
            comfortBonus += item.ComfortBonus;
            collisionPenaltyMultiplier *= item.CollisionPenaltyMultiplier;
            rideQualityBonus += item.RideQualityBonus;
            if (item.UpgradesHorn)
                hasClownHorn = true;
            GameObject visual = item.Install(taxi);
            if (visual != null)
                interiorVisuals.Add(visual);
            return true;
        }

        public static List<string> GetOwnedItemIds()
        {
            List<string> ids = new List<string>();
            foreach (ShopItem item in owned)
            {
                if (item == null)
                    continue;
                string id = GetItemId(item);
                if (!string.IsNullOrEmpty(id) && !ids.Contains(id))
                    ids.Add(id);
            }
            return ids;
        }

        public static void RestoreOwnedItems(IReadOnlyList<string> itemIds)
        {
            if (itemIds == null || itemIds.Count == 0)
                return;
            HashSet<string> wanted = new HashSet<string>(itemIds);
            TaxiController activeTaxi = TaxiController.Instance;
            foreach (CarShop shop in shops)
            {
                if (shop == null)
                    continue;
                foreach (ShopItem item in shop.Catalog)
                {
                    if (item == null || item.IsConsumable || owned.Contains(item))
                        continue;
                    if (!wanted.Contains(GetItemId(item)))
                        continue;
                    owned.Add(item);
                    speedMultiplier *= item.SpeedMultiplier;
                    accelerationMultiplier *= item.AccelerationMultiplier;
                    comfortBonus += item.ComfortBonus;
                    collisionPenaltyMultiplier *= item.CollisionPenaltyMultiplier;
                    rideQualityBonus += item.RideQualityBonus;
                    if (item.UpgradesHorn)
                        hasClownHorn = true;
                    GameObject visual = item.Install(shop.taxi != null ? shop.taxi : activeTaxi);
                    if (visual != null)
                        shop.interiorVisuals.Add(visual);
                }
            }
        }

        private static string GetItemId(ShopItem item)
        {
            return !string.IsNullOrWhiteSpace(item.DisplayName) ? item.DisplayName : item.name;
        }

        protected virtual void OnDestroy()
        {
            foreach (GameObject visual in interiorVisuals)
            {
                if (visual != null)
                    Destroy(visual);
            }
            shops.Remove(this);
            if (shops.Count == 0)
                ResetInstance();
            else if (instance == this)
                instance = shops.Count > 0 ? shops[0] : null;
        }
    }
}
