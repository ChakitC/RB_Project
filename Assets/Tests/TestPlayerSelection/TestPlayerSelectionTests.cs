using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

public sealed class TestPlayerSelectionTests
{
    static Type Harness => Type.GetType("DefensiveParryTestHarness, Assembly-CSharp", true);
    static Type Builder => Type.GetType("DefensiveParryTestSceneBuilder, Assembly-CSharp-Editor", true);
    static Array Choices() => (Array)Builder.GetMethod("CollectPlayerChoices").Invoke(null, new object[] { null });

    [Test]
    public void CatalogContainsPlayableAiresFenoRomaOnce()
    {
        var choices = Choices().Cast<UnityEngine.Object>().ToArray();
        foreach (string name in new[] { "ChaDef.Aires", "ChaDef.Feno", "ChaDef.Roma" })
            Assert.That(choices.Count(choice => choice.name == name), Is.EqualTo(1));
        Assert.That(choices.All(choice => (bool)Harness.GetMethod("IsTestPlayer").Invoke(null, new object[] { choice })), Is.True);
        var merged = (Array)Builder.GetMethod("CollectPlayerChoices").Invoke(null, new object[] { Choices() });
        Assert.That(merged.Length, Is.EqualTo(choices.Length));
    }

    [Test]
    public void SelectionRejectsInvalidIndicesAndCanRestoreSceneDefault()
    {
        var host = new GameObject("Player picker test"); host.SetActive(false);
        try
        {
            var harness = host.AddComponent(Harness);
            var choices = Choices(); Harness.GetField("testPlayers").SetValue(harness, choices);
            var select = Harness.GetMethod("SelectPlayer"); var selected = Harness.GetProperty("SelectedPlayerDefinition");
            Assert.That(select.Invoke(harness, new object[] { 0 }), Is.True);
            Assert.That(selected.GetValue(harness), Is.SameAs(choices.GetValue(0)));
            Assert.That(select.Invoke(harness, new object[] { -2 }), Is.False);
            Assert.That(select.Invoke(harness, new object[] { choices.Length }), Is.False);
            Assert.That(selected.GetValue(harness), Is.SameAs(choices.GetValue(0)));
            Assert.That(select.Invoke(harness, new object[] { -1 }), Is.True);
            Assert.That(selected.GetValue(harness), Is.Null);
        }
        finally { UnityEngine.Object.DestroyImmediate(host); }
    }

    [Test]
    public void MissingModelCannotBecomeSelectedPlayer()
    {
        var host = new GameObject("Invalid player picker test"); host.SetActive(false);
        var definitionType = Type.GetType("CharacterStats, Assembly-CSharp", true);
        var invalid = ScriptableObject.CreateInstance(definitionType);
        try
        {
            var harness = host.AddComponent(Harness); var choices = Array.CreateInstance(definitionType, 1);
            choices.SetValue(invalid, 0); Harness.GetField("testPlayers").SetValue(harness, choices);
            Assert.That(Harness.GetMethod("SelectPlayer").Invoke(harness, new object[] { 0 }), Is.False);
            Assert.That(Harness.GetProperty("SelectedPlayerDefinition").GetValue(harness), Is.Null);
        }
        finally { UnityEngine.Object.DestroyImmediate(host); UnityEngine.Object.DestroyImmediate(invalid); }
    }
}
