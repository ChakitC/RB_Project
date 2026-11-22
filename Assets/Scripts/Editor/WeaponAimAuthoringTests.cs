using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed class WeaponAimAuthoringTests
{
    [TestCase("Roma", true)]
    [TestCase("Aires", false)]
    [TestCase("Feno", false)]
    public void CharacterOwnsRigAndWeaponMounts(string name, bool dual)
    {
        var stats = AssetDatabase.LoadAssetAtPath<CharacterStats>(
            $"Assets/Scripts/CharacterStats/Asosiation/ChaDef.{name}.asset");
        var model = stats.CharacterPrefab;
        foreach (var node in model.GetComponentsInChildren<Transform>(true))
            Assert.That(GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(node.gameObject), Is.Zero);
        var map = model.GetComponentInChildren<Animator>(true).GetComponent<ThirdPersonAimBoneMap>();
        Assert.That(stats.animProfile.useWeaponAimIK && map.rightMount.IsChildOf(map.transform));
        Assert.That(map.primaryChain.Length, Is.GreaterThanOrEqualTo(2));
        Assert.That(map.leftMount != null, Is.EqualTo(dual));
        foreach (var entry in stats.animProfile.firingRecoil)
        {
            Assert.That(entry.right.Length, Is.GreaterThan(1));
            Assert.That(Quaternion.Angle(entry.right[0], Quaternion.identity), Is.LessThan(.1f));
            if (dual) Assert.That(entry.left.Length, Is.EqualTo(entry.right.Length));
        }
        Assert.That(stats.animProfile.firingRecoil.Length, Is.GreaterThan(0));
    }

    [Test]
    public void RomaSlideReloadPreservesSampledSpineAndHands()
    {
        var stats = AssetDatabase.LoadAssetAtPath<CharacterStats>(
            "Assets/Scripts/CharacterStats/Asosiation/ChaDef.Roma.asset");
        var p = stats.animProfile;
        Assert.That(p.slidingReload.length, Is.EqualTo(p.reload.Clip.length).Within(.001f));
        var model = Object.Instantiate(stats.CharacterPrefab);
        try
        {
            var map = model.GetComponentInChildren<ThirdPersonAimBoneMap>();
            // Captured from the production slide/reload calibration before migration.
            var correction = Quaternion.Euler(77.890686f, 0f, -4.217163f);
            for (int i = 0; i <= 60; i++)
            {
                float t = p.reload.Clip.length * i / 60f;
                p.reload.Clip.SampleAnimation(model, t);
                map.Spine.localRotation *= correction;
                var spine = map.Spine.localRotation;
                var r = map.rightMount.position;
                var l = map.leftMount.position;
                p.slidingReload.SampleAnimation(model, t);
                Assert.That(Quaternion.Angle(spine, map.Spine.localRotation), Is.LessThan(.2f));
                Assert.That(Vector3.Distance(map.rightMount.position, r), Is.LessThan(.003f));
                Assert.That(Vector3.Distance(map.leftMount.position, l), Is.LessThan(.003f));
            }
        }
        finally { Object.DestroyImmediate(model); }
    }
}
