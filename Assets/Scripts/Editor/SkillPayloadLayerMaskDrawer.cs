#if UNITY_EDITOR
using Sirenix.OdinInspector.Editor;
using UnityEditor;
using UnityEngine;

// Odin's named-layer mask conversion can normalize Everything during repaint.
// Keep all 32 serialized bits until the author actually changes the field.
[DrawerPriority(0, 0, 1)]
public sealed class SkillPayloadLayerMaskDrawer : OdinValueDrawer<LayerMask>
{
    protected override bool CanDrawValueProperty(InspectorProperty property)
    {
        return typeof(SkillPayloadDef).IsAssignableFrom(property.Tree.TargetType);
    }

    protected override void DrawPropertyLayout(GUIContent label)
    {
        var names = new string[32];
        for (int i = 0; i < names.Length; i++)
        {
            string layer = LayerMask.LayerToName(i);
            names[i] = string.IsNullOrEmpty(layer) ? $"Unused Layer {i}" : layer;
        }
        EditorGUI.BeginChangeCheck();
        int mask = EditorGUILayout.MaskField(label, ValueEntry.SmartValue.value, names);
        if (EditorGUI.EndChangeCheck()) ValueEntry.SmartValue = (LayerMask)mask;
    }
}
#endif
