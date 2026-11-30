using ClownTaxi.Runtime;
using UnityEditor;
using UnityEngine;

namespace ClownTaxi.Editor
{
    [CustomEditor(typeof(NpcInteraction))]
    public sealed class NpcInteractionEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            DrawPropertiesExcluding(serializedObject, "defaultDialogue", "friendlyDialogue", "trustedDialogue", "vipDialogue",
                "onAnyInteractionStart", "onAnyInteractionComplete");

            DrawDialogue("defaultDialogue", "Default Dialogue (0+ Favor)");
            DrawDialogue("friendlyDialogue", "Friendly Dialogue (25+ Favor)");
            DrawDialogue("trustedDialogue", "Trusted Dialogue (50+ Favor)");
            DrawDialogue("vipDialogue", "VIP / Idol Dialogue (100+ Favor)");

            EditorGUILayout.Space();
            EditorGUILayout.PropertyField(serializedObject.FindProperty("onAnyInteractionStart"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("onAnyInteractionComplete"));
            serializedObject.ApplyModifiedProperties();
        }

        private void DrawDialogue(string propertyName, string title)
        {
            SerializedProperty section = serializedObject.FindProperty(propertyName);
            SerializedProperty lines = section.FindPropertyRelative("lines");
            EditorGUILayout.Space();
            EditorGUILayout.LabelField(title, EditorStyles.boldLabel);
            EditorGUILayout.PropertyField(section.FindPropertyRelative("normalInteraction"));
            EditorGUILayout.PropertyField(section.FindPropertyRelative("delivery"));

            int count = Mathf.Max(1, lines.arraySize);
            for (int i = 0; i < count; i++)
            {
                EditorGUILayout.LabelField($"Line {i + 1}");
                string text = i < lines.arraySize ? lines.GetArrayElementAtIndex(i).stringValue : string.Empty;
                EditorGUI.BeginChangeCheck();
                string edited = EditorGUILayout.TextArea(text, EditorStyles.textArea, GUILayout.MinHeight(54f));
                if (EditorGUI.EndChangeCheck())
                {
                    if (i >= lines.arraySize)
                        lines.arraySize = i + 1;
                    lines.GetArrayElementAtIndex(i).stringValue = edited;
                }
            }

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Add Line"))
            {
                int next = lines.arraySize;
                lines.arraySize = next + 1;
                lines.GetArrayElementAtIndex(next).stringValue = string.Empty;
            }
            using (new EditorGUI.DisabledScope(lines.arraySize == 0))
            {
                if (GUILayout.Button("Remove Last Line"))
                    lines.DeleteArrayElementAtIndex(lines.arraySize - 1);
            }
            EditorGUILayout.EndHorizontal();

            section.isExpanded = EditorGUILayout.Foldout(section.isExpanded, "Events", true);
            if (section.isExpanded)
            {
                EditorGUILayout.PropertyField(section.FindPropertyRelative("onDialogueStart"));
                EditorGUILayout.PropertyField(section.FindPropertyRelative("onDialogueComplete"));
            }
        }
    }
}
