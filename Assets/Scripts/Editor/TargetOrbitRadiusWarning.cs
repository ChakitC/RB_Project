using Opsive.BehaviorDesigner.Runtime;
using Opsive.GraphDesigner.Editor;
using Opsive.GraphDesigner.Runtime;
using Opsive.GraphDesigner.Runtime.Variables;
using UnityEditor;
using UnityEngine.UIElements;

[InitializeOnLoad]
static class TargetOrbitRadiusWarning
{
    const string BannerName = "target-orbit-radius-warning";

    static TargetOrbitRadiusWarning()
    {
        EditorWindow.windowFocusChanged += Attach;
        EditorApplication.delayCall += Attach;
    }

    static void Attach()
    {
        if (EditorWindow.focusedWindow is not GraphWindow window) return;
        var root = window.rootVisualElement;
        if (root.Q<HelpBox>(BannerName) != null) return;

        var banner = new HelpBox(string.Empty, HelpBoxMessageType.Warning) { name = BannerName };
        banner.style.display = DisplayStyle.None;
        root.Insert(0, banner);
        banner.schedule.Execute(() =>
        {
            var message = FindWarning(window.Graph);
            if (banner.text != message) banner.text = message;
            banner.style.display = message.Length == 0 ? DisplayStyle.None : DisplayStyle.Flex;
        }).Every(400);
    }

    static string FindWarning(IGraph graph)
    {
        if (graph?.LogicNodes == null) return string.Empty;
        foreach (var node in graph.LogicNodes)
        {
            if (node is not ITreeLogicNode treeNode) continue;
            foreach (var task in AIContextGraphAuthoring.Tasks(treeNode))
            {
                if (task is not TargetOrbitNavMesh orbit || orbit.minRadius == null || orbit.maxRadius == null) continue;
                var min = Resolve(graph, orbit.minRadius);
                var max = Resolve(graph, orbit.maxRadius);
                if (min.Value > max.Value)
                {
                    string minName = string.IsNullOrEmpty(min.Name) ? "Min Radius" : min.Name;
                    string maxName = string.IsNullOrEmpty(max.Name) ? "Max Radius" : max.Name;
                    return $"{graph.Name} / TargetOrbitNavMesh: {minName} ({min.Value}) exceeds {maxName} ({max.Value}). The orbit uses {max.Value}–{min.Value} m at runtime.";
                }
            }
        }
        if (graph.SharedVariables == null) return string.Empty;
        foreach (var variable in graph.SharedVariables)
        {
            if (variable is not SharedVariable<float> min || string.IsNullOrEmpty(min.Name)) continue;
            int index = min.Name.IndexOf("Min ", System.StringComparison.Ordinal);
            if (index < 0 || (index > 0 && min.Name[index - 1] != ' ')) continue;
            string maxName = min.Name.Substring(0, index) + "Max" + min.Name.Substring(index + 3);
            if (FindFloat(graph, maxName) is { } max && min.Value > max.Value)
                return $"{graph.Name}: {min.Name} ({min.Value}) exceeds {max.Name} ({max.Value}).";
        }
        return string.Empty;
    }

    static SharedVariable<float> Resolve(IGraph graph, SharedVariable<float> field)
    {
        return field.Scope == SharedVariable.SharingScope.Graph ? FindFloat(graph, field.Name) ?? field : field;
    }

    static SharedVariable<float> FindFloat(IGraph graph, string name)
    {
        if (!string.IsNullOrEmpty(name) && graph.SharedVariables != null)
            foreach (var variable in graph.SharedVariables)
                if (variable is SharedVariable<float> value && value.Name == name) return value;
        return null;
    }
}
