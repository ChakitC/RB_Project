using Opsive.BehaviorDesigner.Editor.Controls.NodeViews;
using Opsive.BehaviorDesigner.Runtime.Tasks.Actions;
using Opsive.GraphDesigner.Editor;
using Opsive.GraphDesigner.Runtime;
using Opsive.Shared.Editor.UIElements.Controls;
using UnityEngine.UIElements;

[ControlType(typeof(StackedAction))]
public sealed class CastSkillStackNodeView : StackedTaskNodeViewControl
{
    public override void AddNodeView(GraphWindow window, VisualElement parent, object node)
    {
        base.AddNodeView(window, parent, node);
        if (node is not StackedAction stack || stack.Tasks == null || window.Graph == null) return;
        var graph = window.Graph;
        var names = graph.LogicNodeProperties[stack.Index].Data.ContainedNodeNames;
        for (int i = 0; i < stack.Tasks.Length; i++)
        {
            if (stack.Tasks[i] is not TryCastSkillFromSlot cast) continue;
            if (names != null && i < names.Length && !string.IsNullOrEmpty(names[i])) continue;
            // The stock stacked view appends one row per contained task.
            var label = parent[parent.childCount - stack.Tasks.Length + i].Q<Label>();
            if (label == null) continue;
            void Refresh(IGraph changed)
            {
                if (changed != graph) return;
                int slot = (int)CastSkillSlotPreview.Slot.GetValue(cast);
                var labels = CastSkillSlotPreview.Labels(CastSkillSlotPreview.Owner(graph, window));
                label.text = slot >= 0 && slot < labels.Count ? "ใช้ " + labels[slot] : $"ใช้สล็อต {slot}";
                label.tooltip = label.text;
            }
            Refresh(graph);
            label.RegisterCallback<AttachToPanelEvent>(_ => CastSkillSlotPreview.Changed += Refresh);
            label.RegisterCallback<DetachFromPanelEvent>(_ => CastSkillSlotPreview.Changed -= Refresh);
            if (label.panel != null) CastSkillSlotPreview.Changed += Refresh;
        }
    }
}
