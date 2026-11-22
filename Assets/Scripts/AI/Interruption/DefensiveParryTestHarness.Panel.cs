using UnityEngine;

public sealed partial class DefensiveParryTestHarness
{
    enum TrialTab { Parry, TargetRush, SkillZone, AICombat }
    static readonly string[] TabNames = { "Parry", "Target Rush", "Skill Zone", "AI Combat" };
    static readonly float[] ParryDistances = { 1.5f, 2f, 4f, 6f, 8f, 10f };
    static readonly Color Amber = new Color(1f, .69f, .18f);
    bool zoneTabOpen, optionsOpen, diagnosticsOpen;
    GUIStyle panelStyle, headingStyle, sectionStyle, primaryStyle, tabStyle, fieldStyle;
    float setupHeight = 220f, diagnosticsHeight = 95f;
    Vector2 diagnosticsScroll;

    internal bool TrialShortcutsEnabled => picker == Picker.None && validation == null;
    bool UsesParryTab => !combatTabOpen && !zoneTabOpen && !SkillZoneTrialActive &&
        !(GetComponent<TargetRushTestController>() is { isActiveAndEnabled: true, showRushPanel: true }) &&
        !(GetComponent<ThreeBeatParryTestController>() is { isActiveAndEnabled: true });

    TrialTab CurrentTab(TargetRushTestController rush) =>
        combatTabOpen ? TrialTab.AICombat :
        zoneTabOpen || SkillZoneTrialActive ? TrialTab.SkillZone :
        rush != null && rush.isActiveAndEnabled && rush.showRushPanel ? TrialTab.TargetRush : TrialTab.Parry;

    void SwitchTab(TrialTab next, TargetRushTestController rush)
    {
        if (CurrentTab(rush) == next || resetting || validation != null) return;
        bool needsReset = combatTabOpen || next == TrialTab.AICombat || SkillZoneTrialActive ||
            CurrentTab(rush) == TrialTab.TargetRush || next == TrialTab.TargetRush;
        combatTabOpen = next == TrialTab.AICombat;
        fightStarted = false;
        if (combatTabOpen && combatEnemy == null)
            combatEnemy = SelectedEnemy is { HasCombatAI: true } selected ? selected :
                System.Array.Find(testEnemies, entry => entry is { HasCombatAI: true });
        zoneEnemy = null;
        zoneTabOpen = next == TrialTab.SkillZone;
        if (rush != null) rush.showRushPanel = next == TrialTab.TargetRush;
        ClosePicker();
        optionsOpen = diagnosticsOpen = false;
        panelScroll = diagnosticsScroll = Vector2.zero;
        if (needsReset) ResetTrial();
    }

    void PreparePanelStyles()
    {
        if (panelStyle != null) return;
        panelStyle = new GUIStyle { padding = new RectOffset(12, 12, 9, 10) };
        panelStyle.normal.background = Texture2D.whiteTexture;
        fieldStyle = new GUIStyle(GUI.skin.button) { alignment = TextAnchor.MiddleLeft, fixedHeight = 25 };
        fieldStyle.padding.left = 9;
        headingStyle = new GUIStyle(GUI.skin.label) { fontSize = 20, fontStyle = FontStyle.Bold };
        sectionStyle = new GUIStyle(GUI.skin.label) { fontSize = 13, fontStyle = FontStyle.Bold };
        tabStyle = new GUIStyle(GUI.skin.button) { fontSize = 13, fixedHeight = 28 };
        primaryStyle = new GUIStyle(GUI.skin.button) { fontStyle = FontStyle.Bold, fixedHeight = 28 };
        primaryStyle.normal.background = Texture2D.whiteTexture;
        primaryStyle.normal.textColor = Color.black;
    }

    internal void DrawTrialPanel()
    {
        var threeBeat = GetComponent<ThreeBeatParryTestController>();
        if (threeBeat != null && threeBeat.isActiveAndEnabled) { threeBeat.DrawPanel(); return; }
        var rush = GetComponent<TargetRushTestController>();
        TrialTab tab = CurrentTab(rush);
        PreparePanelStyles();
        float scale = Mathf.Clamp(Screen.height / 900f, .75f, 2f);
        float screenWidth = Screen.width / scale, screenHeight = Screen.height / scale;
        float width = Mathf.Min(TestControlsOpen ? 465f : 350f, screenWidth - 16f);
        var previousMatrix = GUI.matrix;
        GUI.matrix = Matrix4x4.Scale(Vector3.one * scale);
        try
        {
            GUILayout.BeginArea(new Rect(screenWidth - width - 8f, 8f, width, screenHeight - 16f));
            var background = GUI.backgroundColor;
            GUI.backgroundColor = new Color(.105f, .115f, .13f, .97f);
            GUILayout.BeginVertical(panelStyle, GUILayout.ExpandHeight(false));
            GUI.backgroundColor = background;
            if (TestControlsOpen) DrawExpanded(tab, rush, screenHeight);
            else DrawCompact(tab, rush);
            GUILayout.EndVertical();
            GUILayout.FlexibleSpace();
            GUILayout.EndArea();
        }
        finally { GUI.matrix = previousMatrix; }
    }

    void DrawExpanded(TrialTab tab, TargetRushTestController rush, float screenHeight)
    {
        GUILayout.BeginHorizontal();
        GUILayout.Label("TestSkill", headingStyle);
        if (GUILayout.Button("[F1]  Resume", GUILayout.Width(105), GUILayout.Height(27)))
            SetTestControlsOpen(false);
        GUILayout.EndHorizontal();

        bool enabled = GUI.enabled;
        GUI.enabled &= !resetting && validation == null;
        GUILayout.BeginHorizontal();
        for (int i = 0; i < TabNames.Length; i++)
        {
            var item = (TrialTab)i;
            bool available = item == TrialTab.Parry || item == TrialTab.AICombat ||
                (item == TrialTab.TargetRush ? rush != null && rush.isActiveAndEnabled :
                rectorZonePrefab != null || xgrhZonePrefab != null);
            bool tabsEnabled = GUI.enabled;
            GUI.enabled &= available;
            if (GUILayout.Button(TabNames[i], tabStyle)) SwitchTab(item, rush);
            if (item == tab && Event.current.type == EventType.Repaint)
            {
                var rect = GUILayoutUtility.GetLastRect();
                DrawLine(new Rect(rect.x, rect.yMax - 3, rect.width, 3), Amber);
            }
            GUI.enabled = tabsEnabled;
        }
        GUILayout.EndHorizontal();

        // Only the setup scrolls when a picker opens. Keep actions and results in reach.
        float room = Mathf.Max(65f, screenHeight - (diagnosticsOpen ? 395f : 275f));
        panelScroll = GUILayout.BeginScrollView(panelScroll, GUILayout.Height(Mathf.Min(room, setupHeight)));
        GUILayout.BeginVertical();
        Section("Trial setup");
        switch (tab)
        {
            case TrialTab.Parry:
                DrawSelection();
                DrawStartDistance(ParryDistances);
                if (DrawOptionsToggle())
                {
                    autoParry = GUILayout.Toggle(autoParry, "Auto parry when ready");
                    bool paused = GUILayout.Toggle(pauseAutomaticCombat, "Pause enemy / party AI");
                    if (paused != pauseAutomaticCombat) { pauseAutomaticCombat = paused; ResetTrial(); }
                    DrawTestFacingControls();
                }
                break;
            case TrialTab.TargetRush:
                rush.DrawTrialSetup();
                break;
            case TrialTab.SkillZone:
                GUILayout.Label("Start a zone test to move through the enemy's activation areas.");
                break;
            case TrialTab.AICombat:
                DrawSelection();
                DrawStartDistance(ParryDistances);
                SetAllyAIEnabled(GUILayout.Toggle(allyAIEnabled, "Ally AI"));
                break;
        }
        GUILayout.EndVertical();
        if (Event.current.type == EventType.Repaint) setupHeight = Mathf.Ceil(GUILayoutUtility.GetLastRect().height) + 10;
        GUILayout.EndScrollView();
        GUILayout.Space(5);
        if (tab == TrialTab.Parry)
        {
            GUILayout.BeginHorizontal();
            bool actionsEnabled = GUI.enabled;
            GUI.enabled &= chargeSkill != null && Rector != null;
            if (DrawPrimaryButton("Cast skill  [C]")) StartCharge();
            if (GUILayout.Button("Parry  [Space]", GUILayout.Height(28))) RequestParry();
            GUI.enabled = actionsEnabled;
            if (GUILayout.Button("Reset  [R]", GUILayout.Height(28))) ResetTrial();
            GUILayout.EndHorizontal();
        }
        else if (tab == TrialTab.TargetRush) rush.DrawActions();
        else if (tab == TrialTab.AICombat)
        {
            GUI.enabled &= combatEnemy != null;
            if (DrawPrimaryButton(fightStarted ? "Restart Fight  [R]" : "Start Fight")) StartFight();
        }
        else
        {
            GUILayout.BeginHorizontal();
            if (rectorZonePrefab != null && DrawPrimaryButton("Start Rector zone test")) StartSkillZoneTrial(rectorZonePrefab);
            if (xgrhZonePrefab != null && GUILayout.Button("Start XGRH_01 zone test", GUILayout.Height(28))) StartSkillZoneTrial(xgrhZonePrefab);
            GUILayout.EndHorizontal();
            if (SkillZoneTrialActive && GUILayout.Button("Reset zone  [R]")) ResetTrial();
        }
        GUI.enabled = enabled;
        Section("Live result");
        if (tab == TrialTab.AICombat) { GUILayout.Label(CombatResult()); return; }
        if (tab == TrialTab.SkillZone) DrawZoneResults();
        else if (tab == TrialTab.TargetRush)
        {
            GUILayout.Label($"Phase   {rush.Phase?.ToString() ?? "Idle"}       Player damage   {rush.Damage:0.##}", sectionStyle);
            GUILayout.Label(rush.Status);
        }
        else
        {
            var attack = Rector != null ? Rector.DefensiveParryAttack : null;
            if (attack != null)
            {
                GUILayout.BeginHorizontal();
                GUILayout.BeginVertical(GUILayout.Width(80));
                GUILayout.Label("Window");
                GUILayout.Label(attack.WindowOpen ? "Open" : "Closed", sectionStyle);
                GUILayout.EndVertical();
                GUILayout.BeginVertical();
                GUILayout.Label("Result");
                GUILayout.Label(attack.LastResult);
                GUILayout.EndVertical();
                GUILayout.BeginVertical(GUILayout.Width(76));
                GUILayout.Label("Successes");
                GUILayout.Label(attack.SuccessCount.ToString(), sectionStyle);
                GUILayout.EndVertical();
                GUILayout.EndHorizontal();
            }
            if (attack == null || !Status.StartsWith("Ready:")) GUILayout.Label(Status);
            if (attack == null && !resetting && Rector != null) GUILayout.Label("Enemy is missing DefensiveParryAttack.");
            if (chargeSkill != null && chargeSkill.defensiveParry == null) GUILayout.Label("Parry is disabled on this skill.");
        }
        if (tab == TrialTab.SkillZone) return;
        if (GUILayout.Button((diagnosticsOpen ? "▾  " : "▸  ") + "Diagnostics")) diagnosticsOpen = !diagnosticsOpen;
        if (!diagnosticsOpen) return;
        diagnosticsScroll = GUILayout.BeginScrollView(diagnosticsScroll, GUILayout.Height(Mathf.Min(130f, diagnosticsHeight)));
        GUILayout.BeginVertical();
        if (tab == TrialTab.Parry) DrawParryDiagnostics();
        else
        {
            GUILayout.Label("Phase history   " + rush.PhaseHistory);
            GUILayout.Label($"Payloads   {rush.ReleasedCount}       Commits   {rush.CommittedCount}       Speed   {Time.timeScale:0.##}x");
        }
        GUILayout.EndVertical();
        if (Event.current.type == EventType.Repaint) diagnosticsHeight = Mathf.Ceil(GUILayoutUtility.GetLastRect().height) + 3;
        GUILayout.EndScrollView();
    }

    void DrawCompact(TrialTab tab, TargetRushTestController rush)
    {
        GUILayout.BeginHorizontal();
        GUILayout.Label(TabNames[(int)tab], sectionStyle);
        if (GUILayout.Button("[F1]  Controls", GUILayout.Width(108))) SetTestControlsOpen(true);
        GUILayout.EndHorizontal();
        string result = Status;
        if (tab == TrialTab.AICombat) result = CombatResult();
        else if (!resetting)
        {
            if (tab == TrialTab.SkillZone) result = SkillZoneTrialActive ? ZoneEnemyName + "  ·  Last cast   " + lastZoneCast : "Choose an enemy in Controls.";
            else if (tab == TrialTab.TargetRush) result = rush.Running ? "Phase   " + rush.Phase : rush.Status;
            else if (Rector != null && Rector.DefensiveParryAttack != null) result = "Result   " + Rector.DefensiveParryAttack.LastResult;
        }
        GUILayout.Label(result);
    }

    static void DrawLine(Rect rect, Color color)
    {
        var previous = GUI.color;
        GUI.color = color;
        GUI.DrawTexture(rect, Texture2D.whiteTexture);
        GUI.color = previous;
    }

    void Section(string label)
    {
        GUILayout.Space(4);
        GUILayout.Label(label, sectionStyle);
        var line = GUILayoutUtility.GetRect(1, 1, GUILayout.ExpandWidth(true));
        if (Event.current.type == EventType.Repaint) DrawLine(line, new Color(.35f, .36f, .38f));
        GUILayout.Space(3);
    }

    bool DrawPickerRow(string label, string value)
    {
        GUILayout.BeginHorizontal();
        GUILayout.Label(label, GUILayout.Width(78));
        bool pressed = GUILayout.Button(value + "  ▾", fieldStyle ?? GUI.skin.button, GUILayout.ExpandWidth(true));
        GUILayout.EndHorizontal();
        return pressed;
    }

    internal bool DrawPrimaryButton(string label)
    {
        var previous = GUI.backgroundColor;
        GUI.backgroundColor = Amber;
        bool pressed = GUILayout.Button(label, primaryStyle);
        GUI.backgroundColor = previous;
        return pressed;
    }

    internal bool DrawOptionsToggle()
    {
        if (GUILayout.Button((optionsOpen ? "▾  " : "▸  ") + "Trial options")) optionsOpen = !optionsOpen;
        return optionsOpen;
    }

    internal void DrawStartDistance(float[] distances)
    {
        GUILayout.Label($"Start distance   {startDistance:0.##} m");
        GUILayout.BeginHorizontal();
        foreach (float value in distances)
            if (GUILayout.Button($"{value:0.##} m")) { startDistance = value; if (!combatTabOpen) ResetTrial(); }
        GUILayout.EndHorizontal();
    }

    void DrawParryDiagnostics()
    {
        var settings = chargeSkill != null ? chargeSkill.defensiveParry : null;
        if (settings != null) GUILayout.Label("Parry   " + settings.mode + (settings.UsesTimedApproach ?
            $"  /  {settings.timedApproachSeconds:0.###} s  /  stand-off {settings.approachStandOff:0.##} m" : ""));
        if (!resetting && Rector != null && Player != null)
        {
            var attack = Rector.DefensiveParryAttack;
            if (attack != null) GUILayout.Label($"Ready   {attack.CanRequestParry(Player)}    Contact   {attack.LastProbe}");
            GUILayout.Label($"{Player.baseStats?.characterName} HP   {Player.HealthSystem?.currentHealth:0}    {Ally?.baseStats?.characterName} HP   {Ally?.HealthSystem?.currentHealth:0}");
            GUILayout.Label($"Guard   {Ally?.AnimBrain?.ParryPhase}    Knockback   {Rector.KnockbackMotor?.IsActive}");
        }
        logDefensiveParry = GUILayout.Toggle(logDefensiveParry, "Log Defensive Parry");
        if (!logDefensiveParry) return;
        if (GUILayout.Button("Open Parry Log Folder")) DefensiveParryDiagnostics.OpenFolder();
        if (GUILayout.Button("Capture Parry State") && Player != null) Player.interruptionCommand?.CaptureDefensiveParryState();
    }
}
