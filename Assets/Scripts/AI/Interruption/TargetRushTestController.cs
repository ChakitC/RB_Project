using UnityEngine;
using UnityEngine.InputSystem;

// TestSkill scene controls only. Casting, movement, animation and damage stay gameplay-owned.
[RequireComponent(typeof(DefensiveParryTestHarness))]
public sealed class TargetRushTestController : MonoBehaviour
{
    public SkillDefinition followSkill;
    public SkillDefinition lockedSkill;
    public GameObject obstruction;
    public bool showRushPanel = true;
    public bool lockedPosition;
    public bool dodgeDuringLoop;
    public bool wallDuringLoop;
    public string Status { get; private set; } = "Ready — C casts, R resets";
    public string PhaseHistory { get; private set; } = "";
    public int ReleasedCount { get; private set; }
    public int CommittedCount { get; private set; }
    public float Damage { get; private set; }
    public SkillAnimationPhase? Phase { get; private set; }
    public int RequestId { get; private set; }
    public bool Running => caster != null && caster.AnimDriver != null &&
        caster.AnimDriver.TryGetSkillAnimationPhase(RequestId, out _, out _);
    DefensiveParryTestHarness harness;
    EnemyContext caster;
    PlayerContext target;
    CharacterSkillManager manager;
    HealthSystem health;
    bool watching, dodged, wallPlaced;
    float loopElapsed, dodgeRemaining;
    Vector2 scroll;

    void Awake() => harness = GetComponent<DefensiveParryTestHarness>();

    public void StartRush()
    {
        if (!Application.isPlaying || harness.IsResetting || Running) return;
        Unsubscribe();
        caster = harness.Rector;
        target = harness.Player;
        var skill = lockedPosition ? lockedSkill : followSkill;
        if (caster == null || target == null || skill == null || caster.SkillManager == null)
        { Status = "Wait for Rector and Player; assign both Rush skills."; return; }
        harness.autoParry = false;
        manager = caster.SkillManager;
        health = target.HealthSystem;
        manager.CastReleased += OnReleased;
        manager.CastCommitted += OnCommitted;
        manager.CastCancelled += OnCancelled;
        if (health != null) health.DamageTaken += OnDamage;
        ReleasedCount = CommittedCount = 0; Damage = 0;
        PhaseHistory = ""; Phase = null;
        dodged = wallPlaced = false; loopElapsed = dodgeRemaining = 0;
        // Only the spawned enemy's runtime loadout is changed, never its CharacterStats asset.
        manager.AssignSkillToSlot(0, skill);
        var result = manager.TryStartCastSlot(0, SkillTargetHandle.For(target));
        RequestId = result.RequestId;
        watching = result.Started;
        Status = result.Started ? "Running: " + skill.displayName : "Rejected — check distance, wall, target or cooldown; R resets.";
        RecordPhase();
    }

    void Update()
    {
        if (!showRushPanel) return;
        var keyboard = Keyboard.current;
        if (keyboard != null)
        {
            if (keyboard.dKey.wasPressedThisFrame && harness.TestControlsOpen) Dodge();
            if (keyboard.xKey.wasPressedThisFrame) CancelRush();
            if (keyboard.bKey.wasPressedThisFrame) ToggleWall();
        }
        if (harness.IsResetting || caster != harness.Rector || target != harness.Player) return;
        RecordPhase();
        if (Phase == SkillAnimationPhase.Loop)
        {
            loopElapsed += Time.deltaTime;
            if (loopElapsed >= .12f && dodgeDuringLoop && !dodged) { dodged = true; Dodge(); }
            if (loopElapsed >= .12f && wallDuringLoop && !wallPlaced) { wallPlaced = true; SetWall(true); }
        }
        if (dodgeRemaining > 0f && target != null && target.cc != null && target.cc.enabled)
        {
            float step = Mathf.Min(dodgeRemaining, 18f * Time.deltaTime);
            target.cc.Move(Vector3.right * step);
            dodgeRemaining -= step;
        }
        if (watching && !Running)
        {
            watching = false;
            if (!Status.StartsWith("Cancelled")) Status = $"Finished — payload {ReleasedCount}, commit {CommittedCount}, damage {Damage:0.##}";
        }
    }

    void RecordPhase()
    {
        SkillAnimationPhase? next = null;
        if (caster != null && caster.AnimDriver != null &&
            caster.AnimDriver.TryGetSkillAnimationPhase(RequestId, out var activePhase, out _))
            next = activePhase;
        if (next == Phase) return;
        Phase = next;
        if (next.HasValue) PhaseHistory += (PhaseHistory.Length == 0 ? "" : " > ") + next;
    }

    void OnReleased(ActiveSkillCastInfo cast) { if (cast.RequestId == RequestId) ReleasedCount++; }
    void OnCommitted(ActiveSkillCastInfo cast) { if (cast.RequestId == RequestId) CommittedCount++; }
    void OnCancelled(ActiveSkillCastInfo cast, SkillCastCancelReason reason)
    { if (cast.RequestId == RequestId) Status = "Cancelled: " + reason; }
    void OnDamage(float amount, GameObject source) => Damage += amount;

    public void Dodge()
    {
        if (!harness.IsResetting && harness.Player != null)
        { target = harness.Player; dodgeRemaining = 5f; }
    }

    public void CancelRush()
    {
        if (Running)
        {
            Status = "Cancelled: test control";
            caster.AnimDriver.InterruptActivePlaybackForExternalControlLoss();
        }
        dodgeRemaining = 0;
    }

    public void ResetTrial()
    {
        CancelRush(); Unsubscribe();
        watching = false; Phase = null; RequestId = 0;
        PhaseHistory = ""; ReleasedCount = CommittedCount = 0; Damage = 0;
        SetWall(false);
        Status = "Ready — C casts, R resets";
    }

    public void ToggleWall() => SetWall(obstruction != null && !obstruction.activeSelf);
    void SetWall(bool active)
    {
        if (obstruction == null) return;
        if (active && harness.Rector != null && harness.Player != null)
        {
            var direction = harness.Player.transform.position - harness.Rector.transform.position;
            direction.y = 0;
            obstruction.transform.position = harness.Rector.transform.position + direction * .5f + Vector3.up * 1.5f;
            if (direction.sqrMagnitude > .001f) obstruction.transform.rotation = Quaternion.LookRotation(direction);
        }
        obstruction.SetActive(active);
        Physics.SyncTransforms();
    }

    void Unsubscribe()
    {
        if (manager != null)
        {
            manager.CastReleased -= OnReleased;
            manager.CastCommitted -= OnCommitted;
            manager.CastCancelled -= OnCancelled;
        }
        if (health != null) health.DamageTaken -= OnDamage;
        manager = null; health = null;
    }
    void OnDisable() => ResetTrial();

    public void DrawPanel()
    {
        var previousMatrix = GUI.matrix;
        float scale = Mathf.Clamp(Screen.height / 900f, .75f, 2f);
        GUI.matrix = Matrix4x4.Scale(Vector3.one * scale);
        float width = Screen.width / scale, height = Screen.height / scale;
        GUILayout.BeginArea(new Rect(Mathf.Max(15, width - 435), 15, Mathf.Min(420, width - 30), Mathf.Min(500, height - 30)), GUI.skin.box);
        scroll = GUILayout.BeginScrollView(scroll);
        GUILayout.Label("TARGET RUSH — RECTOR / REAL HITBOX");
        if (GUILayout.Button(harness.TestControlsOpen ? "F1: Control Player / dodge manually" : "F1: Open test controls"))
            harness.SetTestControlsOpen(!harness.TestControlsOpen);
        GUILayout.Label("C Cast | R Reset | X Cancel | B Wall | D Dodge (menu)");
        bool previous = GUI.enabled;
        GUI.enabled = previous && harness.TestControlsOpen && !harness.IsResetting;
        harness.DrawPlayerSelection();
        harness.DrawTestFacingControls();
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Target Rush")) showRushPanel = true;
        if (GUILayout.Button("Defensive Parry tests")) { ResetTrial(); showRushPanel = false; harness.ResetTrial(); }
        GUILayout.EndHorizontal();
        GUI.enabled &= !Running;
        lockedPosition = GUILayout.Toolbar(lockedPosition ? 1 : 0, new[] { "Follow Target", "Locked Position" }) == 1;
        dodgeDuringLoop = GUILayout.Toggle(dodgeDuringLoop, "Target dodges 5 m during Loop");
        wallDuringLoop = GUILayout.Toggle(wallDuringLoop, "Wall appears during Loop");
        GUILayout.BeginHorizontal();
        foreach (float distance in new[] { 4f, 8f, 10f, 14f })
            if (GUILayout.Button(distance + " m")) { harness.startDistance = distance; harness.ResetTrial(); }
        GUILayout.EndHorizontal();
        if (GUILayout.Button("C: Start Rush")) StartRush();
        GUI.enabled = previous && harness.TestControlsOpen;
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Dodge")) Dodge();
        if (GUILayout.Button("Cancel")) CancelRush();
        if (GUILayout.Button("Reset actors")) harness.ResetTrial();
        GUILayout.EndHorizontal();
        if (GUILayout.Button(obstruction != null && obstruction.activeSelf ? "Remove wall" : "Place wall")) ToggleWall();
        GUI.enabled = previous;
        GUILayout.Label("Attack Start > Move (loop) > Heavy Attack");
        GUILayout.Label("Phase: " + Phase + " | " + PhaseHistory);
        GUILayout.Label($"Payload: {ReleasedCount} | Commit: {CommittedCount} | Player damage: {Damage:0.##}");
        GUILayout.Label(Status);
        GUILayout.Label($"Game speed: {Time.timeScale:0.##}x (Unity TimeScale toolbar)");
        GUILayout.Label("Reset before each comparison. AI is paused; F1 lets you move the Player.");
        GUILayout.EndScrollView();
        GUILayout.EndArea();
        GUI.matrix = previousMatrix;
    }
}
