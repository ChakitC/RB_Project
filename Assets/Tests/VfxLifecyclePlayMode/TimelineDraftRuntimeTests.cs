using System;
using System.Collections;
using UnityEngine.TestTools;

public sealed class TimelineDraftRuntimeTests
{
    public sealed class PrepareAction05 : IPrebuildSetup
    {
        public void Setup()
        {
            var type = Type.GetType("AnimationTimelineAuthoringTests, Assembly-CSharp-Editor", true);
            var fixture = Activator.CreateInstance(type);
            type.GetMethod("Setup").Invoke(fixture, null);
            try { type.GetMethod("PrepareSelectionDetailsRuntime").Invoke(fixture, null); }
            finally { type.GetMethod("Cleanup").Invoke(fixture, null); }
        }
    }

    [UnityTest, PrebuildSetup(typeof(PrepareAction05))]
    public IEnumerator RuntimeSelectionDetailsAction05()
    {
        var type = Type.GetType("AnimationTimelineAuthoringTests, Assembly-CSharp-Editor", true);
        var fixture = Activator.CreateInstance(type);
        type.GetMethod("Setup").Invoke(fixture, null);
        try { yield return (IEnumerator)type.GetMethod(nameof(RuntimeSelectionDetailsAction05)).Invoke(fixture, null); }
        finally { type.GetMethod("Cleanup").Invoke(fixture, null); }
    }

    [UnityTest]
    public IEnumerator AiresPartyCommandKeepsAuthoredJumpHeight()
    {
        var type = Type.GetType("AnimationTimelineAuthoringTests, Assembly-CSharp-Editor", true);
        var fixture = Activator.CreateInstance(type);
        type.GetMethod("Setup").Invoke(fixture, null);
        try { yield return (IEnumerator)type.GetMethod("RuntimeAiresPartyCommandJump").Invoke(fixture, null); }
        finally { type.GetMethod("Cleanup").Invoke(fixture, null); }
    }

    [UnityTest]
    public IEnumerator SavedDraftRunsThroughRuntimeBinderAndPresenter()
    {
        var type = Type.GetType("AnimationTimelineAuthoringTests, Assembly-CSharp-Editor", true);
        var fixture = Activator.CreateInstance(type);
        type.GetMethod("Setup").Invoke(fixture, null);
        try { yield return (IEnumerator)type.GetMethod("RuntimeSavedDraftEffects").Invoke(fixture, null); }
        finally { type.GetMethod("Cleanup").Invoke(fixture, null); }
    }
}
