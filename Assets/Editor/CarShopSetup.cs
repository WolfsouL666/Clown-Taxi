using System.Collections.Generic;
using ClownTaxi.Runtime;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ClownTaxi.Editor
{
    [InitializeOnLoad]
    public static class CarShopSetup
    {
        private const string Root = "Assets/CarShop";
        private static bool queued;

        static CarShopSetup()
        {
            QueueSetup();
            EditorSceneManager.sceneOpened += OnSceneOpened;
            EditorApplication.hierarchyChanged += QueueSetup;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
        }

        private static void OnSceneOpened(Scene scene, OpenSceneMode mode) => QueueSetup();

        private static void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.ExitingEditMode)
                InitializeDefaults();
        }

        private static void QueueSetup()
        {
            if (queued || EditorApplication.isPlayingOrWillChangePlaymode)
                return;
            queued = true;
            EditorApplication.delayCall += () =>
            {
                queued = false;
                if (!EditorApplication.isPlayingOrWillChangePlaymode)
                    InitializeDefaults();
            };
        }

        public static void InitializeDefaults()
        {
            if (EditorApplication.isPlaying)
                return;
            List<ShopItem> defaults = CreateDefaults();
            foreach (CarShop shop in Object.FindObjectsByType<CarShop>(FindObjectsInactive.Include))
            {
                if (shop.UsesHierarchyCatalog || EditorUtility.IsPersistent(shop) || !shop.gameObject.scene.IsValid() ||
                    PrefabStageUtility.GetPrefabStage(shop.gameObject) != null)
                    continue;
                SerializedObject serialized = new SerializedObject(shop);
                SerializedProperty catalog = serialized.FindProperty("catalog");
                SerializedProperty initialized = serialized.FindProperty("catalogInitialized");
                if (initialized.boolValue)
                    continue;
                if (catalog.arraySize == 0)
                {
                    if (defaults.Contains(null))
                        continue;
                    Undo.RecordObject(shop, "Initialize Shop Catalog");
                    catalog.arraySize = defaults.Count;
                    for (int i = 0; i < defaults.Count; i++)
                        catalog.GetArrayElementAtIndex(i).objectReferenceValue = defaults[i];
                }
                initialized.boolValue = true;
                serialized.ApplyModifiedProperties();
                PrefabUtility.RecordPrefabInstancePropertyModifications(shop);
                EditorSceneManager.MarkSceneDirty(shop.gameObject.scene);
            }
        }

        public static void RestoreSelectedCatalogs()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                return;
            List<ShopItem> defaults = CreateDefaults();
            if (defaults.Contains(null))
                return;
            HashSet<CarShop> selected = new HashSet<CarShop>();
            foreach (GameObject selectedObject in Selection.gameObjects)
            {
                foreach (CarShop shop in selectedObject.GetComponentsInChildren<CarShop>(true))
                    selected.Add(shop);
            }
            foreach (CarShop shop in selected)
            {
                if (shop.UsesHierarchyCatalog)
                    continue;
                Undo.RecordObject(shop, "Restore Default Shop Catalog");
                SerializedObject serialized = new SerializedObject(shop);
                SerializedProperty catalog = serialized.FindProperty("catalog");
                catalog.arraySize = defaults.Count;
                for (int i = 0; i < defaults.Count; i++)
                    catalog.GetArrayElementAtIndex(i).objectReferenceValue = defaults[i];
                serialized.FindProperty("catalogInitialized").boolValue = true;
                serialized.ApplyModifiedProperties();
                PrefabUtility.RecordPrefabInstancePropertyModifications(shop);
                if (!EditorUtility.IsPersistent(shop))
                    EditorSceneManager.MarkSceneDirty(shop.gameObject.scene);
            }
        }

        internal static List<ShopItem> CreateDefaults()
        {
            if (!AssetDatabase.IsValidFolder(Root))
                AssetDatabase.CreateFolder("Assets", "CarShop");
            if (!AssetDatabase.IsValidFolder(Root + "/Prefabs"))
                AssetDatabase.CreateFolder(Root, "Prefabs");
            if (!AssetDatabase.IsValidFolder(Root + "/Materials"))
                AssetDatabase.CreateFolder(Root, "Materials");
            Material gold = GetMaterial("Gold", new Color(1f, 0.77f, 0.19f));
            Material red = GetMaterial("Red", new Color(0.95f, 0.16f, 0.2f));
            Material white = GetMaterial("White", Color.white);
            Material ivory = GetMaterial("Ivory", new Color(1f, 0.96f, 0.88f));
            Material cord = GetMaterial("Cord", new Color(0.12f, 0.13f, 0.16f));
            Material green = GetMaterial("Green", new Color(0.2f, 0.9f, 0.45f));
            string[] names = { "Performance Wheels", "Comfortable Seats", "Protective Bumper", "Air Freshener", "Fuzzy Dice", "Dashboard Toy" };
            string[] descriptions = { "+20% top speed / +15% acceleration", "+1 favor on each delivery", "35% less collision penalty", "+0.10 ride quality", "A hanging pair of lucky dice", "Your own dashboard clown" };
            float[] prices = { 18f, 14f, 12f, 8f, 6f, 6f };
            ShopItem.InstallationAnchor[] anchors = { ShopItem.InstallationAnchor.None, ShopItem.InstallationAnchor.RearSeatTop,
                ShopItem.InstallationAnchor.None, ShopItem.InstallationAnchor.RearViewMirror,
                ShopItem.InstallationAnchor.RearViewMirror, ShopItem.InstallationAnchor.DashboardTop };
            Vector3[] positions = { Vector3.zero, Vector3.up * 0.025f, Vector3.zero,
                new Vector3(0.16f, -0.05f, -0.045f), new Vector3(-0.13f, -0.05f, -0.045f), new Vector3(0.43f, 0.035f, -0.035f) };
            List<ShopItem> result = new List<ShopItem>();
            for (int index = 0; index < names.Length; index++)
            {
                string path = Root + "/Prefabs/" + names[index] + ".prefab";
                GameObject existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (existing != null)
                {
                    ShopItem existingItem = existing.GetComponent<ShopItem>();
                    if (existingItem == null)
                        Debug.LogWarning("Default shop prefab has no ShopItem component: " + path, existing);
                    result.Add(existingItem);
                    continue;
                }
                if (AssetDatabase.LoadMainAssetAtPath(path) != null)
                {
                    Debug.LogWarning("Cannot create default shop prefab at occupied asset path: " + path);
                    result.Add(null);
                    continue;
                }
                GameObject root = new GameObject(names[index]);
                try
                {
                    ShopItem item = root.AddComponent<ShopItem>();
                    SerializedObject serialized = new SerializedObject(item);
                    serialized.FindProperty("displayName").stringValue = names[index];
                    serialized.FindProperty("description").stringValue = descriptions[index];
                    serialized.FindProperty("price").floatValue = prices[index];
                    serialized.FindProperty("installationAnchor").enumValueIndex = (int)anchors[index];
                    serialized.FindProperty("localPosition").vector3Value = positions[index];
                    if (index == 0)
                    {
                        serialized.FindProperty("speedMultiplier").floatValue = 1.2f;
                        serialized.FindProperty("accelerationMultiplier").floatValue = 1.15f;
                    }
                    if (index == 1)
                        serialized.FindProperty("comfortBonus").intValue = 1;
                    if (index == 2)
                        serialized.FindProperty("collisionPenaltyMultiplier").floatValue = 0.65f;
                    if (index == 3)
                        serialized.FindProperty("rideQualityBonus").floatValue = 0.1f;
                    serialized.ApplyModifiedPropertiesWithoutUndo();
                    Transform parent = root.transform;
                    if (index == 1)
                        AddVisual("Passenger Cushion", PrimitiveType.Cube, parent, Vector3.zero, new Vector3(1.5f, 0.05f, 0.5f), gold);
                    if (index == 3)
                    {
                        AddVisual("Freshener String", PrimitiveType.Cube, parent, Vector3.down * 0.08f, new Vector3(0.006f, 0.16f, 0.006f), cord);
                        AddVisual("Freshener Trunk", PrimitiveType.Cube, parent, Vector3.down * 0.27f, new Vector3(0.025f, 0.07f, 0.018f), gold);
                        for (int i = 0; i < 3; i++)
                            AddVisual("Freshener Foliage", PrimitiveType.Cube, parent, Vector3.down * (0.18f + i * 0.035f), new Vector3(0.045f + i * 0.04f, 0.05f, 0.018f), green);
                    }
                    if (index == 4)
                    {
                        for (int i = 0; i < 2; i++)
                        {
                            Vector3 top = Vector3.right * i * 0.13f;
                            float length = 0.16f + i * 0.06f;
                            AddVisual("Dice String", PrimitiveType.Cube, parent, top + Vector3.down * length * 0.5f, new Vector3(0.006f, length, 0.006f), cord);
                            Vector3 center = top + Vector3.down * (length + 0.045f);
                            AddVisual("Fuzzy Die", PrimitiveType.Cube, parent, center, Vector3.one * 0.095f, ivory);
                            for (int pip = 0; pip < 3; pip++)
                                AddVisual("Die Pip", PrimitiveType.Sphere, parent, center + new Vector3((pip - 1) * 0.026f, (pip - 1) * 0.026f, -0.05f), new Vector3(0.015f, 0.015f, 0.005f), cord);
                        }
                    }
                    if (index == 5)
                    {
                        AddVisual("Toy Base", PrimitiveType.Cube, parent, Vector3.zero, new Vector3(0.16f, 0.035f, 0.12f), gold);
                        AddVisual("Clown Body", PrimitiveType.Capsule, parent, Vector3.up * 0.09f, new Vector3(0.075f, 0.06f, 0.075f), gold);
                        AddVisual("Clown Head", PrimitiveType.Sphere, parent, Vector3.up * 0.18f, Vector3.one * 0.09f, white);
                        AddVisual("Clown Nose", PrimitiveType.Sphere, parent, new Vector3(0f, 0.18f, -0.05f), Vector3.one * 0.035f, red);
                    }
                    result.Add(PrefabUtility.SaveAsPrefabAsset(root, path).GetComponent<ShopItem>());
                }
                finally
                {
                    Object.DestroyImmediate(root);
                }
            }
            return result;
        }

        private static Material GetMaterial(string name, Color color)
        {
            string path = Root + "/Materials/" + name + ".mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null)
                return material;
            if (AssetDatabase.LoadMainAssetAtPath(path) != null)
                throw new System.InvalidOperationException("Shop material path is occupied by another asset: " + path);
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Standard");
            if (shader == null)
                throw new System.InvalidOperationException("No texture-capable shader is available for shop materials.");
            material = new Material(shader) { name = name };
            material.color = color;
            if (material.HasProperty("_BaseColor"))
                material.SetColor("_BaseColor", color);
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        private static void AddVisual(string name, PrimitiveType type, Transform parent, Vector3 position, Vector3 scale, Material material)
        {
            GameObject visual = GameObject.CreatePrimitive(type);
            Object.DestroyImmediate(visual.GetComponent<Collider>());
            visual.name = name;
            visual.transform.SetParent(parent, false);
            visual.transform.localPosition = position;
            visual.transform.localScale = scale;
            visual.GetComponent<Renderer>().sharedMaterial = material;
        }
    }

    public sealed class CarShopBuildSetup : IProcessSceneWithReport
    {
        public int callbackOrder => 0;

        public void OnProcessScene(Scene scene, BuildReport report)
        {
            if (report == null)
                return;
            List<ShopItem> defaults = null;
            foreach (GameObject root in scene.GetRootGameObjects())
                foreach (CarShop shop in root.GetComponentsInChildren<CarShop>(true))
                {
                    if (shop.UsesHierarchyCatalog)
                        continue;
                    SerializedObject serialized = new SerializedObject(shop);
                    SerializedProperty catalog = serialized.FindProperty("catalog");
                    if (serialized.FindProperty("catalogInitialized").boolValue || catalog.arraySize > 0)
                        continue;
                    defaults ??= CarShopSetup.CreateDefaults();
                    if (defaults.Contains(null))
                        throw new BuildFailedException("Default shop catalog contains a missing ShopItem prefab.");
                    catalog.arraySize = defaults.Count;
                    for (int i = 0; i < defaults.Count; i++)
                        catalog.GetArrayElementAtIndex(i).objectReferenceValue = defaults[i];
                    serialized.FindProperty("catalogInitialized").boolValue = true;
                    serialized.ApplyModifiedPropertiesWithoutUndo();
                }
        }
    }
}
