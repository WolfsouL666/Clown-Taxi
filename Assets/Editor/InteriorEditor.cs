using ClownTaxi.Runtime;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ClownTaxi.Editor
{
    public static class InteriorEditor
    {
        [MenuItem("Clown Taxi/Edit Interior")]
        private static void EditInterior()
        {
            const string path = "Assets/Prefabs/Car Interior.prefab";
            if (AssetDatabase.LoadAssetAtPath<GameObject>(path) != null)
            {
                PrefabStageUtility.OpenPrefab(path);
                return;
            }

            TaxiController[] taxis = Object.FindObjectsByType<TaxiController>(FindObjectsInactive.Include);
            foreach (TaxiController taxi in taxis)
            {
                if (!taxi.gameObject.scene.IsValid() || EditorUtility.IsPersistent(taxi))
                    continue;

                Transform interior = taxi.transform.Find("Car Interior");
                if (interior == null)
                    continue;

                if (!AssetDatabase.IsValidFolder("Assets/Prefabs"))
                    AssetDatabase.CreateFolder("Assets", "Prefabs");

                Undo.RecordObject(interior.gameObject, "Show Car Interior");
                interior.gameObject.SetActive(true);
                GameObject prefab = PrefabUtility.SaveAsPrefabAssetAndConnect(interior.gameObject, path, InteractionMode.UserAction);
                if (prefab != null)
                {
                    EditorSceneManager.MarkSceneDirty(taxi.gameObject.scene);
                    PrefabStageUtility.OpenPrefab(path);
                }
                return;
            }

            EditorUtility.DisplayDialog("Edit Interior", "Open the ClownTaxi_Carnival_District scene first, then choose Clown Taxi > Edit Interior.", "OK");
        }

        [MenuItem("Clown Taxi/Edit Interior", true)]
        private static bool CanEditInterior()
        {
            return !EditorApplication.isPlayingOrWillChangePlaymode;
        }
    }
}
