using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed class ProjectileSpreadPreviewTests
{
    [TestCase(false)]
    [TestCase(true)]
    public void FrameRingKeepsTheChosenViewingAngleAndProjection(bool orthographic)
    {
        var view = SceneView.lastActiveSceneView ?? EditorWindow.GetWindow<SceneView>();
        var pivot = view.pivot;
        var rotation = view.rotation;
        var size = view.size;
        var projection = view.orthographic;
        try
        {
            var angle = Quaternion.Euler(21, 37, 0);
            view.LookAt(pivot, angle, size, orthographic, true);
            var center = pivot + Vector3.right;
            ProjectileSpreadPreview.FrameRing(view, center, 7f);
            Assert.That(view.orthographic, Is.EqualTo(orthographic));
            Assert.That(Quaternion.Angle(angle, view.rotation), Is.LessThan(.05f));
            Assert.That(Vector3.Distance(view.pivot, center), Is.LessThan(.001f));
            Assert.That(view.size, Is.EqualTo(7f).Within(.001f));
        }
        finally { view.LookAt(pivot, rotation, size, projection, true); }
    }

    [TestCase(0.15f, 0f, 0f)]
    [TestCase(2f, 0f, 2f)]
    [TestCase(4f, -8f, 3f)]
    public void EightSpokesTurnOutwardThenReachTheSharedTarget(float radius, float x, float z)
    {
        Vector3 target = new Vector3(x, 0f, z);
        for (int i = 0; i < ProjectileSpreadPreview.ShotCount; i++)
        {
            Vector3 direction = ProjectileSpreadPreview.Direction(i, Quaternion.identity);
            Vector3 next = ProjectileSpreadPreview.Direction((i + 1) % 8, Quaternion.identity);
            Assert.That(Vector3.Angle(direction, next), Is.EqualTo(45f).Within(0.001f));
            Vector3 tip = direction * radius;
            ProjectileSpreadPreview.ReturnControls(tip, direction, Vector3.up, target, radius, Vector3.zero, out var b, out var c);
            Assert.That(Vector3.Distance(Vector3.zero, tip), Is.EqualTo(radius).Within(0.001f));
            Assert.That(Vector3.Dot((b - tip).normalized, direction), Is.GreaterThan(0.999f));
            Assert.That(ProjectileSpreadPreview.Bezier(tip, b, c, target, 0f), Is.EqualTo(tip));
            Assert.That(ProjectileSpreadPreview.Bezier(tip, b, c, target, 1f), Is.EqualTo(target));
        }
    }

    [TestCase(2f, 6f, 0.75f, 0f, 0f, 0f)]
    [TestCase(3f, -1f, -4f, -90f, 0f, 0f)]
    [TestCase(2f, 6f, 0.75f, 0f, 0f, 90f)]
    [TestCase(3f, -1f, -4f, 35f, 17f, 56f)]
    public void DragMovesEachMidpointInShotSpaceAndKeepsBothEnds(float radius, float x, float z, float pitch, float yaw, float roll)
    {
        var offset = new Vector3(1.25f, 0f, -0.6f);
        var target = new Vector3(x, 0f, z);
        var orientation = Quaternion.Euler(pitch, yaw, roll);
        var normal = orientation * Vector3.up;
        for (int i = 0; i < ProjectileSpreadPreview.ShotCount; i++)
        {
            Vector3 dir = ProjectileSpreadPreview.Direction(i, orientation);
            Assert.That(Vector3.Dot(normal, dir), Is.EqualTo(0f).Within(0.0001f));
            Vector3 tip = dir * radius;
            ProjectileSpreadPreview.ReturnControls(tip, dir, normal, target, radius, Vector3.zero, out var b, out var c);
            var before = ProjectileSpreadPreview.Bezier(tip, b, c, target, 0.5f);
            ProjectileSpreadPreview.ReturnControls(tip, dir, normal, target, radius, offset, out var editedB, out var editedC);
            var after = ProjectileSpreadPreview.Bezier(tip, editedB, editedC, target, 0.5f);
            var expected = Quaternion.LookRotation(dir, normal) * offset;
            Assert.That(Vector3.Distance(after - before, expected), Is.LessThan(0.0001f));
            Assert.That(editedB, Is.EqualTo(b));
            Assert.That(ProjectileSpreadPreview.Bezier(tip, editedB, editedC, target, 0f), Is.EqualTo(tip));
            Assert.That(ProjectileSpreadPreview.Bezier(tip, editedB, editedC, target, 1f), Is.EqualTo(target));
        }
    }
}
