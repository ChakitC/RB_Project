using System;
using System.Collections.Generic;
using System.Linq;
using Opsive.BehaviorDesigner.Editor;
using Opsive.GraphDesigner.Runtime;
using Opsive.GraphDesigner.Runtime.Variables;
using Opsive.Shared.Editor.UIElements;
using Opsive.Shared.Editor.UIElements.Controls;
using Opsive.Shared.Editor.UIElements.Controls.Types;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine.UIElements;

[ControlType(typeof(TryCastSkillFromSlot))]
public sealed class TryCastSkillFromSlotControl : TypeControlBase
{
    public override bool UseLabel => false;

    protected override VisualElement GetControl(TypeControlInput input)
    {
        var task = (TryCastSkillFromSlot)input.Value;
        var graph = input.UnityObject as IGraph;
        var root = new VisualElement();
        var slotRow = new VisualElement();
        root.Add(slotRow);

        void Edit(string label, Action change)
        {
            Undo.RecordObject(input.UnityObject, label);
            change();
            input.OnChangeEvent(task);
            CastSkillSlotPreview.Notify(graph);
        }

        var window = BehaviorDesignerWindow.Instance;
        var owner = CastSkillSlotPreview.Owner(graph, window);
        void DrawSlot()
        {
            slotRow.Clear();
            int current = (int)CastSkillSlotPreview.Slot.GetValue(task);
            var labels = CastSkillSlotPreview.Labels(owner);
            void Set(int value) => Edit("Change cast skill slot", () => CastSkillSlotPreview.Slot.SetValue(task, value));
            if (labels.Count == 0)
            {
                var number = new IntegerField("สล็อตสกิล") { value = current, isDelayed = true };
                number.RegisterValueChangedCallback(e => Set(e.newValue));
                slotRow.Add(number);
                return;
            }
            int slotCount = labels.Count;
            int selected = current >= 0 && current < slotCount ? current : slotCount;
            if (selected == slotCount)
                labels.Add($"{current} · ไม่มีสล็อตนี้");
            var field = new PopupField<string>("สกิล", labels, selected);
            field.RegisterValueChangedCallback(e =>
            {
                int index = labels.IndexOf(e.newValue);
                if (index >= 0) Set(index == slotCount ? current : index);
            });
            slotRow.Add(field);
        }
        DrawSlot();

        void Binding<T>(string label, string fallback, SharedVariable<T> current,
            Action<SharedVariable<T>> assign, bool followUp = false)
        {
            var vars = (graph?.SharedVariables ?? Array.Empty<SharedVariable>())
                .OfType<SharedVariable<T>>().Where(v => v.Scope == SharedVariable.SharingScope.Graph).ToList();
            var choices = new List<string> { fallback };
            var values = new List<(SharedVariable<T> variable, bool set)> { (null, false) };
            int selected = 0;
            foreach (var variable in vars)
            {
                Add(variable, false);
                if (followUp) Add(variable, true);
            }
            if (current?.Scope == SharedVariable.SharingScope.Graph && selected == 0)
            {
                selected = choices.Count;
                choices.Add($"ไม่พบตัวแปร · {current.Name}");
                values.Add((current, task.requireFollowUpOnCast));
            }
            var field = new PopupField<string>(label, choices, selected);
            field.RegisterValueChangedCallback(e =>
            {
                int index = choices.IndexOf(e.newValue);
                if (index < 0) return;
                var (variable, set) = values[index];
                Edit("Change cast " + label, () =>
                {
                    assign(variable == null ? new SharedVariable<T>() : new SharedVariable<T>
                        { Name = variable.Name, ID = variable.ID, Scope = SharedVariable.SharingScope.Graph });
                    if (followUp) task.requireFollowUpOnCast = set;
                });
            });
            root.Add(field);

            void Add(SharedVariable<T> variable, bool set)
            {
                if (current?.Scope == SharedVariable.SharingScope.Graph && current.Name == variable.Name &&
                    (!followUp || task.requireFollowUpOnCast == set)) selected = choices.Count;
                choices.Add((followUp ? set ? "ตั้ง · " : "ล้าง · " : "") + variable.Name);
                values.Add((variable, set));
            }
        }

        Binding("เป้าหมาย", "เป้าปัจจุบันจากเซนเซอร์", task.castTarget, v => task.castTarget = v);
        Binding("ใช้ผลการเล็ง", "ใช้เป้าหมายโดยตรง", task.aim, v => task.aim = v);
        Binding("เมื่อเริ่มร่าย", "ไม่เปลี่ยนเงื่อนไข", task.followUpPendingGeneration,
            v => task.followUpPendingGeneration = v, true);

        var details = new Foldout { text = "ข้อมูลกราฟ", value = false };
        root.Add(details);
        if (graph != null && graph is not UnityEngine.Component && window?.AttachedToGraph?.Graph is not UnityEngine.Component)
        {
            var preview = new ObjectField("ตัวละครตัวอย่าง") { objectType = typeof(CharacteContext), value = owner };
            preview.RegisterValueChangedCallback(e =>
            {
                CastSkillSlotPreview.Choose(graph, e.newValue as CharacteContext);
                owner = CastSkillSlotPreview.Owner(graph, window);
                preview.SetValueWithoutNotify(owner);
                DrawSlot();
            });
            (owner ? (VisualElement)details : slotRow.parent).Add(preview);
        }
        FieldInspectorView.AddField(input.UnityObject, task, nameof(task.context), details, value => input.OnChangeEvent(value));
        details.Add(new Label($"Index {task.Index}   Parent {task.ParentIndex}   Sibling {task.SiblingIndex}"));
        root.SetEnabled(!EditorApplication.isPlayingOrWillChangePlaymode);
        return root;
    }
}
