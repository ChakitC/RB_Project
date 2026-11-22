using UnityEngine;
using UnityEngine.InputSystem;

// TestSkill scene controls only. Casting, movement, animation and damage stay gameplay-owned.
[RequireComponent(typeof(DefensiveParryTestHarness))]
public sealed class TargetRushTestController : MonoBehaviour
{
    public SkillDefinition followSkill;
    public SkillDefinition lockedSkill;
    [Tooltip("Enemy used by the Target Rush tab, independently of the manual Parry selection.")]
    public GameObject rushEnemyPrefab;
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
        if (keyboard != null && harness.TrialShortcutsEnabled)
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

    public void DrawPanel() => harness.DrawTrialPanel();

    internal void DrawTrialSetup()
    {
        harness.DrawPlayerSelection();
        GUILayout.Label("Enemy   " + (harness.Rector != null ? harness.Rector.baseStats?.characterName : "Spawning…"));
        bool enabled = GUI.enabled;
        GUI.enabled &= !Running;
        lockedPosition = GUILayout.Toolbar(lockedPosition ? 1 : 0, AimModes) == 1;
        harness.DrawStartDistance(Distances);
        if (harness.DrawOptionsToggle())
        {
            dodgeDuringLoop = GUILayout.Toggle(dodgeDuringLoop, "Target dodges 5 m during Loop");
            wallDuringLoop = GUILayout.Toggle(wallDuringLoop, "Wall appears during Loop");
            harness.DrawTestFacingControls();
        }
        GUI.enabled = enabled;
    }

    static readonly string[] AimModes = { "Follow Target", "Locked Position" };
    static readonly float[] Distances = { 4f, 8f, 10f, 14f };

    internal void DrawActions()
    {
        GUILayout.BeginHorizontal();
        bool enabled = GUI.enabled;
        GUI.enabled &= !Running;
        if (harness.DrawPrimaryButton("Start rush  [C]")) StartRush();
        GUI.enabled = enabled;
        if (GUILayout.Button("Dodge  [D]")) Dodge();
        if (GUILayout.Button("Reset  [R]")) harness.ResetTrial();
        GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal();
        GUI.enabled &= Running;
        if (GUILayout.Button("Cancel rush  [X]")) CancelRush();
        GUI.enabled = enabled;
        if (GUILayout.Button(obstruction != null && obstruction.activeSelf ? "Remove wall  [B]" : "Place wall  [B]")) ToggleWall();
        GUILayout.EndHorizontal();
    }
}
