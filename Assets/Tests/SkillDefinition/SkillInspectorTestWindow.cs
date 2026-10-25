using UnityEditor;
using UnityEngine;

// Test host exercises the real Inspector through Unity's Layout/Repaint loop.
public sealed class SkillInspectorTestWindow : EditorWindow
{
    public UnityEditor.Editor Inspector;
    public int Repaints;
    public Rect LastInspectorRect;
    Vector2 scroll;
    void OnGUI()
    {
        scroll = EditorGUILayout.BeginScrollView(scroll);
        if (Inspector != null)
        {
            Inspector.OnInspectorGUI();
            if (Event.current.type == EventType.Repaint) LastInspectorRect = GUILayoutUtility.GetLastRect();
        }
        EditorGUILayout.EndScrollView();
        if (Event.current.type == EventType.Repaint) Repaints++;
    }
    void OnDisable()
    {
        if (Inspector != null) DestroyImmediate(Inspector);
    }
}
