using System;
using System.Collections.Generic;
using Opsive.GraphDesigner.Runtime;
using Opsive.Shared.Editor.UIElements;
using Opsive.Shared.Editor.UIElements.Controls;
using Opsive.Shared.Editor.UIElements.Controls.Types;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

[ControlType(typeof(WeightedSelector))]
public sealed class WeightedSelectorControl : TypeControlBase
{
    public override bool UseLabel => false;

    protected override VisualElement GetControl(TypeControlInput input)
    {
        var selector = (WeightedSelector)input.Value;
        var root = new VisualElement();
        FieldInspectorView.AddField(input.UnityObject, selector, "abortType", root, value => input.OnChangeEvent(value));
        if (input.UnityObject is not IGraph graph) return root;
        var rows = CreateWeightRows(input, graph, selector);
        root.Add(rows);
        var calculator = new Button { text = "Chance Calculator" };
        calculator.clicked += () => UnityEditor.PopupWindow.Show(calculator.worldBound,
            new ChancePopup(() => CreateWeightRows(input, graph, selector), rows.childCount));
        root.Add(calculator);
        return root;
    }

    const string ChanceHint = "Chance of being tried first, before range, cooldown, and other branch conditions.";

    sealed class ChancePopup : PopupWindowContent
    {
        readonly Func<VisualElement> createRows;
        readonly int branchCount;

        public ChancePopup(Func<VisualElement> createRows, int branchCount)
        {
            this.createRows = createRows;
            this.branchCount = branchCount;
        }

        public override Vector2 GetWindowSize() => new Vector2(390, Mathf.Min(400, 60 + 24 * branchCount));

        public override VisualElement CreateGUI()
        {
            var view = new ScrollView();
            view.Add(new Label("First-pick chance") { style = { unityFontStyleAndWeight = FontStyle.Bold } });
            view.Add(new Label("Editing a weight updates this selector in the graph."));
            view.Add(createRows());
            return view;
        }
    }

    static VisualElement CreateWeightRows(TypeControlInput input, IGraph graph, WeightedSelector selector)
    {
        var rows = new VisualElement();
        var children = new List<ILogicNode>();

        void Refresh()
        {
            var nodes = graph.LogicNodes;
            if (nodes == null || selector.Index >= nodes.Length || nodes[selector.Index] != selector) return;
            int count = 0;
            long total = 0;
            foreach (var node in nodes)
            {
                if (node is not ITreeLogicNode child || child.ParentIndex != selector.Index) continue;
                var label = graph.LogicNodeProperties[child.Index].DisplayName;
                if (string.IsNullOrEmpty(label)) label = child.GetType().Name;
                if (count == children.Count || children[count] != child)
                {
                    while (children.Count > count) { children.RemoveAt(count); rows.RemoveAt(count); }
                    var field = new IntegerField { isDelayed = true };
                    field.style.flexGrow = 1;
                    field.style.flexBasis = 0;
                    var line = new VisualElement { style = { flexDirection = FlexDirection.Row } };
                    line.Add(field);
                    line.Add(new Label { tooltip = ChanceHint, style = { minWidth = 66, unityTextAlign = TextAnchor.MiddleRight } });
                    rows.Add(line);
                    children.Add(child);
                    field.RegisterValueChangedCallback(evt =>
                    {
                        Undo.RecordObject(input.UnityObject, "Change branch weight");
                        selector.SetWeight(child, evt.newValue);
                        field.SetValueWithoutNotify(selector.GetWeight(child));
                        input.OnChangeEvent(selector);
                        Refresh();
                    });
                }
                var row = (IntegerField)rows[count++][0];
                row.label = label;
                int weight = selector.GetWeight(child);
                if (row.value != weight) row.SetValueWithoutNotify(weight);
                if (child.Enabled && graph.IsNodeEnabled(true, child.Index)) total += Math.Max(0, weight);
            }
            while (children.Count > count) { children.RemoveAt(count); rows.RemoveAt(count); }
            for (int i = 0; i < count; i++)
            {
                var child = children[i];
                int weight = child.Enabled && graph.IsNodeEnabled(true, child.Index) ? selector.GetWeight(child) : 0;
                double percent = total > 0 && weight > 0 ? 100.0 * weight / total : 0;
                ((Label)rows[i][1]).text = percent > 0 && percent < 0.01 ? "<0.01%" : $"{percent:0.##}%";
            }
        }
        Refresh();
        rows.schedule.Execute(Refresh).Every(350);
        rows.SetEnabled(!EditorApplication.isPlayingOrWillChangePlaymode);
        return rows;
    }
}
