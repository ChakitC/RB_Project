using System;
using System.Collections.Generic;
using UnityEngine;

public class AITargetInfo : MonoBehaviour, IAITargetable
{
    const string DefaultAimPointBoneName = "spine_02.x";

    [SerializeField] private Transform aimPoint;
    [SerializeField, Tooltip("Optional path from the spawned model to its aim bone. Aim Point is the fallback.")]
    private string modelAimBonePath;
    [SerializeField] private Transform chainAttackPoint;
    [SerializeField] private int teamId = 0;
    [SerializeField, HideInInspector] private AITargetRole targetRole = AITargetRole.Auto;
    [SerializeField] private AITargetIdentity targetIdentity = AITargetIdentity.Auto;
    [SerializeField] private bool overrideCombatRole = false;
    [SerializeField] private CharacterCombatRole combatRoleOverride = CharacterCombatRole.Generic;
    [SerializeField] private float baseTargetPriority = 0f;
    [SerializeField, Min(0f)] private float threatMultiplier = 1f;
    [SerializeField] private bool isAlive = true;
    [SerializeField] private bool isTargetable = true;

    readonly HashSet<int> _untargetableTokens = new HashSet<int>();
    int _nextUntargetableToken = 1;

    public static event Action<AITargetInfo> GlobalTargetStateChanged;

    CharacteContext _characterContext;
    Transform _modelAimPoint;
    Transform _fallbackAimPoint;
    bool _hasResolvedFallbackAimPoint;
    bool _hasRuntimeTeamId;
    int _runtimeTeamId;

    public Transform AimPoint => _modelAimPoint != null ? _modelAimPoint :
        aimPoint != null ? aimPoint : ResolveFallbackAimPoint();
    public Transform ChainAttackPoint => chainAttackPoint != null ? chainAttackPoint : AimPoint;
    public bool IsAlive => isAlive;
    public bool IsTargetable => isTargetable && _untargetableTokens.Count == 0;
    public int TeamId => _hasRuntimeTeamId ? _runtimeTeamId : teamId;
    public AITargetIdentity TargetIdentity => ResolveIdentity();
    public CharacterCombatRole CombatRole => ResolveCombatRole();
    public float BaseTargetPriority => baseTargetPriority;
    public float ThreatMultiplier => Mathf.Max(0f, threatMultiplier);

    internal void BindAimPointToModel(Transform model)
    {
        _modelAimPoint = model != null && !string.IsNullOrEmpty(modelAimBonePath)
            ? model.Find(modelAimBonePath) : null;
    }

    public void SetRuntimeTeamId(int value)
    {
        _runtimeTeamId = value;
        _hasRuntimeTeamId = true;
    }

    public void ClearRuntimeTeamId()
    {
        _hasRuntimeTeamId = false;
        _runtimeTeamId = 0;
    }

    void Awake()
    {
        ResolveFallbackAimPoint();
    }

    public void SetAlive(bool value)
    {
        if (isAlive == value)
            return;

        isAlive = value;
        NotifyTargetStateChanged();
    }

    public void SetTargetable(bool value)
    {
        if (isTargetable == value)
            return;

        isTargetable = value;
        NotifyTargetStateChanged();
    }

    public int AcquireUntargetableToken()
    {
        int token = _nextUntargetableToken++;
        _untargetableTokens.Add(token);
        NotifyTargetStateChanged();
        return token;
    }

    public void ReleaseUntargetableToken(int token)
    {
        if (token <= 0)
            return;

        if (_untargetableTokens.Remove(token))
            NotifyTargetStateChanged();
    }

    void NotifyTargetStateChanged()
    {
        GlobalTargetStateChanged?.Invoke(this);
    }

    AITargetIdentity ResolveIdentity()
    {
        if (targetIdentity != AITargetIdentity.Auto)
            return targetIdentity;

        if (targetRole == AITargetRole.Player)
            return AITargetIdentity.Player;

        if (targetRole == AITargetRole.Companion)
            return AITargetIdentity.Companion;

        ResolveCharacterContext();

        if (_characterContext != null)
            return _characterContext.TargetIdentity;

        return AITargetIdentity.Generic;
    }

    CharacterCombatRole ResolveCombatRole()
    {
        if (overrideCombatRole)
            return combatRoleOverride;

        switch (targetRole)
        {
            case AITargetRole.Tank:
                return CharacterCombatRole.Tank;
            case AITargetRole.Healer:
                return CharacterCombatRole.Healer;
            case AITargetRole.Support:
                return CharacterCombatRole.Support;
            case AITargetRole.Sniper:
                return CharacterCombatRole.Sniper;
        }

        ResolveCharacterContext();

        if (_characterContext != null && _characterContext.baseStats != null)
            return _characterContext.baseStats.combatRole;

        return CharacterCombatRole.Generic;
    }

    void ResolveCharacterContext()
    {
        if (_characterContext != null)
            return;

        _characterContext = GetComponentInParent<CharacteContext>();
        _characterContext?.ResolveReferences();
    }

    Transform ResolveFallbackAimPoint()
    {
        if (_hasResolvedFallbackAimPoint)
            return _fallbackAimPoint != null ? _fallbackAimPoint : transform;

        _hasResolvedFallbackAimPoint = true;

        ResolveCharacterContext();
        Transform searchRoot = _characterContext != null ? _characterContext.transform : transform;
        Transform[] descendants = searchRoot.GetComponentsInChildren<Transform>(true);

        for (int i = 0; i < descendants.Length; i++)
        {
            if (descendants[i].name == DefaultAimPointBoneName)
            {
                _fallbackAimPoint = descendants[i];
                return _fallbackAimPoint;
            }
        }

        return transform;
    }
}
