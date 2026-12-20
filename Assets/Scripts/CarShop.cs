using System.Collections.Generic;
using UnityEngine;

namespace ClownTaxi.Runtime
{
    [DisallowMultipleComponent]
    [AddComponentMenu("Clown Taxi/Car Shop")]
    [DefaultExecutionOrder(200)]
    public sealed class CarShop : MonoBehaviour
    {
        [SerializeField] private List<ShopItem> catalog = new List<ShopItem>();
        [SerializeField, HideInInspector] private bool catalogInitialized;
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
        private static int favorPoints; //eilaf added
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
        public IReadOnlyList<ShopItem> Catalog => catalog;
        public int FavorPoints => favorPoints; //eilaf added
        public float SpeedMultiplier => speedMultiplier;
        public float AccelerationMultiplier => accelerationMultiplier;
        public int ComfortBonus => comfortBonus;
        public float CollisionPenaltyMultiplier => collisionPenaltyMultiplier;
        public float RideQualityBonus => rideQualityBonus;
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
            rideQualityBonus = 0f;
        }

        private void Awake()
        {
            shops.Add(this);
            if (instance == null)
                instance = this;
            if (entranceCollider == null)
                entranceCollider = GetComponentInChildren<Collider>();
        }

        private void OnValidate()
        {
            if (!catalogInitialized && catalog != null && catalog.Count > 0)
                catalogInitialized = true;
        }

        private void Start()
        {
            taxi = TaxiController.Instance;
            player = FindAnyObjectByType<FirstPersonPlayer>();
            if (taxi == null)
            {
                Debug.LogWarning("Car Shop requires a taxi in the scene.", this);
                return;
            }
            GameMenu.EnsureInstance();
            if (entranceCollider == null)
                Debug.LogWarning("Assign an entrance collider to Car Shop for contact or raycast interaction.", this);
        }

        private void Update()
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

        public bool IsOwned(ShopItem item) => item != null && owned.Contains(item);

        public bool TryPurchase(ShopItem item)
        {
            if (item == null || !catalog.Contains(item) || owned.Contains(item) || instance != this ||
                !GameMenu.IsShopOpen || !CanShop || !BalanceAccount.EnsureInstance().TrySpend(item.Price))
                return false;
            owned.Add(item);
            speedMultiplier *= item.SpeedMultiplier;
            accelerationMultiplier *= item.AccelerationMultiplier;
            comfortBonus += item.ComfortBonus;
            collisionPenaltyMultiplier *= item.CollisionPenaltyMultiplier;
            rideQualityBonus += item.RideQualityBonus;
            //favorPoints += item.FavorPoints; //eilaf added

            GameObject visual = item.Install(taxi);
            if (visual != null)
                interiorVisuals.Add(visual);
            return true;
        }

        private void OnDestroy()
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
