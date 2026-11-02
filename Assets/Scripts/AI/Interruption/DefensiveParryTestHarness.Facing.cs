using System.Globalization;
using UnityEngine;
using UnityEngine.AI;

public sealed partial class DefensiveParryTestHarness
{
    [Tooltip("Track the cast's target while the test room has paused automatic AI.")]
    public bool followTargetDuringSkill;
    [Min(0f)] public float turnSpeed = 720f;
    string turnSpeedInput;
    CharacteContext facingActor;
    CharacterSkillManager facingManager;
    SkillTargetHandle facingTarget;
    int facingLife, facingRequest;
    CharacterMovementMotor facingMotor;
    NavMeshAgent facingAgent;
    int facingRotationToken;

    void BindTestFacing(CharacteContext actor)
    {
        UnbindTestFacing();
        facingActor = actor;
        facingLife = actor != null ? actor.LifeGeneration : 0;
        facingManager = actor != null ? actor.SkillManager : null;
        if (facingManager == null) return;
        facingManager.CastStarted += OnFacingCastStarted;
        facingManager.CastCancelled += OnFacingCastCancelled;
    }

    void OnFacingCastStarted(ActiveSkillCastInfo cast)
    {
        ClearTestFacingCast();
        if (facingActor == null || facingActor.LifeGeneration != facingLife) return;
        facingRequest = cast.RequestId;
        facingTarget = cast.PrimaryTarget;
    }

    void OnFacingCastCancelled(ActiveSkillCastInfo cast, SkillCastCancelReason reason)
    {
        if (cast.RequestId == facingRequest) ClearTestFacingCast();
    }

    void TickTestFacing()
    {
        if (facingRequest == 0) return;
        // The manager's pending cast ends at release; track the animation request
        // until completion so all strikes of a multi-hit skill can keep facing.
        if (resetting || facingActor == null || !facingActor.isActiveAndEnabled ||
            facingActor.LifeGeneration != facingLife || facingActor.SkillManager != facingManager ||
            facingActor.AnimDriver == null || !facingActor.AnimDriver.TryGetSkillAnimationPhase(facingRequest, out _, out _) ||
            facingTarget == null || !facingTarget.TryResolveAliveTarget(out var target, out _))
        { ClearTestFacingCast(); return; }
        // Rush travel and Parry approach already own Rotate control blocks.
        // Live AI owns facing when the test's automatic-combat pause is disabled.
        if (!followTargetDuringSkill || !pauseAutomaticCombat || !AITargetFacing.CanRotate(facingActor) ||
            !float.IsFinite(turnSpeed) || turnSpeed <= 0f)
        { ReleaseTestFacingRotation(); return; }
        var motor = facingActor.EnsureMovementMotor();
        var agent = facingActor.NavigationAgent;
        if (facingMotor != motor || facingAgent != agent) ReleaseTestFacingRotation();
        facingMotor = motor; facingAgent = agent;
        if (facingRotationToken == 0 && motor != null && agent != null)
            facingRotationToken = motor.AcquireAgentSuspension(agent, false, true);
        AITargetFacing.TryRotate(facingActor, facingActor.transform, target.position, turnSpeed, true, out _);
    }

    void ReleaseTestFacingRotation()
    {
        if (facingRotationToken != 0 && facingMotor != null && facingActor != null && facingActor.LifeGeneration == facingLife)
            facingMotor.ReleaseAgentSuspension(facingRotationToken);
        facingRotationToken = 0; facingMotor = null; facingAgent = null;
    }

    void ClearTestFacingCast()
    {
        ReleaseTestFacingRotation();
        facingRequest = 0; facingTarget = null;
    }

    void UnbindTestFacing()
    {
        ClearTestFacingCast();
        if (facingManager != null)
        {
            facingManager.CastStarted -= OnFacingCastStarted;
            facingManager.CastCancelled -= OnFacingCastCancelled;
        }
        facingManager = null; facingActor = null; facingLife = 0;
    }

    public void DrawTestFacingControls()
    {
        followTargetDuringSkill = GUILayout.Toggle(followTargetDuringSkill, "Follow Target During Skill");
        GUILayout.BeginHorizontal();
        GUILayout.Label("Turn Speed (deg/s)", GUILayout.Width(155));
        const string fieldName = "TestSkillTurnSpeed";
        if (turnSpeedInput == null || GUI.GetNameOfFocusedControl() != fieldName)
            turnSpeedInput = turnSpeed.ToString("0.##", CultureInfo.InvariantCulture);
        GUI.SetNextControlName(fieldName);
        turnSpeedInput = GUILayout.TextField(turnSpeedInput);
        if (float.TryParse(turnSpeedInput, NumberStyles.Float, CultureInfo.InvariantCulture, out float value) &&
            float.IsFinite(value) && value >= 0f) turnSpeed = value;
        GUILayout.EndHorizontal();
        if (!pauseAutomaticCombat) GUILayout.Label("Enemy AI controls facing while automatic combat is enabled.");
    }
}
