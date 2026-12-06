using ClownTaxi.Runtime;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ClownTaxi.Editor
{
    [InitializeOnLoad]
    public static class TaxiHudSetup
    {
        private static bool queued;

        static TaxiHudSetup()
        {
            Queue();
            EditorSceneManager.sceneOpened += SceneOpened;
            EditorApplication.hierarchyChanged += Queue;
            EditorApplication.playModeStateChanged += PlayModeChanged;
        }

        private static void SceneOpened(Scene scene, OpenSceneMode mode) => Queue();

        private static void PlayModeChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.ExitingEditMode) Setup();
            if (state == PlayModeStateChange.EnteredEditMode) Queue();
        }

        private static void Queue()
        {
            if (queued || EditorApplication.isPlayingOrWillChangePlaymode) return;
            queued = true;
            EditorApplication.delayCall += () =>
            {
                queued = false;
                if (!EditorApplication.isPlayingOrWillChangePlaymode) Setup();
            };
        }

        public static void Setup()
        {
            if (EditorApplication.isPlaying) return;
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                Scene scene = SceneManager.GetSceneAt(i);
                if (!scene.IsValid() || !scene.isLoaded || EditorSceneManager.IsPreviewScene(scene)) continue;
                Build(scene);
            }
        }

        private static TaxiHud Build(Scene scene, bool force = false)
        {
            TaxiHud before = null;
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                before = root.GetComponentInChildren<TaxiHud>(true);
                if (before != null) break;
            }
            string serialized = before != null ? EditorJsonUtility.ToJson(before) : null;
            TaxiHud hud = TaxiHudBuilder.Build(scene, before, force);
            if (hud == null || before != null && serialized == EditorJsonUtility.ToJson(hud)) return hud;
            if (before == null) Undo.RegisterCreatedObjectUndo(hud.gameObject, "Create Taxi HUD");
            EditorUtility.SetDirty(hud);
            PrefabUtility.RecordPrefabInstancePropertyModifications(hud);
            EditorSceneManager.MarkSceneDirty(scene);
            return hud;
        }

        [MenuItem("GameObject/UI/Taxi HUD", false, 2080)]
        private static void Create(MenuCommand command)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            GameObject context = command.context as GameObject;
            Scene scene = context != null ? context.scene : SceneManager.GetActiveScene();
            TaxiHud hud = Build(scene, true);
            if (hud != null) Selection.activeGameObject = hud.gameObject;
        }

        [MenuItem("CONTEXT/TaxiHud/Build Missing Default Hierarchy")]
        private static void BuildSelected(MenuCommand command)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            TaxiHud hud = command.context as TaxiHud;
            if (hud != null) Build(hud.gameObject.scene);
        }

    }
}
