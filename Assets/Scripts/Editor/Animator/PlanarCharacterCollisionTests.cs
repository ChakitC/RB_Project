using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

public sealed class PlanarCharacterCollisionTests
{
    const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    readonly List<GameObject> objects = new();
    readonly Vector3 origin = new(3100, 800, 3100);

    GameObject Create(string name, Vector3 offset)
    {
        var result = new GameObject(name);
        result.transform.position = origin + offset;
        objects.Add(result);
        return result;
    }

    EnemyContext Actor(Vector3 offset, bool controller, bool nested = false)
    {
        var root = Create("Planar actor", offset);
        var ctx = root.AddComponent<EnemyContext>();
        var bodyObject = nested ? Create("Nested body", offset) : root;
        if (nested) bodyObject.transform.SetParent(root.transform, true);
        bodyObject.layer = LayerMask.NameToLayer("Enemy");
        Collider body;
        if (controller)
        {
            var cc = bodyObject.AddComponent<CharacterController>();
            cc.center = Vector3.up; cc.height = 2; cc.radius = .4f;
            cc.skinWidth = .02f; cc.minMoveDistance = 0;
            ctx.cc = cc; body = cc;
        }
        else
        {
            var capsule = bodyObject.AddComponent<CapsuleCollider>();
            capsule.center = Vector3.up; capsule.height = 2; capsule.radius = .4f;
            body = capsule;
        }
        ctx.ColliderRefs = root.AddComponent<CharacterColliderRefs>();
        ctx.ColliderRefs.CharacterPositionCollider = body;
        ctx.EnsureMovementMotor();
        typeof(CharacterMovementMotor).GetField("planarCharacterCollision", Hidden).SetValue(ctx.MovementMotor, true);
        Physics.SyncTransforms();
        return ctx;
    }

    void Wall(float z)
    {
        var box = Create("World wall", new Vector3(0, 1, z)).AddComponent<BoxCollider>();
        box.size = new Vector3(10, 4, .1f);
        Physics.SyncTransforms();
    }

    [TearDown] public void Cleanup()
    {
        for (int i = objects.Count - 1; i >= 0; i--) if (objects[i]) Object.DestroyImmediate(objects[i]);
        objects.Clear();
        Physics.SyncTransforms();
    }

    [TestCase(false)] [TestCase(true)]
    public void CharacterBlocksWithoutAddingHeight(bool controller)
    {
        var source = Actor(Vector3.zero, controller);
        var target = Actor(Vector3.forward * 2, true);
        Vector3 actual = source.MovementMotor.Move(Vector3.forward * 5, CharacterMovementSettings.Default);
        Assert.That(actual.z, Is.InRange(1.1f, 1.3f));
        Assert.That(actual.y, Is.EqualTo(0).Within(.001f));
        Assert.That(target.transform.position, Is.EqualTo(origin + Vector3.forward * 2));
    }

    [TestCase(false, false)] [TestCase(false, true)]
    [TestCase(true, false)] [TestCase(true, true)]
    public void PushUsesActualRecipientTravelAndStopsAtWall(bool nested, bool wall)
    {
        var source = Actor(Vector3.zero, false);
        var target = Actor(Vector3.forward * 2, true, nested);
        if (wall) Wall(4);
        var settings = CharacterMovementSettings.Default;
        settings.PushCharacters = true;
        Vector3 actual = source.MovementMotor.Move(Vector3.forward * 5, settings);
        Assert.That(actual.z, wall ? Is.InRange(2.6f, 2.9f) : Is.EqualTo(5).Within(.01f));
        Assert.That(target.transform.position.z - source.transform.position.z, Is.GreaterThanOrEqualTo(.79f));
        Assert.That(source.transform.position.y, Is.EqualTo(origin.y).Within(.001f));
        Assert.That(target.transform.position.y, Is.EqualTo(origin.y).Within(.001f));
        if (wall) Assert.That(target.transform.position.z - origin.z, Is.LessThan(3.7f));
        if (nested) Assert.That(target.cc.transform.localPosition, Is.EqualTo(Vector3.zero));
    }

    [Test] public void WallBeforeTargetDoesNotPushThroughWall()
    {
        var source = Actor(Vector3.zero, true);
        var target = Actor(Vector3.forward * 3, true);
        Wall(1.5f);
        var settings = CharacterMovementSettings.Default; settings.PushCharacters = true;
        source.MovementMotor.Move(Vector3.forward * 5, settings);
        Assert.That(source.transform.position.z - origin.z, Is.LessThan(1.2f));
        Assert.That(target.transform.position.z - origin.z, Is.EqualTo(3).Within(.001f));
    }

    [Test] public void BodiesAtDifferentHeightsDoNotBlockEachOther()
    {
        var source = Actor(Vector3.zero, true);
        Actor(new Vector3(0, 3, 2), false);
        var actual = source.MovementMotor.Move(Vector3.forward * 5, CharacterMovementSettings.Default);
        Assert.That(actual.z, Is.EqualTo(5).Within(.001f));
    }

    [Test] public void PushMaskCanKeepOtherCharactersImmovable()
    {
        var source = Actor(Vector3.zero, false);
        var target = Actor(Vector3.forward * 2, true);
        var settings = CharacterMovementSettings.Default;
        settings.PushCharacters = true;
        settings.CharacterPushLayers = LayerMask.GetMask("Player");
        var actual = source.MovementMotor.Move(Vector3.forward * 5, settings);
        Assert.That(actual.z, Is.InRange(1.1f, 1.3f));
        Assert.That(target.transform.position.z - origin.z, Is.EqualTo(2).Within(.001f));
    }

    [Test] public void StartingOverlapSeparatesOnlyOnXZ()
    {
        var source = Actor(Vector3.zero, true);
        Actor(new Vector3(.3f, .5f, 0), false);
        source.MovementMotor.SeparateCharacters(LayerMask.GetMask("Enemy"));
        Assert.That(source.transform.position.x - origin.x, Is.LessThan(-.45f));
        Assert.That(source.transform.position.y, Is.EqualTo(origin.y).Within(.001f));
    }

    [Test] public void AuthoredVerticalMotionIsPreserved()
    {
        var source = Actor(Vector3.zero, true);
        var delta = new Vector3(1, .6f, 1);
        Assert.That(Vector3.Distance(source.MovementMotor.Move(delta, CharacterMovementSettings.Default), delta), Is.LessThan(.001f));
    }

    [Test] public void RootBodyBindingDisablesOnlyAnimatedBody()
    {
        var actor = Actor(Vector3.zero, false);
        Collider stable = actor.ColliderRefs.CharacterPositionCollider;
        var model = Create("Animated model", Vector3.zero);
        model.transform.SetParent(actor.transform, true);
        var animated = model.AddComponent<CapsuleCollider>();
        var hit = model.AddComponent<BoxCollider>(); hit.isTrigger = true;
        var refs = model.AddComponent<CharacterColliderRefs>(); refs.CharacterPositionCollider = animated;
        typeof(CharacterMovementMotor).GetField("authoredBody", Hidden).SetValue(actor.MovementMotor, stable);
        actor.MovementMotor.BindModelColliders(refs);
        Vector3 before = stable.transform.position;
        model.transform.localPosition = Vector3.up * 3;
        model.transform.localRotation = Quaternion.Euler(70, 20, 10);
        Assert.That(refs.CharacterPositionCollider, Is.SameAs(stable));
        Assert.That(stable.transform.position, Is.EqualTo(before));
        Assert.That(animated.enabled, Is.False);
        Assert.That(hit.enabled, Is.True);
    }

    [Test] public void ApproachQueryTracksLiveBodiesWithoutMovingActors()
    {
        var source = Actor(Vector3.zero, true, true);
        var target = Actor(Vector3.forward * 2, true);
        // Custom approach also uses the body query for native CC companions.
        typeof(CharacterMovementMotor).GetField("planarCharacterCollision", Hidden).SetValue(source.MovementMotor, false);
        var start = source.transform.position; var targetStart = target.transform.position;
        Assert.IsFalse(source.MovementMotor.CanTranslateWithoutCharacterContact(Vector3.forward * 4, ~0, .02f, out var blocker));
        Assert.AreSame(target.cc, blocker);
        Assert.AreEqual(start, source.transform.position); Assert.AreEqual(targetStart, target.transform.position);
        target.transform.position += Vector3.right * 3; // No caller-side Physics.SyncTransforms.
        Assert.IsTrue(source.MovementMotor.CanTranslateWithoutCharacterContact(Vector3.forward * 4, ~0, .02f, out _));
        target.transform.position = targetStart;
        Assert.IsFalse(source.MovementMotor.CanTranslateWithoutCharacterContact(Vector3.forward * 4, ~0, .02f, out _));
        source.cc.excludeLayers = LayerMask.GetMask("Enemy");
        Assert.IsTrue(source.MovementMotor.CanTranslateWithoutCharacterContact(Vector3.forward * 4, ~0, .02f, out _));
    }
}
