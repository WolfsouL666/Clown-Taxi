using System.Collections.Generic;
using ClownTaxi.Blockout;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ClownTaxi.Runtime
{
    [DisallowMultipleComponent]
    [AddComponentMenu("Clown Taxi/City Map")]
    public sealed class CityMap : MonoBehaviour
    {
        [Header("Input")]
        [SerializeField] private Key toggleKey = Key.M;

        [Header("Editable Hierarchy")]
        [SerializeField] private GameObject root;
        [SerializeField] private Image mapImage;
        [SerializeField] private RectTransform markersContainer;
        [SerializeField] private RectTransform markerTemplate;
        [SerializeField] private Button closeButton;
        [SerializeField] private Button landmarksButton;
        [SerializeField] private Text landmarksButtonLabel;
        [SerializeField] private Text titleText;
        [SerializeField] private Text subtitleText;

        [Header("Icons")]
        [SerializeField] private Sprite carShopIcon;
        [SerializeField] private Sprite hotelIcon;
        [SerializeField] private Sprite cafeIcon;
        [SerializeField] private Sprite pizzaIcon;
        [SerializeField] private Sprite thriftIcon;
        [SerializeField] private Sprite dumpsterIcon;
        [SerializeField] private Sprite callingIcon;
        [SerializeField] private Sprite destinationIcon;
        [SerializeField] private Sprite landmarkIcon;
        [SerializeField] private Sprite playerIcon;
        [SerializeField] private Sprite taxiIcon;

        [Header("Marker Colors")]
        [SerializeField] private Color carShopColor = new Color(1f, 0.77f, 0.19f);
        [SerializeField] private Color hotelColor = new Color(0.32f, 0.64f, 0.85f);
        [SerializeField] private Color foodColor = new Color(1f, 0.55f, 0.35f);
        [SerializeField] private Color thriftColor = new Color(0.8f, 0.55f, 1f);
        [SerializeField] private Color dumpsterColor = new Color(0.6f, 0.78f, 0.45f);
        [SerializeField] private Color callingColor = new Color(1f, 0.85f, 0.2f);
        [SerializeField] private Color destinationColor = new Color(0.2f, 1f, 0.35f);
        [SerializeField] private Color landmarkColor = new Color(0.74f, 0.8f, 0.88f, 0.75f);
        [SerializeField] private Color playerColor = new Color(1f, 0.32f, 0.32f);
        [SerializeField] private Color taxiColor = new Color(1f, 0.6f, 0.2f);

        [Header("Marker Sizes")]
        [SerializeField, Min(8f)] private float shopMarkerSize = 38f;
        [SerializeField, Min(4f)] private float landmarkSize = 10f;
        [SerializeField, Min(8f)] private float callingSize = 18f;
        [SerializeField, Min(8f)] private float destinationSize = 22f;
        [SerializeField, Min(8f)] private float playerSize = 24f;
        [SerializeField] private bool showLandmarks;

        [Header("Generated Map")]
        [SerializeField, Range(64, 2048)] private int textureSize = 512;
        [SerializeField, Min(0f)] private float worldPadding = 16f;
        [SerializeField] private Color backgroundColor = new Color(0.04f, 0.055f, 0.08f);
        [SerializeField] private Color gridColor = new Color(0.055f, 0.075f, 0.105f);
        [SerializeField] private Color buildingColor = new Color(0.1f, 0.12f, 0.17f);
        [SerializeField] private Color sidewalkColor = new Color(0.18f, 0.21f, 0.27f);
        [SerializeField] private Color roadColor = new Color(0.32f, 0.36f, 0.44f);

        [Header("Custom Map Art")]
        [SerializeField] private bool useCustomWorldBounds;
        [SerializeField] private Vector2 customWorldMin = new Vector2(-200f, -200f);
        [SerializeField] private Vector2 customWorldMax = new Vector2(200f, 200f);

        private struct Entry
        {
            public Vector3 position;
            public Sprite icon;
            public Color color;
            public string label;
            public float size;
            public float rotation;
            public bool clamp;
        }

        private sealed class Marker
        {
            public GameObject gameObject;
            public RectTransform rect;
            public RectTransform iconRect;
            public Image icon;
            public Text label;
            public RectTransform labelRect;
        }

        private static CityMap instance;

        private readonly List<Entry> landmarks = new List<Entry>();
        private readonly List<Entry> places = new List<Entry>();
        private readonly List<Entry> live = new List<Entry>();
        private readonly List<PassengerNpc> passengers = new List<PassengerNpc>();
        private readonly List<Marker> markers = new List<Marker>();
        private FirstPersonPlayer player;
        private Vector2 worldMin;
        private Vector2 worldSpan = Vector2.one;
        private bool boundsReady;
        private Texture2D generatedTexture;
        private Sprite generatedSprite;
        private Texture2D shapeTexture;
        private Sprite dotSprite;
        private Sprite arrowSprite;

        public static bool IsOpen { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetState()
        {
            IsOpen = false;
            instance = null;
            SceneManager.sceneLoaded -= SceneLoaded;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Initialize()
        {
            SceneManager.sceneLoaded -= SceneLoaded;
            SceneManager.sceneLoaded += SceneLoaded;
            EnsureMap();
        }

        private static void SceneLoaded(Scene scene, LoadSceneMode mode) => EnsureMap();

        private static void EnsureMap()
        {
            if (instance != null || FindAnyObjectByType<CityMap>(FindObjectsInactive.Include) != null)
                return;
            CityMap prefab = Resources.Load<CityMap>("CityMap");
            if (prefab == null)
                return;
            CityMap map = Instantiate(prefab);
            map.name = prefab.name;
        }

        public static void CloseMap()
        {
            if (instance != null)
                instance.SetOpen(false);
            else
                IsOpen = false;
        }

        private void Awake()
        {
            if (instance != null && instance != this)
            {
                Destroy(gameObject);
                return;
            }
            instance = this;
            CreateShapes();
            if (closeButton != null)
                closeButton.onClick.AddListener(CloseMap);
            if (landmarksButton != null)
                landmarksButton.onClick.AddListener(ToggleLandmarks);
            UpdateLandmarksButtonLabel();
            if (markerTemplate != null)
                markerTemplate.gameObject.SetActive(false);
            if (root != null)
                root.SetActive(false);
            IsOpen = false;
        }

        private void Update()
        {
            if (IsOpen && (!GameMenu.IsPlaying || DayNightSystem.IsResting))
            {
                SetOpen(false);
                return;
            }
            if (Keyboard.current != null && toggleKey != Key.None && Keyboard.current[toggleKey].wasPressedThisFrame)
            {
                if (IsOpen)
                    SetOpen(false);
                else if (CanOpen())
                    SetOpen(true);
            }
            if (IsOpen)
                Refresh();
        }

        private bool CanOpen()
        {
            TaxiController taxi = TaxiController.Instance;
            return GameMenu.IsPlaying && !DayNightSystem.IsResting && (taxi == null || !taxi.CutsceneActive);
        }

        private void SetOpen(bool open)
        {
            IsOpen = open;
            if (root != null)
                root.SetActive(open);
            if (open)
            {
                PrepareMap();
                Refresh();
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
            else if (GameMenu.IsPlaying)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
        }

        private void ToggleLandmarks()
        {
            showLandmarks = !showLandmarks;
            UpdateLandmarksButtonLabel();
            CollectPlaces();
            Refresh();
        }

        private void UpdateLandmarksButtonLabel()
        {
            if (landmarksButtonLabel != null)
                landmarksButtonLabel.text = showLandmarks ? "Hide Landmarks" : "Show Landmarks";
        }

        private void PrepareMap()
        {
            CollectPlaces();
            if (!boundsReady)
            {
                ComputeBounds();
                boundsReady = true;
            }
            if (mapImage != null && mapImage.sprite == null)
            {
                GenerateTexture();
                mapImage.sprite = generatedSprite;
                mapImage.color = Color.white;
            }
        }

        private void CollectPlaces()
        {
            places.Clear();
            landmarks.Clear();
            foreach (CarShop shop in FindObjectsByType<CarShop>())
            {
                if (shop == null || !shop.isActiveAndEnabled)
                    continue;
                Vector3 position = shop.EntranceCollider != null ? shop.EntranceCollider.bounds.center : shop.transform.position;
                Entry entry = DescribeShop(shop, position);
                if (IsNearDuplicate(places, entry, 8f))
                    continue;
                places.Add(entry);
            }

            if (showLandmarks)
            {
                foreach (BlockoutMarker marker in FindObjectsByType<BlockoutMarker>())
                {
                    if (marker == null || marker.kind != BlockoutMarkerKind.DropOff || string.IsNullOrWhiteSpace(marker.locationName) ||
                        marker.GetComponentInParent<PassengerNpc>() != null)
                        continue;
                    Entry entry = CreateEntry(marker.transform.position, landmarkIcon, landmarkColor, marker.locationName.ToUpperInvariant(), landmarkSize);
                    if (!IsNearDuplicate(landmarks, entry, 30f))
                        landmarks.Add(entry);
                }
            }

            passengers.Clear();
            passengers.AddRange(FindObjectsByType<PassengerNpc>());
            if (player == null)
                player = FindAnyObjectByType<FirstPersonPlayer>();
        }

        private Entry DescribeShop(CarShop shop, Vector3 position)
        {
            if (!(shop is Shop typed))
                return CreateEntry(position, carShopIcon, carShopColor, carShopIcon != null ? string.Empty : "CAR UPGRADES", shopMarkerSize);
            string key = (typed.MenuTemplate != null ? typed.MenuTemplate.name : shop.name).ToLowerInvariant();
            if (key.Contains("hotel"))
                return CreateEntry(position, hotelIcon, hotelColor, hotelIcon != null ? string.Empty : "HOTEL", shopMarkerSize);
            if (key.Contains("cafe"))
                return CreateEntry(position, cafeIcon, foodColor, cafeIcon != null ? string.Empty : "CAFE", shopMarkerSize);
            if (key.Contains("pizz"))
                return CreateEntry(position, pizzaIcon, foodColor, pizzaIcon != null ? string.Empty : "PIZZERIA", shopMarkerSize);
            if (key.Contains("thrift"))
                return CreateEntry(position, thriftIcon, thriftColor, thriftIcon != null ? string.Empty : "THRIFT SHOP", shopMarkerSize);
            if (key.Contains("dump"))
                return CreateEntry(position, dumpsterIcon, dumpsterColor, dumpsterIcon != null ? string.Empty : "DUMPSTER", shopMarkerSize);
            if (key.Contains("car"))
                return CreateEntry(position, carShopIcon, carShopColor, carShopIcon != null ? string.Empty : "CAR UPGRADES", shopMarkerSize);
            return CreateEntry(position, null, landmarkColor, key.ToUpperInvariant(), shopMarkerSize * 0.45f);
        }

        private static Entry CreateEntry(Vector3 position, Sprite icon, Color color, string label, float size)
        {
            return new Entry
            {
                position = position,
                icon = icon,
                color = color,
                label = label,
                size = size
            };
        }

        private static bool IsNearDuplicate(List<Entry> entries, Entry entry, float distance)
        {
            foreach (Entry existing in entries)
            {
                Vector3 offset = existing.position - entry.position;
                offset.y = 0f;
                if (existing.label == entry.label && offset.sqrMagnitude < distance * distance)
                    return true;
            }
            return false;
        }

        private void ComputeBounds()
        {
            if (useCustomWorldBounds)
            {
                worldMin = Vector2.Min(customWorldMin, customWorldMax);
                worldSpan = Vector2.Max(Vector2.one, Vector2.Max(customWorldMin, customWorldMax) - worldMin);
                return;
            }

            bool any = false;
            Bounds bounds = default;
            void Add(Bounds area)
            {
                if (!any)
                {
                    bounds = area;
                    any = true;
                }
                else
                    bounds.Encapsulate(area);
            }

            foreach (Collider road in StreetNetwork.Roads)
                if (road != null)
                    Add(road.bounds);
            foreach (Collider sidewalk in StreetNetwork.Sidewalks)
                if (sidewalk != null)
                    Add(sidewalk.bounds);
            foreach (Entry entry in places)
                Add(new Bounds(entry.position, Vector3.one));
            foreach (BlockoutMarker marker in FindObjectsByType<BlockoutMarker>())
                if (marker != null && marker.kind == BlockoutMarkerKind.DropOff)
                    Add(new Bounds(marker.transform.position, Vector3.one));
            if (TaxiController.Instance != null)
                Add(new Bounds(TaxiController.Instance.transform.position, Vector3.one));
            if (!any)
                bounds = new Bounds(Vector3.zero, Vector3.one * 100f);

            float spanX = bounds.size.x + worldPadding * 2f;
            float spanZ = bounds.size.z + worldPadding * 2f;
            float aspect = 1f;
            if (markersContainer != null)
            {
                Canvas.ForceUpdateCanvases();
                Rect r = markersContainer.rect;
                if (r.width > 1f && r.height > 1f)
                    aspect = r.width / r.height;
            }
            if (spanX / Mathf.Max(0.01f, spanZ) < aspect)
                spanX = spanZ * aspect;
            else
                spanZ = spanX / aspect;

            worldMin = new Vector2(bounds.center.x - spanX * 0.5f, bounds.center.z - spanZ * 0.5f);
            worldSpan = new Vector2(spanX, spanZ);
        }

        private Vector2 WorldToMap(Vector3 position)
        {
            return new Vector2((position.x - worldMin.x) / worldSpan.x, (position.z - worldMin.y) / worldSpan.y);
        }

        private void GenerateTexture()
        {
            if (generatedSprite != null)
                return;
            int width = Mathf.Clamp(textureSize, 64, 2048);
            int height = width;
            if (markersContainer != null)
            {
                Rect r = markersContainer.rect;
                if (r.width > 1f && r.height > 1f)
                    height = Mathf.Clamp(Mathf.RoundToInt(width * (r.height / r.width)), 64, 2048);
            }

            Color32[] pixels = new Color32[width * height];
            Color32 background = backgroundColor;
            Color32 grid = gridColor;
            int gridStep = Mathf.Max(16, width / 16);
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                    pixels[y * width + x] = x % gridStep == 0 || y % gridStep == 0 ? grid : background;

            foreach (Renderer building in FindObjectsByType<Renderer>())
            {
                if (building == null || !building.enabled || !building.gameObject.name.Contains("Building Block"))
                    continue;
                Bounds area = building.bounds;
                if (area.size.x > worldSpan.x * 0.4f || area.size.z > worldSpan.y * 0.4f)
                    continue;
                FillArea(pixels, width, height, area, null, buildingColor);
            }
            foreach (Collider sidewalk in StreetNetwork.Sidewalks)
                if (sidewalk != null)
                    FillArea(pixels, width, height, sidewalk.bounds, sidewalk, sidewalkColor);
            foreach (Collider road in StreetNetwork.Roads)
                if (road != null)
                    FillArea(pixels, width, height, road.bounds, road, roadColor);

            generatedTexture = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                name = "Generated City Map",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            generatedTexture.SetPixels32(pixels);
            generatedTexture.Apply(false, true);
            generatedSprite = Sprite.Create(generatedTexture, new Rect(0f, 0f, width, height), new Vector2(0.5f, 0.5f), 100f);
            generatedSprite.name = "Generated City Map";
        }

        private void FillArea(Color32[] pixels, int width, int height, Bounds area, Collider shape, Color color)
        {
            Color32 fill = color;
            int xMin = Mathf.Clamp(Mathf.FloorToInt((area.min.x - worldMin.x) / worldSpan.x * width), 0, width - 1);
            int xMax = Mathf.Clamp(Mathf.CeilToInt((area.max.x - worldMin.x) / worldSpan.x * width), 0, width - 1);
            int yMin = Mathf.Clamp(Mathf.FloorToInt((area.min.z - worldMin.y) / worldSpan.y * height), 0, height - 1);
            int yMax = Mathf.Clamp(Mathf.CeilToInt((area.max.z - worldMin.y) / worldSpan.y * height), 0, height - 1);
            for (int y = yMin; y <= yMax; y++)
            {
                for (int x = xMin; x <= xMax; x++)
                {
                    if (shape != null)
                    {
                        Vector3 point = new Vector3(worldMin.x + (x + 0.5f) / width * worldSpan.x, area.max.y,
                            worldMin.y + (y + 0.5f) / height * worldSpan.y);
                        if (!StreetNetwork.ContainsXZ(shape, point, 0f))
                            continue;
                    }
                    pixels[y * width + x] = fill;
                }
            }
        }

        private void Refresh()
        {
            live.Clear();
            live.AddRange(landmarks);
            live.AddRange(places);

            foreach (PassengerNpc npc in passengers)
            {
                if (npc == null || !npc.isActiveAndEnabled || npc.IsCollected || !npc.WantsPickup)
                    continue;
                Entry calling = CreateEntry(npc.transform.position, callingIcon, callingColor, string.Empty, callingSize);
                calling.clamp = true;
                live.Add(calling);
            }

            TaxiController taxi = TaxiController.Instance;
            DeliveryManager delivery = DeliveryManager.Instance;
            if (delivery != null && taxi != null && taxi.HasPassenger && delivery.DestinationDistance > 0.01f)
            {
                Entry drop = CreateEntry(taxi.transform.position + delivery.DestinationOffset, destinationIcon, destinationColor,
                    "DROP-OFF: " + delivery.CurrentDestinationName.ToUpperInvariant(), destinationSize);
                drop.clamp = true;
                live.Add(drop);
            }

            if (player == null)
                player = FindAnyObjectByType<FirstPersonPlayer>();
            bool onFoot = player != null && player.isActiveAndEnabled && !player.IsDriving;
            if (taxi != null)
            {
                Entry car = CreateEntry(taxi.transform.position, onFoot ? taxiIcon : playerIcon, onFoot ? taxiColor : playerColor,
                    onFoot ? "YOUR TAXI" : "YOU", playerSize);
                car.rotation = taxi.transform.eulerAngles.y;
                car.clamp = true;
                live.Add(car);
            }
            if (onFoot)
            {
                Entry you = CreateEntry(player.transform.position, playerIcon, playerColor, "YOU", playerSize);
                you.rotation = player.transform.eulerAngles.y;
                you.clamp = true;
                live.Add(you);
            }

            DrawMarkers();
            if (subtitleText != null)
                subtitleText.text = "PLACES OF INTEREST  /  [M] CLOSE";
        }

        private void DrawMarkers()
        {
            if (markersContainer == null || markerTemplate == null)
                return;
            Rect area = markersContainer.rect;
            for (int i = 0; i < live.Count; i++)
            {
                Entry entry = live[i];
                Marker marker = GetMarker(i);
                Vector2 point = WorldToMap(entry.position);
                if (entry.clamp)
                {
                    point.x = Mathf.Clamp(point.x, 0.025f, 0.975f);
                    point.y = Mathf.Clamp(point.y, 0.025f, 0.975f);
                }
                else if (point.x < 0f || point.x > 1f || point.y < 0f || point.y > 1f)
                {
                    marker.gameObject.SetActive(false);
                    continue;
                }
                marker.gameObject.SetActive(true);
                marker.rect.anchoredPosition = new Vector2((point.x - 0.5f) * area.width, (point.y - 0.5f) * area.height);

                bool authoredIcon = entry.icon != null;
                bool rotates = entry.rotation != 0f || entry.label == "YOU" || entry.label == "YOUR TAXI";
                if (marker.icon != null)
                {
                    marker.icon.sprite = authoredIcon ? entry.icon : rotates ? arrowSprite : dotSprite;
                    marker.icon.color = authoredIcon ? Color.white : entry.color;
                    marker.icon.raycastTarget = false;
                    marker.iconRect.sizeDelta = new Vector2(entry.size, entry.size);
                    marker.iconRect.localRotation = Quaternion.Euler(0f, 0f, rotates ? -entry.rotation : 0f);
                    marker.iconRect.localScale = Vector3.one;
                }
                if (marker.label != null)
                {
                    marker.label.text = entry.label;
                    marker.label.color = entry.color;
                    marker.label.gameObject.SetActive(!string.IsNullOrEmpty(entry.label));
                    marker.labelRect.anchoredPosition = new Vector2(0f, -entry.size * 0.5f - 8f);
                }
            }
            for (int i = live.Count; i < markers.Count; i++)
                markers[i].gameObject.SetActive(false);
        }

        private Marker GetMarker(int index)
        {
            while (markers.Count <= index)
            {
                RectTransform rect = Instantiate(markerTemplate, markersContainer, false);
                rect.name = "Marker";
                Transform icon = rect.Find("Icon");
                Transform label = rect.Find("Label");
                markers.Add(new Marker
                {
                    gameObject = rect.gameObject,
                    rect = rect,
                    icon = icon != null ? icon.GetComponent<Image>() : null,
                    iconRect = icon as RectTransform,
                    label = label != null ? label.GetComponent<Text>() : null,
                    labelRect = label as RectTransform
                });
            }
            return markers[index];
        }

        private void CreateShapes()
        {
            const int size = 64;
            shapeTexture = new Texture2D(size * 2, size, TextureFormat.RGBA32, false)
            {
                name = "City Map Shapes",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            Color32[] pixels = new Color32[size * 2 * size];
            Color32 clear = new Color32(255, 255, 255, 0);
            Color32 solid = new Color32(255, 255, 255, 255);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    Vector2 p = new Vector2((x + 0.5f) / size * 2f - 1f, (y + 0.5f) / size * 2f - 1f);
                    pixels[y * size * 2 + x] = p.sqrMagnitude <= 0.8f ? solid : clear;
                    bool arrow = InTriangle(p, new Vector2(0f, 0.95f), new Vector2(-0.75f, -0.85f), new Vector2(0.75f, -0.85f)) &&
                        !InTriangle(p, new Vector2(0f, -0.35f), new Vector2(-0.8f, -0.9f), new Vector2(0.8f, -0.9f));
                    pixels[y * size * 2 + x + size] = arrow ? solid : clear;
                }
            }
            shapeTexture.SetPixels32(pixels);
            shapeTexture.Apply(false, true);
            dotSprite = Sprite.Create(shapeTexture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
            arrowSprite = Sprite.Create(shapeTexture, new Rect(size, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        private static bool InTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float d1 = (p.x - b.x) * (a.y - b.y) - (a.x - b.x) * (p.y - b.y);
            float d2 = (p.x - c.x) * (b.y - c.y) - (b.x - c.x) * (p.y - c.y);
            float d3 = (p.x - a.x) * (c.y - a.y) - (c.x - a.x) * (p.y - a.y);
            bool negative = d1 < 0f || d2 < 0f || d3 < 0f;
            bool positive = d1 > 0f || d2 > 0f || d3 > 0f;
            return !(negative && positive);
        }

        private void OnDestroy()
        {
            if (instance == this)
            {
                instance = null;
                IsOpen = false;
            }
            if (closeButton != null)
                closeButton.onClick.RemoveListener(CloseMap);
            if (landmarksButton != null)
                landmarksButton.onClick.RemoveListener(ToggleLandmarks);
            if (mapImage != null && mapImage.sprite == generatedSprite)
                mapImage.sprite = null;
            if (generatedSprite != null)
                Destroy(generatedSprite);
            if (generatedTexture != null)
                Destroy(generatedTexture);
            if (dotSprite != null)
                Destroy(dotSprite);
            if (arrowSprite != null)
                Destroy(arrowSprite);
            if (shapeTexture != null)
                Destroy(shapeTexture);
        }
    }
}
