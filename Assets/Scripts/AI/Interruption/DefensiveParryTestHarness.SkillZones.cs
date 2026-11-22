using UnityEngine;

public sealed partial class DefensiveParryTestHarness
{
    [Header("Skill Activation Zone trials")]
    [SerializeField] GameObject rectorZonePrefab;
    [SerializeField] GameObject xgrhZonePrefab;
    GameObject zoneEnemy;
    CharacterSkillManager zoneCastSource;
    string lastZoneCast;
    LineRenderer[] zoneOutlines;
    Material zoneLineMaterial;

    static Color SlotColor(int slot) => slot == 0 ? new Color(.15f, .9f, 1f) :
        slot == 1 ? new Color(1f, .65f, .15f) : Color.HSVToRGB(Mathf.Repeat(slot * .618f, 1f), .7f, 1f);

    public bool SkillZoneTrialActive => zoneEnemy != null;
    string ZoneEnemyName => zoneEnemy == rectorZonePrefab ? "Rector" : "XGRH_01";

    public bool StartSkillZoneTrial(GameObject prefab)
    {
        if (!Application.isPlaying || resetting || validation != null || prefab == null ||
            (prefab != rectorZonePrefab && prefab != xgrhZonePrefab)) return false;
        combatTabOpen = fightStarted = false;
        zoneTabOpen = true;
        var rush = GetComponent<TargetRushTestController>();
        if (rush != null) rush.showRushPanel = false;
        zoneEnemy = prefab;
        SetTestControlsOpen(false);
        ResetTrial();
        return true;
    }

    public void ReturnToManualTrial()
    {
        if (!SkillZoneTrialActive || resetting) return;
        zoneTabOpen = false;
        zoneEnemy = null;
        SetTestControlsOpen(true);
        ResetTrial();
    }

    void ConfigureSkillZoneTrial()
    {
        foreach (var member in partySpawn.CurrentParty.Actors)
        {
            if (member.Context == null || member.Context == Player) continue;
            PauseAI(member.Context);
            member.Context.TargetInfo?.SetTargetable(false);
        }
        // The dedicated prefab starts its zone tree on enable, including every respawn.
        Rector.AITargetSensor?.ForceScan();
        lastZoneCast = "—";
        zoneCastSource = Rector.SkillManager;
        zoneCastSource.CastStarted += RecordZoneCast;
        var shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader != null)
        {
            zoneLineMaterial = new Material(shader) { hideFlags = HideFlags.DontSave };
            zoneLineMaterial.SetFloat("_Cull", (float)UnityEngine.Rendering.CullMode.Off);
            zoneOutlines = new LineRenderer[zoneCastSource.CommandSlots.Count];
        }
    }

    LineRenderer CreateZoneOutline(int slot)
    {
        var go = new GameObject($"Skill zone · Slot {slot}");
        go.transform.SetParent(actors, false);
        go.transform.rotation = Quaternion.LookRotation(Vector3.up, Vector3.forward);
        var line = go.AddComponent<LineRenderer>();
        line.useWorldSpace = true;
        line.alignment = LineAlignment.TransformZ;
        line.loop = true;
        line.positionCount = 4;
        line.widthMultiplier = .065f;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.receiveShadows = false;
        line.sharedMaterial = zoneLineMaterial;
        var properties = new MaterialPropertyBlock();
        properties.SetColor("_BaseColor", SlotColor(slot));
        line.SetPropertyBlock(properties);
        return line;
    }

    void UpdateZoneOutlines()
    {
        if (zoneOutlines == null || Rector == null || zoneCastSource == null) return;
        var root = Rector.transform;
        var pose = new Pose(root.position, root.rotation);
        var body = Rector.ColliderRefs?.CharacterPositionCollider;
        for (int slot = 0; slot < zoneOutlines.Length; slot++)
        {
            var line = zoneOutlines[slot];
            if (!zoneCastSource.TryGetSlotSkillDefinition(slot, out var skill) ||
                !skill.ActivationZone.TryGetBox(root, body, pose, out var box, out _))
            {
                if (line != null) line.enabled = false;
                continue;
            }
            if (line == null) zoneOutlines[slot] = line = CreateZoneOutline(slot);
            line.enabled = true;
            var center = box.position;
            // TestSkill has a flat arena at the party spawn's ground level.
            center.y = partySpawn.transform.position.y + .035f;
            var right = box.rotation * Vector3.right * (skill.ActivationZone.width * .5f);
            var forward = box.rotation * Vector3.forward * (skill.ActivationZone.depth * .5f);
            line.SetPosition(0, center - right - forward);
            line.SetPosition(1, center - right + forward);
            line.SetPosition(2, center + right + forward);
            line.SetPosition(3, center + right - forward);
        }
    }

    void RecordZoneCast(ActiveSkillCastInfo cast) => lastZoneCast = cast.SkillDef != null ? cast.SkillDef.name : "—";

    void UnbindZoneCast()
    {
        if (zoneCastSource != null) zoneCastSource.CastStarted -= RecordZoneCast;
        zoneCastSource = null;
        if (zoneOutlines != null)
            foreach (var line in zoneOutlines)
                if (line != null) Destroy(line.gameObject);
        zoneOutlines = null;
        if (zoneLineMaterial != null) Destroy(zoneLineMaterial);
        zoneLineMaterial = null;
    }

    void DrawZoneResults()
    {
        if (!SkillZoneTrialActive)
        {
            GUILayout.Label("Choose an enemy to start a zone test.");
            return;
        }
        if (resetting || Rector == null || Player == null || zoneCastSource == null)
            GUILayout.Label(Status);
        else
        {
            var target = Rector.AITargetSensor != null ? Rector.AITargetSensor.ReadSnapshot.CurrentTargetContext : null;
            GUILayout.Label("AI target: " + (target == Player ? "Player" : target != null ? target.name : "Searching"));
            var textColor = GUI.contentColor;
            for (int slot = 0; slot < zoneCastSource.CommandSlots.Count; slot++)
            {
                if (!zoneCastSource.TryGetSlotSkillDefinition(slot, out var skill) || !skill.ActivationZone.enabled) continue;
                bool inside = skill.ActivationZone.Contains(Rector.transform, Rector.ColliderRefs?.CharacterPositionCollider,
                    Player.transform.position);
                GUI.contentColor = SlotColor(slot);
                GUILayout.Label($"Slot {slot} · {skill.name} · {(inside ? "Inside" : "Outside")}");
            }
            GUI.contentColor = textColor;
            GUILayout.Label("Last AI cast: " + lastZoneCast);
        }
    }
}
