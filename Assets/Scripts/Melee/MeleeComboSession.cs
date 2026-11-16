using UnityEngine;

internal enum MeleeSessionAction { Continue, Advance, Complete }

internal sealed class MeleeComboSession
{
    SkillDefinition _combo;
    int _step;
    int _bufferedPresses;
    bool _windowExpired;
    bool _chainOpen;
    bool _pressedInWindow;
    bool _hasChain;
    SkillComboStep _cfg;
    SkillComboStep[] _graphSteps;
    int _graphPending = -1;
    double _graphLastPress;
    public bool IsGraph => _graphSteps != null;
    public string CurrentNodeId => IsActive ? _cfg.EntryId : ComboGraphEdge.Start;

    public bool StartGraph(SkillDefinition graph, string nodeId, double inputTime)
    {
        Clear();
        if (graph == null || !graph.IsComboGraph || !graph.TryGetComboStep(nodeId, out _, out int index)) return false;
        _graphSteps = new SkillComboStep[graph.ComboSteps.Count];
        for (int i = 0; i < _graphSteps.Length; i++) _graphSteps[i] = graph.ComboSteps[i];
        _combo = graph;
        _graphLastPress = inputTime;
        SetStep(index);
        return true;
    }

    public bool QueueGraphChoice(string targetId, double inputTime, float normalizedTime)
    {
        // The router deduplicates callbacks for one physical press. Distinct controls can
        // legitimately have equal event timestamps; their delivery order breaks that tie.
        if (!IsGraph || !IsActive || inputTime < _graphLastPress || !double.IsFinite(inputTime) ||
            !float.IsFinite(normalizedTime) || normalizedTime < _cfg.chainWindowN.x || normalizedTime >= _cfg.chainWindowN.y)
            return false;
        for (int i = 0; i < _graphSteps.Length; i++)
            if (_graphSteps[i].EntryId == targetId)
            {
                _graphPending = i;
                _graphLastPress = inputTime;
                return true;
            }
        return false;
    }

    public int CurrentStepIndex => _step;
    public SkillComboStep CurrentStep => _cfg;
    public SkillDefinition Combo => _combo;
    public bool IsActive => _combo != null;

    public void Start(SkillDefinition combo)
    {
        _graphSteps = null;
        _combo = combo;
        _step = 0;
        _bufferedPresses = 0;
        _windowExpired = false;
        _chainOpen = false;
        _pressedInWindow = false;

        if (combo.MeleeStepCount > 0)
            _cfg = combo.GetMeleeStep(0);

        UpdateChainInfo();
    }

    public void Clear()
    {
        _graphSteps = null;
        _graphPending = -1;
        _graphLastPress = double.NegativeInfinity;
        _combo = null;
        _step = 0;
        _bufferedPresses = 0;
        _windowExpired = false;
        _chainOpen = false;
        _pressedInWindow = false;
        _hasChain = false;
        _cfg = default;
    }

    public MeleeSessionAction QueuePress()
    {
        if (IsGraph) return MeleeSessionAction.Continue;
        if (_combo == null)
            return MeleeSessionAction.Continue;

        int last = _combo.MeleeStepCount - 1;
        bool canRepeat = CanRepeatLastStep(last);
        int maxRemaining = last - _step;
        if (maxRemaining <= 0 && !canRepeat)
            return MeleeSessionAction.Continue;

        if (_windowExpired && _cfg.dropBufferOnWindowExpire)
            return MeleeSessionAction.Continue;

        // One pending action only. Extra clicks during this step cannot queue later steps.
        _bufferedPresses = 1;

        if (_hasChain && _chainOpen)
        {
            _pressedInWindow = true;
        }

        return MeleeSessionAction.Continue;
    }

    public MeleeSessionAction NotifyChainWindowOpened()
    {
        _chainOpen = true;
        _pressedInWindow = false;

        if (_bufferedPresses > 0)
        {
            _pressedInWindow = true;
        }

        return MeleeSessionAction.Continue;
    }

    public void NotifyChainWindowClosed()
    {
        _chainOpen = false;
        _windowExpired = true;

        if (_cfg.dropBufferOnWindowExpire && !_pressedInWindow)
            _bufferedPresses = 0;
    }

    public MeleeSessionAction NotifyStepCompleted()
    {
        if (IsGraph)
        {
            if (_graphPending < 0) return MeleeSessionAction.Complete;
            int next = _graphPending;
            _graphPending = -1;
            SetStep(next);
            return MeleeSessionAction.Advance;
        }
        // Completion is the only point that consumes a pending press and advances playback.
        if (_combo == null)
            return MeleeSessionAction.Complete;

        int last = _combo.MeleeStepCount - 1;
        bool canRepeat = CanRepeatLastStep(last);

        if (_bufferedPresses > 0 && (_step < last || canRepeat))
            return TryAdvance();

        return MeleeSessionAction.Complete;
    }

    MeleeSessionAction TryAdvance()
    {
        if (_combo == null)
            return MeleeSessionAction.Complete;

        int last = _combo.MeleeStepCount - 1;
        bool canRepeat = CanRepeatLastStep(last);

        if (_step >= last)
        {
            if (!canRepeat)
                return MeleeSessionAction.Continue;

            _bufferedPresses = Mathf.Max(0, _bufferedPresses - 1);
            SetStep(_step);
            return MeleeSessionAction.Advance;
        }

        _bufferedPresses = Mathf.Max(0, _bufferedPresses - 1);
        SetStep(_step + 1);
        return MeleeSessionAction.Advance;
    }

    void SetStep(int newStep)
    {
        _step = newStep;
        _windowExpired = false;
        _chainOpen = false;
        _pressedInWindow = false;

        if (_combo != null && newStep >= 0 && newStep < _combo.MeleeStepCount)
            _cfg = IsGraph ? _graphSteps[newStep] : _combo.GetMeleeStep(newStep);

        UpdateChainInfo();
    }

    void UpdateChainInfo()
    {
        if (_combo == null)
        {
            _hasChain = false;
            return;
        }

        int last = _combo.MeleeStepCount - 1;
        float chainEnd = Mathf.Clamp01(_cfg.chainWindowN.y);
        bool repeatLast = _step == last && chainEnd > 0.0001f;
        _hasChain = (_step < last || repeatLast) && chainEnd > 0.0001f;
    }

    bool CanRepeatLastStep(int lastIndex)
    {
        return _step == lastIndex && _cfg.chainWindowN.y > 0.0001f;
    }
}
