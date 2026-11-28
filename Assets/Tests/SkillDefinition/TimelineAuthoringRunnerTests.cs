using System;
using System.Collections;
using System.Reflection;
using System.Runtime.ExceptionServices;
using NUnit.Framework;

// Test-assembly bridge for the editor tool living in Unity's default Editor assembly.
public sealed class TimelineAuthoringRunnerTests
{
    [Test]
    public void SourceAssetPickerRestoresSearchAfterDismissSelectAndClear()
    {
        var type = Type.GetType("AnimationVfxSourceAssetDropdown, Assembly-CSharp-Editor", true);
        const BindingFlags members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        var popupField = type.BaseType.GetField("m_WindowInstance", members);
        var search = popupField.FieldType.GetProperty("searchString", members);
        var tree = popupField.FieldType.GetField("m_CurrentlyRenderedTree", members);
        var key = "RB.AnimationVfx.SourceAsset.Search." + UnityEditor.PlayerSettings.productGUID;
        bool hadKey = UnityEditor.EditorPrefs.HasKey(key);
        string original = UnityEditor.EditorPrefs.GetString(key);
        var previous = UnityEditor.EditorWindow.focusedWindow;
        UnityEditor.EditorWindow popup = null;
        UnityEngine.ScriptableObject selected = null;
        void Open()
        {
            var picker = Activator.CreateInstance(type, false, (Action<UnityEngine.ScriptableObject>)(asset => selected = asset));
            type.GetMethod("ShowPicker").Invoke(picker, new object[] { new UnityEngine.Rect(50, 50, 560, 20) });
            popup = (UnityEditor.EditorWindow)popupField.GetValue(picker);
        }
        try
        {
            UnityEditor.EditorPrefs.DeleteKey(key);
            Open();
            search.SetValue(popup, "xgr");
            popup.Close();
            Assert.That(UnityEditor.EditorPrefs.GetString(key), Is.EqualTo("xgr"), "Dismiss saves the search");
            Open();
            Assert.That(search.GetValue(popup), Is.EqualTo("xgr"));
            var results = (UnityEditor.IMGUI.Controls.AdvancedDropdownItem)tree.GetValue(popup);
            Assert.That(results.children, Is.Not.Empty);
            foreach (var item in results.children) StringAssert.Contains("xgr", item.name.ToLowerInvariant());
            popupField.FieldType.GetMethod("CloseWindow", members).Invoke(popup, null);
            Assert.That(selected, Is.Not.Null);
            Assert.That(popup == null, Is.True);
            Open();
            Assert.That(search.GetValue(popup), Is.EqualTo("xgr"));
            search.SetValue(popup, string.Empty);
            popup.Close();
            Open();
            Assert.That(search.GetValue(popup), Is.Null.Or.Empty);
            Assert.That(((UnityEditor.IMGUI.Controls.AdvancedDropdownItem)tree.GetValue(popup)).name, Is.EqualTo("Source Asset"));
        }
        finally
        {
            if (popup != null) popup.Close();
            if (hadKey) UnityEditor.EditorPrefs.SetString(key, original);
            else UnityEditor.EditorPrefs.DeleteKey(key);
            if (previous != null) previous.Focus();
        }
    }

    [UnityEngine.TestTools.UnityTest]
    public IEnumerator VfxPivotSelectionClickAndDragKeepsTimelineFocus() => CameraShakeRoutine("VfxPivotSelectionClickAndDragKeepsTimelineFocus");

    [UnityEngine.TestTools.UnityTest]
    public IEnumerator AddHitToolbarSelectsNewShapeOnEveryClick() => CameraShakeRoutine("AddHitToolbarSelectsNewShapeOnEveryClick");
    [UnityEngine.TestTools.UnityTest]
    public IEnumerator HitboxShapeToolKeysWorkInTimelineAndScene() => CameraShakeRoutine("HitboxShapeToolKeysWorkInTimelineAndScene");
    [UnityEngine.TestTools.UnityTest]
    public IEnumerator HitCopyButtonsCreateIndependentHits() => CameraShakeRoutine("HitCopyButtonsCreateIndependentHits");
    [UnityEngine.TestTools.UnityTest]
    public IEnumerator FirstHitboxEmptyStateButtonCreatesEditableShape() => CameraShakeRoutine("FirstHitboxEmptyStateButtonCreatesEditableShape");
    [Test] public void RevertVfxRestoresCompleteCueWithoutAliasing() => CameraShakePreview("RevertVfxRestoresCompleteCueWithoutAliasing");
    [Test] public void DashFlareAtPlayheadSavesOneShotAboveCaster() => CameraShakePreview(nameof(DashFlareAtPlayheadSavesOneShotAboveCaster));
    static Type Fixture => Type.GetType("AnimationTimelineAuthoringTests, Assembly-CSharp-Editor", true);
    [Test] public void PlayerParryWindowAuthoring() => CameraShakePreview("PlayerParryWindowAuthoring");
    [Test] public void DuplicateProjectileReleasePreservesLocalOverridesAndParry() => CameraShakePreview(nameof(DuplicateProjectileReleasePreservesLocalOverridesAndParry));
    [Test] public void ProjectileReleaseContextMenuCopiesTheClickedMarker() => CameraShakePreview(nameof(ProjectileReleaseContextMenuCopiesTheClickedMarker));
    [Test] public void DuplicateProjectileReleaseKeepsDefaultsAndSharedPresetsAtClipEnd() => CameraShakePreview(nameof(DuplicateProjectileReleaseKeepsDefaultsAndSharedPresetsAtClipEnd));
    [Test] public void MeleeApproachDraft() => CameraShakePreview("MeleeApproachDraft");
    [UnityEngine.TestTools.UnityTest] public IEnumerator MeleeApproachFields() => CameraShakeRoutine("MeleeApproachFields");
    [UnityEngine.TestTools.UnityTest] public IEnumerator PlayerParryWindowLayout() => CameraShakeRoutine("PlayerParryWindowLayout");

    [Test] public void SelectionDetailsAction05PreservesEightEventPoses() => CameraShakePreview("SelectionDetailsAction05PreservesEightEventPoses");
    [Test] public void SelectionDetailsSharedSlotAndAudioDrag() => CameraShakePreview("SelectionDetailsSharedSlotAndAudioDrag");

    [Test] public void HitLagBatchSaveUndoAndPreviewClocks() => CameraShakePreview("HitLagBatchSaveUndoAndPreviewClocks");
    [Test] public void HitLagSchemaUpgradePreservesDrafts() => CameraShakePreview("HitLagSchemaUpgradePreservesDrafts");
    [UnityEngine.TestTools.UnityTest] public IEnumerator HitLagTimelinePreviewAndLayout() => CameraShakeRoutine("HitLagTimelinePreviewAndLayout");

    [UnityEngine.TestTools.UnityTest]
    public IEnumerator TimelineWheelZoomUsesMouseAnchor() => CameraShakeRoutine("TimelineWheelZoomUsesMouseAnchor");

    [Test]
    public void BatchCameraShakeEditsOnlyChangedFieldsAndSaves() => CameraShakePreview("BatchCameraShakeEditsOnlyChangedFieldsAndSaves");

    [UnityEngine.TestTools.UnityTest]
    public IEnumerator BatchCameraShakeMixedNumericInput() => CameraShakeRoutine("BatchCameraShakeMixedNumericInput");

    [Test]
    public void BatchCameraShakePhaseIsolation() => CameraShakePreview("BatchCameraShakePhaseIsolation");

    [UnityEngine.TestTools.UnityTest]
    public IEnumerator TimelineBoxSelectionToolKeepsPlayhead() => CameraShakeRoutine("TimelineBoxSelectionToolKeepsPlayhead");

    [UnityEngine.TestTools.UnityTest]
    public IEnumerator TimelineBoxSelectionRushToolAndRuler() => CameraShakeRoutine("TimelineBoxSelectionRushToolAndRuler");

    [UnityEngine.TestTools.UnityTest]
    public IEnumerator TimelineMultiEventSelectionAndDrag() => CameraShakeRoutine("TimelineMultiEventSelectionAndDrag");

    [Test]
    public void TimelineMultiEventHitPairAndPhaseOwnership() => CameraShakePreview("TimelineMultiEventHitPairAndPhaseOwnership");

    [Test]
    public void TimelineMultiEventRushPhaseBounds() => CameraShakePreview("TimelineMultiEventRushPhaseBounds");

    [TestCase("CameraShakePreviewMatchesRuntimeSignal")]
    [TestCase("CameraShakePreviewDraftAndCameraLifecycle")]
    [TestCase("CameraShakePreviewShoulderMatchesGameplayRig")]
    [TestCase("CameraShakePreviewStandaloneProfileOwnership")]
    [TestCase("CameraShakeTimelinePlayFollowsTransport")]
    [TestCase("CameraShakeTimelineRushAndCutsceneClocks")]
    [TestCase("CameraShakeTimelineOwnershipAndCleanup")]
    public void CameraShakePreview(string method)
    {
        var fixture = Activator.CreateInstance(Fixture);
        Fixture.GetMethod("Setup").Invoke(fixture, null);
        try { Fixture.GetMethod(method).Invoke(fixture, null); }
        catch (TargetInvocationException ex) when (ex.InnerException != null)
        { ExceptionDispatchInfo.Capture(ex.InnerException).Throw(); throw; }
        finally { Fixture.GetMethod("Cleanup").Invoke(fixture, null); }
    }

    [UnityEngine.TestTools.UnityTest]
    public IEnumerator CameraShakePreviewVfxPlaybackAndRendering() => CameraShakeRoutine("CameraShakePreviewVfxPlaybackAndRendering");

    [UnityEngine.TestTools.UnityTest]
    public IEnumerator CameraShakeTimelinePlayButtonKeepsFocus() => CameraShakeRoutine("CameraShakeTimelinePlayButtonKeepsFocus");

    [UnityEngine.TestTools.UnityTest]
    public IEnumerator CameraShakeCheckboxesHideMarkersAndKeepSettings() => CameraShakeRoutine("CameraShakeCheckboxesHideMarkersAndKeepSettings");

    [UnityEngine.TestTools.UnityTest]
    public IEnumerator CameraShakeHitHandlesDragUndoAndSave() => CameraShakeRoutine("CameraShakeHitHandlesDragUndoAndSave");

    [UnityEngine.TestTools.UnityTest]
    public IEnumerator CameraShakeVfxHandlesKeepEffectsIndependent() => CameraShakeRoutine("CameraShakeVfxHandlesKeepEffectsIndependent");

    [UnityEngine.TestTools.UnityTest]
    public IEnumerator CameraShakeAllViewUsesSecondsAndSelectedPhase() => CameraShakeRoutine("CameraShakeAllViewUsesSecondsAndSelectedPhase");

    static IEnumerator CameraShakeRoutine(string method)
    {
        var fixture = Activator.CreateInstance(Fixture);
        Fixture.GetMethod("Setup").Invoke(fixture, null);
        IEnumerator routine = null;
        try
        {
            routine = (IEnumerator)Fixture.GetMethod(method).Invoke(fixture, null);
            while (routine.MoveNext()) yield return routine.Current;
        }
        finally { (routine as IDisposable)?.Dispose(); Fixture.GetMethod("Cleanup").Invoke(fixture, null); }
    }

    [TestCase("CameraShakeEditsUndoDuplicateAndSavePerHit")]
    [TestCase("CameraShakeStrengthDefaultsOffAndSanitizesInvalidValues")]
    [TestCase("CameraShakeSchemaUpgradePreservesOpenDrafts", false)]
    [TestCase("CameraShakeSchemaUpgradePreservesOpenDrafts", true)]
    public void HitCameraShakeAuthoring(string method, params object[] args)
    {
        var type = Type.GetType("SkillHitboxAuthoringTests, Assembly-CSharp-Editor", true);
        var fixture = Activator.CreateInstance(type);
        try { type.GetMethod(method).Invoke(fixture, args); }
        catch (TargetInvocationException ex) when (ex.InnerException != null)
        { ExceptionDispatchInfo.Capture(ex.InnerException).Throw(); throw; }
        finally { type.GetMethod("Cleanup").Invoke(fixture, null); }
    }
    [UnityEngine.TestTools.UnityTest]
    public IEnumerator HitboxGroupClipboardButtons()
    {
        var fixture = Activator.CreateInstance(Fixture);
        Fixture.GetMethod("Setup").Invoke(fixture, null);
        IEnumerator routine = null;
        try
        {
            routine = (IEnumerator)Fixture.GetMethod("HitboxGroupClipboardButtons").Invoke(fixture, null);
            while (routine.MoveNext()) yield return routine.Current;
        }
        finally { (routine as IDisposable)?.Dispose(); Fixture.GetMethod("Cleanup").Invoke(fixture, null); }
    }

    [UnityEngine.TestTools.UnityTest]
    public IEnumerator ParryInvalidImpactRemainsDraggable()
    {
        var fixture = Activator.CreateInstance(Fixture);
        Fixture.GetMethod("Setup").Invoke(fixture, null);
        IEnumerator routine = null;
        try
        {
            routine = (IEnumerator)Fixture.GetMethod("ParryInvalidImpactRemainsDraggable").Invoke(fixture, null);
            while (routine.MoveNext()) yield return routine.Current;
        }
        finally { (routine as IDisposable)?.Dispose(); Fixture.GetMethod("Cleanup").Invoke(fixture, null); }
    }

    [UnityEngine.TestTools.UnityTest]
    public IEnumerator ParryRangeClickSelectsWindow()
    {
        var fixture = Activator.CreateInstance(Fixture);
        Fixture.GetMethod("Setup").Invoke(fixture, null);
        IEnumerator routine = null;
        try
        {
            routine = (IEnumerator)Fixture.GetMethod("ParryRangeClickSelectsWindow").Invoke(fixture, null);
            while (routine.MoveNext()) yield return routine.Current;
        }
        finally { (routine as IDisposable)?.Dispose(); Fixture.GetMethod("Cleanup").Invoke(fixture, null); }
    }

    [UnityEngine.TestTools.UnityTest]
    public IEnumerator StandardSkillParryDetailsLayoutAndInput()
    {
        var fixture = Activator.CreateInstance(Fixture);
        Fixture.GetMethod("Setup").Invoke(fixture, null);
        IEnumerator routine = null;
        try
        {
            routine = (IEnumerator)Fixture.GetMethod("StandardSkillParryDetailsLayoutAndInput").Invoke(fixture, null);
            while (routine.MoveNext()) yield return routine.Current;
        }
        finally { (routine as IDisposable)?.Dispose(); Fixture.GetMethod("Cleanup").Invoke(fixture, null); }
    }

    [UnityEngine.TestTools.UnityTest]
    public IEnumerator RealWindowLayoutAndKeyboard()
    {
        var fixture = Activator.CreateInstance(Fixture);
        Fixture.GetMethod("Setup").Invoke(fixture, null);
        IEnumerator routine = null;
        try
        {
            routine = (IEnumerator)Fixture.GetMethod("RealWindowLayoutAndKeyboard").Invoke(fixture, null);
            while (routine.MoveNext()) yield return routine.Current;
        }
        finally { (routine as IDisposable)?.Dispose(); Fixture.GetMethod("Cleanup").Invoke(fixture, null); }
    }
    [UnityEngine.TestTools.UnityTest]
    public IEnumerator HitboxWorkspaceLayoutAndInput()
    {
        var fixture = Activator.CreateInstance(Fixture);
        Fixture.GetMethod("Setup").Invoke(fixture, null);
        IEnumerator routine = null;
        try
        {
            routine = (IEnumerator)Fixture.GetMethod("HitboxWorkspaceLayoutAndInput").Invoke(fixture, null);
            while (routine.MoveNext()) yield return routine.Current;
        }
        finally { (routine as IDisposable)?.Dispose(); Fixture.GetMethod("Cleanup").Invoke(fixture, null); }
    }
    [UnityEngine.TestTools.UnityTest]
    public IEnumerator VfxDetailsFillPanelAndScrollToLastEffect()
    {
        var fixture = Activator.CreateInstance(Fixture);
        Fixture.GetMethod("Setup").Invoke(fixture, null);
        IEnumerator routine = null;
        try
        {
            routine = (IEnumerator)Fixture.GetMethod("VfxDetailsFillPanelAndScrollToLastEffect").Invoke(fixture, null);
            while (routine.MoveNext()) yield return routine.Current;
        }
        finally { (routine as IDisposable)?.Dispose(); Fixture.GetMethod("Cleanup").Invoke(fixture, null); }
    }
    [UnityEngine.TestTools.UnityTest]
    public IEnumerator RushAllWindowDragAndDetails()
    {
        var fixture = Activator.CreateInstance(Fixture);
        Fixture.GetMethod("Setup").Invoke(fixture, null);
        IEnumerator routine = null;
        try
        {
            routine = (IEnumerator)Fixture.GetMethod("RushAllWindowDragAndDetails").Invoke(fixture, null);
            while (routine.MoveNext()) yield return routine.Current;
        }
        finally { (routine as IDisposable)?.Dispose(); Fixture.GetMethod("Cleanup").Invoke(fixture, null); }
    }
    [UnityEngine.TestTools.UnityTest]
    public IEnumerator RushParryAllWindowInput()
    {
        var fixture = Activator.CreateInstance(Fixture);
        Fixture.GetMethod("Setup").Invoke(fixture, null);
        IEnumerator routine = null;
        try
        {
            routine = (IEnumerator)Fixture.GetMethod("RushParryAllWindowInput").Invoke(fixture, null);
            while (routine.MoveNext()) yield return routine.Current;
        }
        finally { (routine as IDisposable)?.Dispose(); Fixture.GetMethod("Cleanup").Invoke(fixture, null); }
    }
    [UnityEngine.TestTools.UnityTest]
    public IEnumerator RushHitboxTimingGuideLayout()
    {
        var fixture = Activator.CreateInstance(Fixture);
        Fixture.GetMethod("Setup").Invoke(fixture, null);
        IEnumerator routine = null;
        try
        {
            routine = (IEnumerator)Fixture.GetMethod("RushHitboxTimingGuideLayout").Invoke(fixture, null);
            while (routine.MoveNext()) yield return routine.Current;
        }
        finally { (routine as IDisposable)?.Dispose(); Fixture.GetMethod("Cleanup").Invoke(fixture, null); }
    }
    [UnityEngine.TestTools.UnityTest]
    public IEnumerator HitboxParryLayoutDragAndFields()
    {
        var fixture = Activator.CreateInstance(Fixture);
        Fixture.GetMethod("Setup").Invoke(fixture, null);
        IEnumerator routine = null;
        try
        {
            routine = (IEnumerator)Fixture.GetMethod("HitboxParryLayoutDragAndFields").Invoke(fixture, null);
            while (routine.MoveNext()) yield return routine.Current;
        }
        finally { (routine as IDisposable)?.Dispose(); Fixture.GetMethod("Cleanup").Invoke(fixture, null); }
    }
    public static IEnumerable Cases()
    {
        foreach (var method in Fixture.GetMethods())
        {
            if (method.IsDefined(typeof(TestAttribute), false))
                yield return new TestCaseData(method.Name, Array.Empty<object>()).SetName("Timeline." + method.Name);
            foreach (TestCaseAttribute c in method.GetCustomAttributes(typeof(TestCaseAttribute), false))
                yield return new TestCaseData(method.Name, c.Arguments).SetName("Timeline." + method.Name + "(" + string.Join(",", c.Arguments) + ")");
        }
    }
    [TestCaseSource(nameof(Cases))]
    public void Run(string name, object[] args)
    {
        var fixture = Activator.CreateInstance(Fixture);
        try
        {
            Fixture.GetMethod("Setup").Invoke(fixture, null);
            Fixture.GetMethod(name).Invoke(fixture, args);
        }
        catch (TargetInvocationException ex) when (ex.InnerException != null)
        { ExceptionDispatchInfo.Capture(ex.InnerException).Throw(); throw; }
        finally { Fixture.GetMethod("Cleanup").Invoke(fixture, null); }
    }
}
