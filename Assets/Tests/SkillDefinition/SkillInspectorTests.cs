using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

public sealed class SkillInspectorTests
{
    const string Folder = "Assets/_SkillInspectorTests";
    const BindingFlags Flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    readonly List<Object> temporary = new();
    static Type Runtime(string name) => Type.GetType(name + ", Assembly-CSharp", true);
    static Type EditorType(string name) => Type.GetType(name + ", Assembly-CSharp-Editor", true);
    ScriptableObject Make(string name)
    {
        var obj = ScriptableObject.CreateInstance(Runtime(name));
        temporary.Add(obj);
        return obj;
    }
    static void Set(Object obj, string name, object value)
    {
        var field = obj.GetType().GetField(name, Flags);
        Assert.That(field, Is.Not.Null, name);
        field.SetValue(obj, value);
    }
    static object Get(Object obj, string name) => obj.GetType().GetField(name, Flags).GetValue(obj);
    static int Mask(Object skill)
    {
        object[] args = { skill, null };
        return Convert.ToInt32(EditorType("SkillInspectorVisibility").GetMethod("Evaluate", Flags).Invoke(null, args));
    }
    ScriptableObject Skill(string payloadType)
    {
        var skill = Make("SkillDefinition");
        if (payloadType != null) Set(skill, "payload", Make(payloadType));
        return skill;
    }
    ScriptableObject SavedSkill()
    {
        if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets", "_SkillInspectorTests");
        var skill = Skill(null);
        AssetDatabase.CreateAsset(skill, Folder + "/Skill.asset");
        return skill;
    }
    static bool Change(Object skill, bool combo, string type, bool approve, out string error)
    {
        object[] args = { skill, combo, type == null ? null : Runtime(type), new Func<string, bool>(_ => approve), null };
        bool success = (bool)EditorType("SkillInspectorAuthoring").GetMethod("ChangeType", Flags).Invoke(null, args);
        error = (string)args[4];
        return success;
    }

    [TearDown]
    public void Cleanup()
    {
        AssetDatabase.DeleteAsset(Folder);
        for (int i = temporary.Count - 1; i >= 0; i--)
            if (temporary[i] != null && !EditorUtility.IsPersistent(temporary[i])) Object.DestroyImmediate(temporary[i]);
        temporary.Clear();
    }

    [TestCase("ProjectileSkillPayloadDef", 31)]
    [TestCase("PrefabHitboxSkillPayloadDef", 17)]
    [TestCase("HealAreaSkillPayloadDef", 56)]
    [TestCase("ApplyStatusSkillPayloadDef", 16)]
    [TestCase("TauntSkillPayloadDef", 24)]
    [TestCase("MorphSkillPayloadDef", 0)]
    [TestCase("SpawnPickupSkillPayloadDef", 0)]
    [TestCase("SummonSkillPayloadDef", 59)]
    [TestCase("BarrierSkillPayloadDef", 24)]
    [TestCase("TargetedDeliverySkillPayloadDef", 16)]
    [TestCase(null, 63)]
    public void VisibilityMatchesConsumers(string type, int expected)
    {
        var skill = Skill(type);
        string before = EditorJsonUtility.ToJson(skill);
        Assert.That(Mask(skill), Is.EqualTo(expected));
        Assert.That(EditorJsonUtility.ToJson(skill), Is.EqualTo(before));
    }

    [Test]
    public void VisibilityFollowsOptionsAndNeverDependsOnStatValues()
    {
        var skill = Skill("SummonSkillPayloadDef");
        var payload = (Object)Get(skill, "payload");
        foreach (string flag in new[] { "useSkillProjectileCount", "useSkillEffectDuration", "inheritEffectDuration", "inheritAreaRadius", "inheritHealPower" }) Set(payload, flag, false);
        Assert.That(Mask(skill), Is.EqualTo(1));
        Set(skill, "baseHealPower", 999f);
        Assert.That(Mask(skill), Is.EqualTo(1));
        Set(payload, "inheritHealPower", true);
        Assert.That(Mask(skill), Is.EqualTo(33));
        Set(skill, "baseHealPower", 0f);
        Assert.That(Mask(skill), Is.EqualTo(33));
    }

    [Test]
    public void OptionalStatsFollowPayloadSwitches()
    {
        var taunt = Skill("TauntSkillPayloadDef");
        Set((Object)Get(taunt, "payload"), "useSkillStats", false);
        Assert.That(Mask(taunt), Is.Zero);
        var pickup = Skill("SpawnPickupSkillPayloadDef");
        Set((Object)Get(pickup, "payload"), "useSkillProjectileCount", true);
        Assert.That(Mask(pickup), Is.EqualTo(2));
        var delivery = Skill("TargetedDeliverySkillPayloadDef");
        Set((Object)Get(delivery, "payload"), "healMode", Enum.Parse(Runtime("DeliveryHealMode"), "Flat"));
        Assert.That(Mask(delivery), Is.EqualTo(48));
        Set((Object)Get(delivery, "payload"), "healFlatAmount", 99f);
        Assert.That(Mask(delivery), Is.EqualTo(48));
    }

    [Test]
    public void CompositeUnionsLockedChildrenAndFallsBackForCyclesOrMissingPayloads()
    {
        var skill = Skill("CompositeSkillPayloadDef");
        var composite = (Object)Get(skill, "payload");
        var step = Activator.CreateInstance(Runtime("PayloadStep"));
        step.GetType().GetMethod("SetPayload").Invoke(step, new[] { Make("HealAreaSkillPayloadDef") });
        composite.GetType().GetMethod("AddStep").Invoke(composite, new[] { step });
        Assert.That(Mask(skill), Is.EqualTo(56));
        step.GetType().GetMethod("SetPayload").Invoke(step, new[] { composite });
        Assert.That(Mask(skill), Is.EqualTo(63));
        step.GetType().GetMethod("SetPayload").Invoke(step, new object[] { null });
        Assert.That(Mask(skill), Is.EqualTo(63));
    }

    [Test]
    public void ReplacementCancelAndUndoRedoPreserveSkillIdentityAndValues()
    {
        var skill = SavedSkill();
        Set(skill, "skillId", "inspector.test");
        Set(skill, "baseDamage", 73f);
        string guid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(skill));
        Assert.That(Change(skill, false, "ProjectileSkillPayloadDef", true, out var error), Is.True, error);
        var original = (Object)Get(skill, "payload");
        string before = EditorJsonUtility.ToJson(skill);
        Assert.That(Change(skill, false, "HealAreaSkillPayloadDef", false, out error), Is.False);
        Assert.That(EditorJsonUtility.ToJson(skill), Is.EqualTo(before));
        Assert.That(Change(skill, false, "HealAreaSkillPayloadDef", true, out error), Is.True, error);
        Assert.That(Get(skill, "payload").GetType().Name, Is.EqualTo("HealAreaSkillPayloadDef"));
        Undo.PerformUndo();
        Assert.That(Get(skill, "payload"), Is.EqualTo(original));
        Undo.PerformRedo();
        Assert.That(Get(skill, "payload").GetType().Name, Is.EqualTo("HealAreaSkillPayloadDef"));
        Assert.That(Get(skill, "skillId"), Is.EqualTo("inspector.test"));
        Assert.That(Get(skill, "baseDamage"), Is.EqualTo(73f));
        Assert.That(AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(skill)), Is.EqualTo(guid));
    }

    [Test]
    public void ExternalPayloadReferenceBlocksDestruction()
    {
        var skill = SavedSkill();
        Assert.That(Change(skill, false, "ProjectileSkillPayloadDef", true, out _), Is.True);
        var other = Skill(null);
        Set(other, "payload", Get(skill, "payload"));
        AssetDatabase.CreateAsset(other, Folder + "/Other.asset");
        AssetDatabase.SaveAssetIfDirty(other);
        Assert.That(Change(skill, false, "HealAreaSkillPayloadDef", true, out var error), Is.False);
        Assert.That(error, Does.Contain("referenced elsewhere"));
        Assert.That(Get(skill, "payload"), Is.EqualTo(Get(other, "payload")));
    }

    [Test]
    public void ComboSwitchPreservesStoredStepsAndOtherFields()
    {
        var skill = SavedSkill();
        var child = Skill("HealAreaSkillPayloadDef");
        var list = (System.Collections.IList)Get(skill, "comboSteps");
        var step = Activator.CreateInstance(Runtime("SkillComboStep"), child, "stable-step", new Vector2(.2f, .8f), false);
        list.Add(step);
        Assert.That(Change(skill, false, "ProjectileSkillPayloadDef", true, out _), Is.True);
        Assert.That(Change(skill, true, null, true, out var error), Is.True, error);
        Assert.That(Get(skill, "payload"), Is.Null);
        Assert.That(Mask(skill), Is.Zero);
        Assert.That(Change(skill, false, null, true, out error), Is.True, error);
        Assert.That(((System.Collections.IList)Get(skill, "comboSteps")).Count, Is.EqualTo(1));
        Assert.That(Runtime("SkillComboStep").GetField("executionSkill").GetValue(list[0]), Is.EqualTo(child));
    }
    [Test]
    public void CreateMenuStartsWithoutExecution()
    {
        SavedSkill();
        var previous = Selection.activeObject;
        try
        {
            Selection.activeObject = AssetDatabase.LoadMainAssetAtPath(Folder);
            EditorType("SkillGemAssetMenu").GetMethod("CreateSkillGem", Flags).Invoke(null, null);
            var created = AssetDatabase.LoadMainAssetAtPath(Folder + "/NewSkill.asset");
            Assert.That(created, Is.Not.Null);
            Assert.That(Get(created, "payload"), Is.Null);
            Assert.That(Get(created, "comboEnabled"), Is.False);
        }
        finally { Selection.activeObject = previous; }
    }

    [Test]
    public void UnknownExecutionShowsAllStats()
    {
        var skill = Skill(null);
        var probe = ScriptableObject.CreateInstance(EditorType("SkillArchitectureProbePayload"));
        temporary.Add(probe);
        Set(skill, "payload", probe);
        Assert.That(Mask(skill), Is.EqualTo(63));
    }

    [Test]
    public void TimelineRequestRequiresExplicitTargetAndPreservesEntry()
    {
        var skill = SavedSkill();
        var actor = new GameObject("Inspector Timeline Test");
        temporary.Add(actor);
        actor.AddComponent<Animator>();
        var component = actor.AddComponent(Runtime("SetAnimationVfxData"));
        var window = ScriptableObject.CreateInstance(EditorType("SkillAnimationVfxEditorWindow"));
        temporary.Add(window);
        Set(window, "authoringTarget", null);
        Set(window, "inspectorRequestedSkill", skill);
        Set(window, "inspectorRequestedEntry", "main");
        var method = window.GetType().GetMethod("TryBindInspectorRequest", Flags);
        Assert.That(method.Invoke(window, new object[] { null, null }), Is.False);
        Assert.That(method.Invoke(window, new object[] { component, new Func<bool>(() => false) }), Is.False);
        Assert.That(Get(window, "inspectorRequestedSkill"), Is.EqualTo(skill));
        Assert.That(Get(window, "authoringTarget"), Is.Null);
        Assert.That(method.Invoke(window, new object[] { component, new Func<bool>(() => true) }), Is.True);
        Assert.That(component.GetType().GetProperty("TimelineSourceAsset").GetValue(component), Is.EqualTo(skill));
        Assert.That(component.GetType().GetProperty("TimelineEntryId").GetValue(component), Is.EqualTo("main"));
    }

    [Test]
    public void ReplacementRestoresCompositeChildrenThroughUndoRedoAndReload()
    {
        var skill = SavedSkill();
        Assert.That(Change(skill, false, "CompositeSkillPayloadDef", true, out _), Is.True);
        var composite = (Object)Get(skill, "payload");
        var child = Make("HealAreaSkillPayloadDef");
        AssetDatabase.AddObjectToAsset(child, skill);
        var step = Activator.CreateInstance(Runtime("PayloadStep"));
        step.GetType().GetMethod("SetPayload").Invoke(step, new object[] { child });
        composite.GetType().GetMethod("AddStep").Invoke(composite, new[] { step });
        EditorUtility.SetDirty(composite);
        AssetDatabase.SaveAssetIfDirty(skill);
        AssetDatabase.TryGetGUIDAndLocalFileIdentifier(child, out string guid, out long childId);
        Assert.That(Change(skill, false, "HealAreaSkillPayloadDef", true, out var error), Is.True, error);
        Assert.That(child == null, Is.True);
        Undo.PerformUndo();
        Assert.That(Get(skill, "payload"), Is.EqualTo(composite));
        var restoredComposite = (Object)Get(skill, "payload");
        var restoredSteps = (System.Collections.IList)restoredComposite.GetType().GetProperty("Steps").GetValue(restoredComposite);
        var restoredChild = (Object)restoredSteps[0].GetType().GetProperty("Payload").GetValue(restoredSteps[0]);
        Assert.That(restoredChild != null, Is.True, "The restored graph must bind its child.");
        AssetDatabase.TryGetGUIDAndLocalFileIdentifier(restoredChild, out string restoredGuid, out long restoredId);
        Assert.That(restoredGuid, Is.EqualTo(guid));
        Assert.That(restoredId, Is.EqualTo(childId));
        Undo.PerformRedo();
        Assert.That(Get(skill, "payload").GetType().Name, Is.EqualTo("HealAreaSkillPayloadDef"));
        AssetDatabase.SaveAssetIfDirty(skill);
        AssetDatabase.ImportAsset(Folder + "/Skill.asset", ImportAssetOptions.ForceUpdate);
        var reloaded = AssetDatabase.LoadMainAssetAtPath(Folder + "/Skill.asset");
        Assert.That(Get(reloaded, "payload").GetType().Name, Is.EqualTo("HealAreaSkillPayloadDef"));
    }

    [UnityEngine.TestTools.UnityTest]
    public System.Collections.IEnumerator InspectorRepaintAndShowAllDoNotMutateAssets()
    {
        foreach (var type in new[] { "ProjectileSkillPayloadDef", "HealAreaSkillPayloadDef", "PrefabHitboxSkillPayloadDef", "CompositeSkillPayloadDef", "SummonSkillPayloadDef", null })
        {
            var skill = SavedSkill();
            Assert.That(Change(skill, type == null, type, true, out var error), Is.True, error);
            if (type == "PrefabHitboxSkillPayloadDef")
            {
                var source = AssetDatabase.LoadMainAssetAtPath("Assets/Data/Skills/Aires/Aires_Parry.asset");
                Assert.That(source, Is.Not.Null);
                var payload = (Object)Get(skill, "payload");
                EditorJsonUtility.FromJsonOverwrite(EditorJsonUtility.ToJson((Object)Get(source, "payload")), payload);
                // Preserve the Everything-mask regression case alongside real step/layout data.
                using var data = new SerializedObject(payload);
                data.FindProperty("targetMask").intValue = -1;
                data.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(payload);
            }
            AssetDatabase.SaveAssetIfDirty(skill);
            string before = EditorJsonUtility.ToJson(skill);
            string disk = System.IO.File.ReadAllText(AssetDatabase.GetAssetPath(skill));
            var owned = AssetDatabase.LoadAllAssetsAtPath(AssetDatabase.GetAssetPath(skill));
            var ownedJson = Array.ConvertAll(owned, obj => EditorJsonUtility.ToJson(obj));
            var host = ScriptableObject.CreateInstance<SkillInspectorTestWindow>();
            temporary.Add(host);
            host.Inspector = UnityEditor.Editor.CreateEditor(skill);
            host.position = new Rect(100, 100, 640, 900);
            host.Show();
            for (int i = 0; i < 10; i++) { host.Repaint(); yield return null; }
            Assert.That(host.Repaints, Is.GreaterThan(0));
            Assert.That(float.IsFinite(host.LastInspectorRect.yMax), Is.True, type + " layout");
            if (type == "PrefabHitboxSkillPayloadDef")
            {
                var tree = host.Inspector.GetType().GetField("payloadTree", Flags).GetValue(host.Inspector);
                var data = (SerializedObject)tree.GetType().GetProperty("UnitySerializedObject").GetValue(tree);
                var steps = data.FindProperty("steps");
                steps.isExpanded = true;
                steps.GetArrayElementAtIndex(0).isExpanded = true;
                for (int i = 0; i < 10; i++) { host.Repaint(); yield return null; }
                Assert.That(float.IsFinite(host.LastInspectorRect.yMax), Is.True, "Expanded hitbox step layout");
            }
            host.Inspector.GetType().GetField("showAll", Flags).SetValue(host.Inspector, true);
            for (int i = 0; i < 10; i++) { host.Repaint(); yield return null; }
            Assert.That(float.IsFinite(host.LastInspectorRect.yMax), Is.True, type + " Show All layout");
            foreach (string foldout in new[] { "identity", "gameplay", "animation", "advanced" })
                host.Inspector.GetType().GetField(foldout, Flags).SetValue(host.Inspector, false);
            host.Inspector.GetType().GetField("showAll", Flags).SetValue(host.Inspector, false);
            for (int i = 0; i < 10; i++) { host.Repaint(); yield return null; }
            host.Close();
            Assert.That(EditorJsonUtility.ToJson(skill), Is.EqualTo(before), type);
            Assert.That(EditorUtility.IsDirty(skill), Is.False, type);
            Assert.That(System.IO.File.ReadAllText(AssetDatabase.GetAssetPath(skill)), Is.EqualTo(disk), type);
            for (int i = 0; i < owned.Length; i++)
            {
                Assert.That(EditorJsonUtility.ToJson(owned[i]), Is.EqualTo(ownedJson[i]), owned[i].name);
                Assert.That(EditorUtility.IsDirty(owned[i]), Is.False, owned[i].name);
            }
            AssetDatabase.DeleteAsset(Folder + "/Skill.asset");
        }
    }

}
