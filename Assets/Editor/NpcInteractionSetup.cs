using ClownTaxi.Runtime;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ClownTaxi.Editor
{
    public static class NpcInteractionSetup
    {
        [MenuItem("Clown Taxi/Add NPC Interaction To All Passengers")]
        private static void AddToAllPassengers()
        {
            int added = 0;
            foreach (PassengerNpc passenger in Object.FindObjectsByType<PassengerNpc>(FindObjectsInactive.Include))
            {
                if (EditorUtility.IsPersistent(passenger) || passenger.GetComponentInChildren<NpcInteraction>(true) != null)
                    continue;
                Undo.AddComponent<NpcInteraction>(passenger.gameObject);
                EditorSceneManager.MarkSceneDirty(passenger.gameObject.scene);
                added++;
            }

            EditorUtility.DisplayDialog("NPC Interaction",
                added == 0 ? "Every passenger already has an NPC Interaction." : $"Added NPC Interaction to {added} passenger(s). Save the scene to keep them.",
                "OK");
        }
    }
}
