using Opsive.BehaviorDesigner.Runtime.Tasks;
using Opsive.BehaviorDesigner.Runtime.Tasks.Actions;
using Opsive.GraphDesigner.Runtime.Variables;
using UnityEngine;

[Opsive.Shared.Utility.Category("AI/Combat")]
[Opsive.Shared.Utility.DisplayName("Count Selected Skill Casts")]
[Opsive.Shared.Utility.Description("นับการร่ายของเจ้าของกราฟตาม Counted Slots และล้าง Count เมื่อ Reset Slot ถึงจังหวะที่เลือกใน Reset When")]
public sealed class TrackCastsBetweenShootPointRounds : Action
{
    public enum ResetTiming { ShootPointsOpened = 0, CastCommitted = 1 }

    public SharedVariable<CharacteContext> context;
    [Tooltip("ตัวแปรที่เก็บจำนวนครั้งสะสม ให้ Counter อ่านตัวแปรเดียวกันเพื่อเช็ก Threshold")]
    public SharedVariable<int> count;
    [Tooltip("เลขสล็อตของสกิลที่เพิ่ม Count เมื่อเริ่มออกผล นับหนึ่งครั้งต่อการร่าย แม้ยิงหลายลูกหรือโจมตีพลาด")]
    public int[] countedSlots;
    [Opsive.Shared.Utility.LabelOverride("Reset Slot")]
    [Tooltip("เลขสล็อตที่ใช้ล้าง Count ของเจ้าของกราฟนี้")]
    [Min(0)] public int roundSlot;
    [Tooltip("Shoot Points Opened: ล้างเมื่อเปิดจุดยิงสำเร็จ  •  Cast Committed: ล้างเมื่อสกิลเริ่มออกผล")]
    public ResetTiming resetWhen;

    CharacteContext owner;
    CharacterSkillManager manager;
    SpecialShootPointController points;
    int life, committedCount, lastCountedRequest, roundCast;

    public override TaskStatus OnUpdate()
    {
        var actor = AIContextBinding.Read(context);
        if (actor == null || count == null) return TaskStatus.Failure;
        var roundController = resetWhen == ResetTiming.ShootPointsOpened ? SpecialShootPointTaskUtility.Resolve(actor) : null;
        if (actor != owner || actor.LifeGeneration != life || manager != actor.SkillManager ||
            points != roundController)
        {
            Unbind();
            owner = actor;
            life = actor.LifeGeneration;
            manager = actor.SkillManager;
            points = roundController;
            if (manager != null)
            {
                if (points != null) manager.CastStarted += OnCastStarted;
                manager.CastCommitted += OnCastCommitted;
            }
            if (points != null) points.SkillRoundOpened += OnRoundOpened;
        }
        count.Value = committedCount;
        return TaskStatus.Success;
    }

    bool MatchesSlot(ActiveSkillCastInfo cast, int slot)
    {
        var slots = manager.AutonomousSlots;
        return slot >= 0 && slot < slots.Count && slots[slot]?.runtimeSkill == cast.RuntimeSkill;
    }

    void OnCastStarted(ActiveSkillCastInfo cast)
    {
        if (MatchesSlot(cast, roundSlot)) roundCast = cast.RequestId;
    }

    void OnCastCommitted(ActiveSkillCastInfo cast)
    {
        if (owner.LifeGeneration != life || cast.RequestId == lastCountedRequest) return;
        if (resetWhen == ResetTiming.CastCommitted && MatchesSlot(cast, roundSlot))
        {
            lastCountedRequest = cast.RequestId;
            count.Value = committedCount = 0;
            return;
        }
        if (countedSlots == null) return;
        foreach (int slot in countedSlots)
        {
            if (!MatchesSlot(cast, slot)) continue;
            lastCountedRequest = cast.RequestId;
            if (committedCount < int.MaxValue) committedCount++;
            count.Value = committedCount;
            break;
        }
    }

    void OnRoundOpened(int request)
    {
        if (request != roundCast || owner.LifeGeneration != life) return;
        roundCast = 0;
        count.Value = committedCount = 0;
    }

    public override void OnBehaviorTreeStopped(bool paused) { if (!paused) Unbind(); }
    public override void OnDestroy() => Unbind();

    void Unbind()
    {
        if (manager != null)
        {
            manager.CastStarted -= OnCastStarted;
            manager.CastCommitted -= OnCastCommitted;
        }
        if (points != null) points.SkillRoundOpened -= OnRoundOpened;
        owner = null;
        manager = null;
        points = null;
        committedCount = lastCountedRequest = roundCast = 0;
    }
}
