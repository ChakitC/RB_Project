using System;
using Opsive.GraphDesigner.Runtime.Variables;
using UnityEngine;

/// <summary>One formation handoff per graph instance and actor lifetime.</summary>
[Serializable]
public sealed class FormationFollowState
{
    [NonSerialized] public AITargetHandle Owner;
    [NonSerialized] public bool WarpRequested;
    [NonSerialized] public string WarpReason;
    [NonSerialized] public string LastFailure;
    [NonSerialized] public float InvalidPathElapsed;
    [NonSerialized] public float RetryRemaining;
    [NonSerialized] int lastTickFrame = -1;

    public static FormationFollowState Resolve(SharedVariable<FormationFollowState> variable, CharacteContext ctx)
    {
        if (variable == null || ctx == null) return null;
        var owner = new AITargetHandle(ctx);
        if (variable.Value == null || variable.Value.Owner != owner)
            variable.Value = new FormationFollowState { Owner = owner };
        return variable.Value;
    }

    internal float Tick(CharacteContext ctx)
    {
        if (lastTickFrame == Time.frameCount) return 0f;
        lastTickFrame = Time.frameCount;
        float dt = GlobalTimeScaleManager.IsCurrentlyPaused ? 0f :
            ctx != null && ctx.UsesWorldSlow && TimeSlowManager.Instance != null
                ? TimeSlowManager.Instance.WorldDeltaTime : Time.deltaTime;
        RetryRemaining = Mathf.Max(0f, RetryRemaining - dt);
        return dt;
    }

    internal void Request(string reason)
    {
        WarpRequested = true;
        WarpReason = reason;
    }

    internal void Complete(bool success)
    {
        WarpRequested = false;
        WarpReason = null;
        InvalidPathElapsed = 0f;
        RetryRemaining = success ? 0f : .5f;
    }
}
