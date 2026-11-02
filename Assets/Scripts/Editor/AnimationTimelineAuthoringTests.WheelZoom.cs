#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed partial class AnimationTimelineAuthoringTests
{
    public IEnumerator TimelineWheelZoomUsesMouseAnchor()
    {
        foreach (string mode in new[] { "main", "hitbox", "all" })
        {
            var skill = mode == "all" ? RushWorkspaceSkill() : WorkspaceSkill();
            var window = Window(skill, out _);
            if (mode == "all") Call(window, "SetAllEntriesView", true);
            Field(window, "hitboxMode", mode == "hitbox");
            Field(window, "selectionLocked", true); Field(window, "boxSelectionMode", true);
            Field(window, "normalizedTime", .42f); Field(window, "allSeconds", .31f);
            window.Show(); window.position = new Rect(40, 40, 1500, 900); window.Focus(); window.Repaint();
            yield return null; yield return null;
            var view = Field<AnimationTimelineViewport>(window, mode == "all" ? "allViewport" : "viewport");
            var offset = Field<Vector2>(window, "windowGuiOrigin") - window.position.position;
            Vector2 point;
            Rect details;
            if (mode == "all")
            {
                var rect = Field<Rect>(window, "allTimelineRect");
                point = new Vector2(rect.x + rect.width * .37f, rect.y + 12) + offset;
                details = Field<Rect>(window, "eventPanelRect");
            }
            else if (mode == "hitbox")
            {
                var rect = Field<SkillHitboxTimelineAdapter>(window, "hitboxPanel").TimelineScreenRect;
                point = new Vector2(rect.x + 100 + (rect.width - 112) * .37f, rect.y + 12) - window.position.position;
                details = Field<Rect>(window, "hitboxDetailsRect");
            }
            else
            {
                var draft = Field<AnimationTimelineDraftSession>(window, "timelineDraft");
                var source = (IAnimationVfxTimelineSource)Call(window, "GetSource");
                var events = source.Transition.SerializedEvents;
                var indices = Enumerable.Range(0, events.NormalizedTimes.Length - 1).Where(i => events.Names[i]?.name == "Vfx").ToArray();
                var rects = Field<Dictionary<string, Rect>>(window, "eventMarkerRects");
                var first = rects[draft.IdAt(source, indices[0])]; var second = rects[draft.IdAt(source, indices[1])];
                float width = (second.center.x - first.center.x) / .5f;
                point = new Vector2(first.center.x + width * (.37f - .2f), first.center.y) + offset;
                details = Field<Rect>(window, "eventPanelRect");
            }
            string before = JsonUtility.ToJson(Field<AnimationTimelineDraftSession>(window, "timelineDraft"));
            string hitBefore = JsonUtility.ToJson(Field<SkillHitboxAuthoringSession>(window, "hitboxSession"));
            void Wheel(Vector2 at, float delta) => window.SendEvent(new Event { type = EventType.ScrollWheel, mousePosition = at, delta = new Vector2(0, delta) });
            Wheel(point, -2); window.Repaint(); yield return null; yield return null;
            Assert.That(view.zoom, Is.EqualTo(Mathf.Pow(1.15f, 2)).Within(.0001f), mode + ": wheel zoom needs no Ctrl.");
            Assert.That(view.start + view.Span * .37f, Is.EqualTo(.37f).Within(.001f), mode + ": cursor time stays anchored.");
            Wheel(details.center + offset, 3);
            Assert.That(view.zoom, Is.EqualTo(Mathf.Pow(1.15f, 2)).Within(.0001f), "Scrolling details must not zoom the timeline.");
            Wheel(point, 2);
            Assert.That(view.zoom, Is.EqualTo(1f).Within(.0001f)); Assert.That(view.start, Is.EqualTo(0f).Within(.0001f));
            Wheel(point, -100);
            Assert.That(view.zoom, Is.EqualTo(mode == "all" ? 32 : 64));
            Wheel(point, 100); Assert.That(view.zoom, Is.EqualTo(1));
            view.SetZoom(4, .5f); view.start = .25f;
            window.Repaint(); yield return null; yield return null;
            void Middle(EventType type, Vector2 at) => window.SendEvent(new Event { type = type, button = 2, mousePosition = at });
            Middle(EventType.MouseDown, point);
            Assert.That(Field<int>(window, "timelinePanControl"), Is.Not.Zero, mode + ": middle button captures viewport panning.");
            Middle(EventType.MouseDrag, point + Vector2.right * 60);
            Assert.That(view.start, Is.LessThan(.25f), "Dragging right pulls earlier time into view.");
            Assert.That(view.zoom, Is.EqualTo(4));
            Middle(EventType.MouseDrag, point);
            Assert.That(view.start, Is.EqualTo(.25f).Within(.0001f));
            Middle(EventType.MouseDrag, point + Vector2.left * 100000);
            Assert.That(view.start, Is.EqualTo(.75f));
            Middle(EventType.MouseDrag, point + Vector2.right * 100000);
            Assert.That(view.start, Is.EqualTo(0));
            Middle(EventType.MouseUp, point + Vector2.right * 100000);
            Assert.That(GUIUtility.hotControl, Is.Zero, "Release outside the timeline ends capture.");
            Middle(EventType.MouseDown, point);
            window.SendEvent(new Event { type = EventType.KeyDown, keyCode = KeyCode.Escape });
            Assert.That(Field<int>(window, "timelinePanControl"), Is.Zero);
            Assert.That(GUIUtility.hotControl, Is.Zero);
            Middle(EventType.MouseDown, point); Call(window, "OnLostFocus");
            Assert.That(Field<int>(window, "timelinePanControl"), Is.Zero);
            Assert.That(GUIUtility.hotControl, Is.Zero);
            Middle(EventType.MouseDown, details.center + offset);
            Assert.That(Field<int>(window, "timelinePanControl"), Is.Zero, "Panning only starts over the timeline.");
            Middle(EventType.MouseUp, details.center + offset);
            Assert.That(Field<float>(window, "normalizedTime"), Is.EqualTo(.42f));
            Assert.That(Field<float>(window, "allSeconds"), Is.EqualTo(.31f));
            Assert.That(Field<List<string>>(window, "selectedMarkerIds"), Is.Empty);
            Assert.That(JsonUtility.ToJson(Field<AnimationTimelineDraftSession>(window, "timelineDraft")), Is.EqualTo(before));
            Assert.That(JsonUtility.ToJson(Field<SkillHitboxAuthoringSession>(window, "hitboxSession")), Is.EqualTo(hitBefore));
        }
    }
}
#endif
