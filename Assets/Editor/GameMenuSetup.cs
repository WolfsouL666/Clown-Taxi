using System.Collections.Generic;
using ClownTaxi.Runtime;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ClownTaxi.Editor
{
    [InitializeOnLoad]
    public static class GameMenuSetup
    {
        private static bool queued;

        static GameMenuSetup()
        {
            EditorSceneManager.sceneOpened += OnSceneOpened;
            EditorSceneManager.newSceneCreated += OnNewSceneCreated;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            EditorApplication.hierarchyChanged += QueueSetup;
            QueueSetup();
        }

        private static void OnSceneOpened(Scene scene, OpenSceneMode mode) => QueueSetup();

        private static void OnNewSceneCreated(Scene scene, NewSceneSetup setup, NewSceneMode mode) => QueueSetup();

        private static void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.ExitingEditMode)
                InitializeLoadedScenes();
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
                    InitializeLoadedScenes();
            };
        }

        private static void InitializeLoadedScenes()
        {
            if (EditorApplication.isPlaying || PrefabStageUtility.GetCurrentPrefabStage() != null)
                return;
            CarShopSetup.InitializeDefaults();
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                Scene scene = SceneManager.GetSceneAt(i);
                if (!scene.IsValid() || !scene.isLoaded || EditorSceneManager.IsPreviewScene(scene))
                    continue;
                bool hasMenu = false;
                bool hasGameplay = false;
                foreach (GameObject root in scene.GetRootGameObjects())
                {
                    foreach (GameMenu menu in root.GetComponentsInChildren<GameMenu>(true))
                    {
                        hasMenu = true;
                        InitializeMenu(menu);
                    }
                    hasGameplay |= root.GetComponentInChildren<TaxiController>(true) != null;
                }
                if (!hasMenu && hasGameplay)
                {
                    GameObject root = new GameObject("Game Menu");
                    SceneManager.MoveGameObjectToScene(root, scene);
                    Undo.RegisterCreatedObjectUndo(root, "Create Game Menu");
                    InitializeMenu(Undo.AddComponent<GameMenu>(root));
                }
            }
        }

        private static void InitializeMenu(GameMenu menu)
        {
            if (EditorUtility.IsPersistent(menu) || PrefabStageUtility.GetPrefabStage(menu.gameObject) != null)
                return;
            HashSet<GameObject> existingChildren = new HashSet<GameObject>();
            foreach (Transform child in menu.GetComponentsInChildren<Transform>(true))
                existingChildren.Add(child.gameObject);
            Undo.RecordObject(menu, "Initialize Game Menu Hierarchy");
            bool changed = menu.BuildMenu();
            changed |= menu.EnsureShopHierarchy();
            if (!changed)
                return;
            foreach (Transform child in menu.GetComponentsInChildren<Transform>(true))
                if (!existingChildren.Contains(child.gameObject) && child.parent != null && existingChildren.Contains(child.parent.gameObject))
                    Undo.RegisterCreatedObjectUndo(child.gameObject, "Initialize Game Menu Hierarchy");
            EditorUtility.SetDirty(menu);
            PrefabUtility.RecordPrefabInstancePropertyModifications(menu);
            EditorSceneManager.MarkSceneDirty(menu.gameObject.scene);
        }

        [MenuItem("GameObject/UI/Clown Taxi Game Menu", false, 2100)]
        private static void CreateMenu(MenuCommand command)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                return;
            GameObject parent = command.context as GameObject;
            Scene scene = parent != null ? parent.scene : SceneManager.GetActiveScene();
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                GameMenu existing = root.GetComponentInChildren<GameMenu>(true);
                if (existing == null)
                    continue;
                InitializeMenu(existing);
                Selection.activeGameObject = existing.gameObject;
                return;
            }
            GameObject menuObject = new GameObject("Game Menu");
            SceneManager.MoveGameObjectToScene(menuObject, scene);
            GameObjectUtility.SetParentAndAlign(menuObject, parent);
            Undo.RegisterCreatedObjectUndo(menuObject, "Create Game Menu");
            InitializeMenu(Undo.AddComponent<GameMenu>(menuObject));
            Selection.activeGameObject = menuObject;
        }

        [MenuItem("CONTEXT/GameMenu/Initialize Missing Menu Hierarchy")]
        private static void InitializeSelectedMenu(MenuCommand command)
        {
            if (!EditorApplication.isPlayingOrWillChangePlaymode)
                InitializeMenu((GameMenu)command.context);
        }

        [MenuItem("CONTEXT/GameMenu/Edit Shop UI")]
        private static void EditShopUi(MenuCommand command)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                return;
            GameMenu menu = (GameMenu)command.context;
            if (EditorUtility.IsPersistent(menu) || PrefabStageUtility.GetPrefabStage(menu.gameObject) != null)
                return;
            CarShopSetup.InitializeDefaults();
            InitializeMenu(menu);
            SerializedObject serialized = new SerializedObject(menu);
            GameObject panel = serialized.FindProperty("shopPanel").objectReferenceValue as GameObject;
            if (panel == null)
                return;
            foreach (string field in new[] { "mainPanel", "pausePanel", "optionsPanel" })
            {
                GameObject other = serialized.FindProperty(field).objectReferenceValue as GameObject;
                if (other == null)
                    continue;
                Undo.RecordObject(other, "Edit Shop UI");
                other.SetActive(false);
                PrefabUtility.RecordPrefabInstancePropertyModifications(other);
            }
            for (Transform ancestor = panel.transform; ancestor != null; ancestor = ancestor.parent)
            {
                Undo.RecordObject(ancestor.gameObject, "Edit Shop UI");
                ancestor.gameObject.SetActive(true);
                PrefabUtility.RecordPrefabInstancePropertyModifications(ancestor.gameObject);
            }
            EditorSceneManager.MarkSceneDirty(menu.gameObject.scene);
            Selection.activeGameObject = panel;
            EditorGUIUtility.PingObject(panel);
        }
    }
}
