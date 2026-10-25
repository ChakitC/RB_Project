using System;
using System.Collections;
using UnityEngine.TestTools;

public sealed class TimelineDraftRuntimeTests
{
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
