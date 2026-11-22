using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public sealed class SpecialShootPointAuthoringTests
{
    GameObject model;
    SpecialShootPointAnchorSet set;
    SerializedObject data;

    [SetUp]
    public void SetUp()
    {
        model = new GameObject("Shoot point model");
        set = model.AddComponent<SpecialShootPointAnchorSet>();
        data = new SerializedObject(set);
    }

    [TearDown]
    public void TearDown()
    {
        data.Dispose();
        Object.DestroyImmediate(model);
    }

    Transform Bone(string name)
    {
        var child = new GameObject(name).transform;
        child.SetParent(model.transform, false);
        return child;
    }

    [Test]
    public void AddResetsDefaultsRejectsDuplicateAndForeignBonesAndSupportsUndo()
    {
        var first = Bone("First");
        var next = Bone("Next");
        Assert.That(SpecialShootPointAnchorSetEditor.AssignBone(data, -1, first), Is.Null);
        var radius = data.FindProperty("anchors").GetArrayElementAtIndex(0).FindPropertyRelative("colliderRadius");
        radius.floatValue = 2f;
        data.ApplyModifiedProperties();
        Assert.That(SpecialShootPointAnchorSetEditor.AssignBone(data, -1, first), Does.Contain("Point 1"));
        next.SetParent(null);
        try { Assert.That(SpecialShootPointAnchorSetEditor.AssignBone(data, -1, next), Is.Not.Null); }
        finally { next.SetParent(model.transform); }
        Undo.IncrementCurrentGroup();
        Assert.That(SpecialShootPointAnchorSetEditor.AssignBone(data, -1, next), Is.Null);
        var added = set.GetAnchor(1);
        Assert.That(added.anchor, Is.EqualTo(next));
        Assert.That(added.enabled, Is.True);
        Assert.That(added.localPosition, Is.EqualTo(Vector3.zero));
        Assert.That(added.localEulerAngles, Is.EqualTo(Vector3.zero));
        Assert.That(added.colliderRadius, Is.EqualTo(.25f));
        Assert.That(added.vfxScale, Is.EqualTo(1f));
        Assert.That(added.hitZone, Is.EqualTo(CharacterHitZone.Torso));
        Undo.FlushUndoRecordObjects();
        Undo.PerformUndo();
        Assert.That(set.Count, Is.EqualTo(1));
        Undo.PerformRedo();
        Assert.That(set.GetAnchor(1).anchor, Is.EqualTo(next));
    }

    [Test]
    public void RebindKeepsWorldPoseOnRotatedScaledBonesAndMatchesCollider()
    {
        var first = Bone("Shoulder");
        var second = Bone("Arm");
        first.localScale = new Vector3(.5f, 2f, 3f);
        first.rotation = Quaternion.Euler(35f, 60f, 5f);
        second.position = new Vector3(-4f, 7f, 2f);
        second.rotation = Quaternion.Euler(15f, -30f, 42f);
        second.localScale = new Vector3(2f, 1f, 1.5f);
        Assert.That(SpecialShootPointAnchorSetEditor.AssignBone(data, -1, first), Is.Null);
        var entry = data.FindProperty("anchors").GetArrayElementAtIndex(0);
        entry.FindPropertyRelative("localPosition").vector3Value = new Vector3(.4f, -.9f, .1f);
        entry.FindPropertyRelative("localEulerAngles").vector3Value = new Vector3(-20f, 2f, 40f);
        data.ApplyModifiedProperties();
        var old = set.GetAnchor(0);
        Vector3 center = first.TransformPoint(old.localPosition);
        Quaternion rotation = first.rotation * old.LocalRotation;
        Assert.That(SpecialShootPointAnchorSetEditor.AssignBone(data, 0, second), Is.Null);
        var rebound = set.GetAnchor(0);
        var point = new GameObject("Runtime point").transform;
        point.SetParent(second, false);
        point.localPosition = rebound.localPosition;
        point.localRotation = rebound.LocalRotation;
        Assert.That(Vector3.Distance(point.position, center), Is.LessThan(.0001f));
        Assert.That(Quaternion.Angle(point.rotation, rotation), Is.LessThan(.05f));
        var sphere = point.gameObject.AddComponent<SphereCollider>();
        sphere.radius = rebound.colliderRadius;
        Physics.SyncTransforms();
        Assert.That(SpecialShootPointAnchorSetEditor.WorldRadius(rebound),
            Is.EqualTo(sphere.bounds.extents.x).Within(.0001f));
    }

    [Test]
    public void ModelPickerCancelOrStaleBindingLeavesListIntact()
    {
        var bone = Bone("Shoulder");
        bool valid = true;
        SkillHitboxBonePickerWindow Open() => SkillHitboxBonePickerWindow.OpenForShootPoint(
            model.transform, bone, () => valid, chosen => SpecialShootPointAnchorSetEditor.AssignBone(data, -1, chosen));
        Open().Close();
        Assert.That(set.Count, Is.Zero);
        var picker = Open();
        try
        {
            valid = false;
            Assert.That(picker.ApplySelection(), Is.False);
            Assert.That(set.Count, Is.Zero);
            valid = true;
            Assert.That(picker.ApplySelection(), Is.True);
            Assert.That(set.GetAnchor(0).anchor, Is.EqualTo(bone));
            Assert.That(picker.ApplySelection(), Is.False);
            Assert.That(set.Count, Is.EqualTo(1));
        }
        finally { picker.Close(); }
    }

    [Test]
    public void VfxBonePickerStillReturnsAnimatorRelativePathOnConfirm()
    {
        model.SetActive(false);
        model.AddComponent<Animator>();
        var source = model.AddComponent<SetAnimationVfxData>();
        Bone("Shoulder");
        using var sourceData = new SerializedObject(source);
        sourceData.FindProperty("characterRoot").objectReferenceValue = model.transform;
        sourceData.ApplyModifiedPropertiesWithoutUndo();
        string confirmed = null;
        var picker = SkillHitboxBonePickerWindow.OpenForVfx(source, "Shoulder", () => true,
            path => { confirmed = path; return true; });
        try
        {
            Assert.That(confirmed, Is.Null);
            Assert.That(picker.ApplySelection(), Is.True);
            Assert.That(confirmed, Is.EqualTo("Shoulder"));
        }
        finally { picker.Close(); }
    }

    [Test]
    public void PrefabInspectorConfirmsOneNewPointAndRejectsAnOutdatedRow()
    {
        string path = AssetDatabase.GenerateUniqueAssetPath("Assets/_ShootPointPickerTest.prefab");
        Assert.That(AssetDatabase.CopyAsset("Assets/Prefab/EnemyVisual/GR_NM01.prefab", path), Is.True);
        var previousTool = Tools.current;
        SpecialShootPointAnchorSetEditor inspector = null;
        SkillHitboxBonePickerWindow picker = null;
        try
        {
            var stage = PrefabStageUtility.OpenPrefab(path);
            var owner = stage.prefabContentsRoot.GetComponentInChildren<SpecialShootPointAnchorSet>(true);
            int index = owner.Count;
            var spare = SkillHitboxBonePickerWindow.CollectBones(owner.transform, false, null)
                .First(b => b != owner.transform && owner.Anchors.All(a => a.anchor != b));
            inspector = (SpecialShootPointAnchorSetEditor)Editor.CreateEditor(owner);
            picker = inspector.OpenPicker(-1);
            typeof(SkillHitboxBonePickerWindow).GetField("selected", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(picker, spare);
            Assert.That(picker.ApplySelection(), Is.True);
            Assert.That(owner.GetAnchor(index).anchor, Is.EqualTo(spare));
            picker.Close();
            picker = inspector.OpenPicker(index);
            using var secondInspector = new SerializedObject(owner);
            secondInspector.FindProperty("anchors").DeleteArrayElementAtIndex(0);
            secondInspector.ApplyModifiedProperties();
            Assert.That(picker.ApplySelection(), Is.False);
            Assert.That(owner.Count, Is.EqualTo(index));
        }
        finally
        {
            if (picker != null) picker.Close();
            if (inspector != null) Object.DestroyImmediate(inspector);
            Tools.current = previousTool;
            var stage = PrefabStageUtility.GetCurrentPrefabStage();
            if (stage != null && stage.assetPath == path)
            {
                stage.ClearDirtiness();
                StageUtility.GoToMainStage();
            }
            AssetDatabase.DeleteAsset(path);
        }
    }

    [UnityEngine.TestTools.UnityTest]
    public System.Collections.IEnumerator PlacementHidesOnlyBodyGizmoTypesAndRestoresMixedPreferences()
    {
        bool Visible(System.Type type)
        {
            Assert.That(GizmoUtility.TryGetGizmoInfo(type, out var info), Is.True);
            return info.gizmoEnabled;
        }
        var box = typeof(BoxCollider);
        var capsule = typeof(CapsuleCollider);
        var camera = typeof(Camera);
        bool boxBefore = Visible(box), capsuleBefore = Visible(capsule), cameraBefore = Visible(camera);
        var view = SceneView.lastActiveSceneView;
        bool viewBefore = view != null && view.drawGizmos;
        var stage = PrefabStageUtility.OpenPrefab("Assets/Prefab/EnemyVisual/GR_NM01.prefab");
        var owner = stage.prefabContentsRoot.GetComponentInChildren<SpecialShootPointAnchorSet>(true);
        var inspector = (SpecialShootPointAnchorSetEditor)Editor.CreateEditor(owner);
        try
        {
            Selection.activeGameObject = owner.gameObject;
            var colliders = owner.GetComponentsInChildren<Collider>(true);
            var enabled = colliders.Select(c => c.enabled).ToArray();
            GizmoUtility.SetGizmoEnabled(box, true, false);
            GizmoUtility.SetGizmoEnabled(capsule, false, false);
            if (view != null) view.drawGizmos = false;
            inspector.SelectPoint(0);
            Assert.That(Visible(box) || Visible(capsule), Is.False);
            inspector.SetBodyCollidersVisible(true);
            Assert.That(Visible(box) && Visible(capsule), Is.True);
            if (view != null) Assert.That(view.drawGizmos, Is.True);
            inspector.SelectPoint(1);
            Assert.That(Visible(capsule), Is.True);
            inspector.EndPreview();
            Assert.That(Visible(box), Is.True);
            Assert.That(Visible(capsule), Is.False);
            if (view != null) Assert.That(view.drawGizmos, Is.False);
            inspector.SelectPoint(0);
            Assert.That(Visible(box), Is.False);
            Selection.activeGameObject = null;
            yield return null; // Unity dispatches selectionChanged on the next Editor update.
            Assert.That(Visible(box), Is.True);
            CollectionAssert.AreEqual(enabled, colliders.Select(c => c.enabled).ToArray());
            Assert.That(Visible(camera), Is.EqualTo(cameraBefore));
            Assert.That(stage.scene.isDirty, Is.False);
        }
        finally
        {
            Object.DestroyImmediate(inspector);
            StageUtility.GoToMainStage();
            GizmoUtility.SetGizmoEnabled(box, boxBefore, false);
            GizmoUtility.SetGizmoEnabled(capsule, capsuleBefore, false);
            if (view != null) view.drawGizmos = viewBefore;
        }
    }

    [Test]
    public void VfxPreviewUsesRuntimePrefabTracksScaledBonesAndReleasesItsScene()
    {
        var profile = AssetDatabase.LoadAssetAtPath<SpecialShootPointProfileSO>(
            "Assets/Data/Combat/SpecialShootPoint/DefaultSpecialShootPointProfile.asset");
        var bone = Bone("Arm");
        model.transform.localScale = new Vector3(2f, .7f, 1.3f);
        bone.localRotation = Quaternion.Euler(12f, 35f, 55f);
        var point = new SpecialShootPointAnchor { anchor = bone, localPosition = Vector3.up * .3f, vfxScale = .6f };
        int children = bone.childCount;
        var scene = EditorSceneManager.NewPreviewScene();
        SpecialShootPointInstance clone = null;
        try
        {
            using var preview = new SpecialShootPointVfxPreview(scene, profile, point);
            clone = preview.Instance;
            Assert.That(clone.gameObject.scene, Is.Not.EqualTo(model.scene));
            Assert.That(EditorSceneManager.IsPreviewScene(clone.gameObject.scene), Is.True);
            var sourceVisual = profile.runtimePointPrefab.GetComponentInChildren<SpecialShootPointTargetVisual>();
            var visual = clone.GetComponentInChildren<SpecialShootPointTargetVisual>();
            Assert.That(visual.GetComponent<Renderer>().sharedMaterial,
                Is.SameAs(sourceVisual.GetComponent<Renderer>().sharedMaterial));
            Vector3 startScale = visual.transform.localScale;
            preview.Advance(profile, point, .2f);
            Assert.That(visual.transform.localScale.magnitude, Is.GreaterThan(startScale.magnitude));
            Assert.That(Vector3.Distance(visual.transform.localScale, sourceVisual.transform.localScale * .6f),
                Is.LessThan(.001f));
            point.vfxScale = 1.2f;
            point.localPosition = Vector3.right * .5f;
            bone.localRotation = Quaternion.Euler(40f, 20f, 10f);
            preview.Advance(profile, point, 0f);
            Assert.That(Vector3.Distance(clone.transform.position, bone.TransformPoint(point.localPosition)), Is.LessThan(.001f));
            Assert.That(Vector3.Distance(visual.transform.localScale, sourceVisual.transform.localScale * 1.2f),
                Is.LessThan(.001f));
            Assert.That(clone.HitCollider.enabled, Is.False);
            Assert.That(bone.childCount, Is.EqualTo(children));
        }
        finally { EditorSceneManager.ClosePreviewScene(scene); }
        Assert.That(clone == null, Is.True);
    }

    [Test]
    public void AllVfxPreviewsEnabledAnchorsTogetherAndSelectionCanBeIsolated()
    {
        foreach (var name in new[] { "PreviewFirst", "PreviewSecond", "PreviewDisabled" })
            SpecialShootPointAnchorSetEditor.AssignBone(data, -1, Bone(name));
        data.FindProperty("anchors").GetArrayElementAtIndex(2).FindPropertyRelative("enabled").boolValue = false;
        data.ApplyModifiedPropertiesWithoutUndo();
        string path = AssetDatabase.GenerateUniqueAssetPath("Assets/_ShootPointAllVfxTest.prefab");
        PrefabUtility.SaveAsPrefabAsset(model, path);
        SpecialShootPointAnchorSetEditor inspector = null;
        SpecialShootPointInstance[] Markers() => Resources.FindObjectsOfTypeAll<SpecialShootPointInstance>()
            .Where(p => EditorSceneManager.IsPreviewScene(p.gameObject.scene) && p.transform.parent != null &&
                        p.transform.parent.name.StartsWith("Preview")).ToArray();
        try
        {
            var stage = PrefabStageUtility.OpenPrefab(path);
            var owner = stage.prefabContentsRoot.GetComponent<SpecialShootPointAnchorSet>();
            Selection.activeGameObject = owner.gameObject;
            inspector = (SpecialShootPointAnchorSetEditor)Editor.CreateEditor(owner);
            inspector.SelectPoint(0);
            inspector.SetPreviewMode(SpecialShootPointAnchorSetEditor.PreviewMode.Both);
            var both = Markers();
            CollectionAssert.AreEquivalent(new[] { "PreviewFirst", "PreviewSecond" }, both.Select(p => p.transform.parent.name));
            var scene = both[0].gameObject.scene;
            Assert.That(both.All(p => p.gameObject.scene == scene && !p.HitCollider.enabled), Is.True);
            inspector.SelectPoint(1);
            CollectionAssert.AreEquivalent(both, Markers());
            inspector.SetShowAllVfx(false);
            Assert.That(Markers().Single().transform.parent.name, Is.EqualTo("PreviewSecond"));
            inspector.SelectPoint(0);
            Assert.That(Markers().Single().transform.parent.name, Is.EqualTo("PreviewFirst"));
            inspector.SetShowAllVfx(true);
            Assert.That(Markers().Length, Is.EqualTo(2));
            inspector.SetPreviewMode(SpecialShootPointAnchorSetEditor.PreviewMode.Collider);
            Assert.That(Markers(), Is.Empty);
            Assert.That(scene.isLoaded, Is.False);
            Assert.That(stage.scene.isDirty, Is.False);
        }
        finally
        {
            if (inspector != null) Object.DestroyImmediate(inspector);
            StageUtility.GoToMainStage();
            AssetDatabase.DeleteAsset(path);
        }
    }

    [Test]
    public void GrNm01CopyRetainsAddedBoneAndOffsetOnReopen()
    {
        const string source = "Assets/Prefab/EnemyVisual/GR_NM01.prefab";
        string path = AssetDatabase.GenerateUniqueAssetPath("Assets/_ShootPointAuthoringTest.prefab");
        Assert.That(AssetDatabase.CopyAsset(source, path), Is.True);
        try
        {
            int index;
            string bonePath;
            var offset = new Vector3(.12f, -.08f, .25f);
            using (var edit = new PrefabUtility.EditPrefabContentsScope(path))
            {
                var anchors = edit.prefabContentsRoot.GetComponentInChildren<SpecialShootPointAnchorSet>(true);
                index = anchors.Count;
                var bone = SkillHitboxBonePickerWindow.CollectBones(anchors.transform, false, null)
                    .First(b => b != anchors.transform && anchors.Anchors.All(a => a.anchor != b));
                bonePath = AnimationUtility.CalculateTransformPath(bone, anchors.transform);
                using var serialized = new SerializedObject(anchors);
                Assert.That(SpecialShootPointAnchorSetEditor.AssignBone(serialized, -1, bone), Is.Null);
                serialized.FindProperty("anchors").GetArrayElementAtIndex(index)
                    .FindPropertyRelative("localPosition").vector3Value = offset;
                serialized.ApplyModifiedProperties();
            }
            var reopened = AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponentInChildren<SpecialShootPointAnchorSet>(true);
            Assert.That(reopened.GetAnchor(index).anchor, Is.EqualTo(reopened.transform.Find(bonePath)));
            Assert.That(reopened.GetAnchor(index).localPosition, Is.EqualTo(offset));
        }
        finally { AssetDatabase.DeleteAsset(path); }
    }
}
