using UnityEngine;
using Opsive.BehaviorDesigner.Runtime.Tasks;
using Opsive.BehaviorDesigner.Runtime.Tasks.Conditionals;
using Opsive.GraphDesigner.Runtime.Variables;
using VHierarchy.Libs;

[Opsive.Shared.Utility.Category("Ally/Enemy")]
[Opsive.Shared.Utility.Description("Success ถ้ามีเป้าสด มี Line of Sight และเป้าอยู่ในช่วง Castinrange")]
public class Castinrange : Conditional
{
    public SharedVariable<CharacteContext> context;
    [Header("Refs")]

    [Tooltip("Sensor ที่ใช้ตรวจจับเป้าหมาย จะถูกดึงมาจาก context ตอน OnStart")]
    private AITargetSensor sensor;

    [Header("Settings")]
    [Tooltip("ระยะ cast น้อยสุด ถ้าเป้าหมายใกล้กว่านี้จะคืน Failure")]
    public SharedVariable<float> minCastRange = 5f;

    [Tooltip("ค่าระยะ cast ฝั่งไกล ถ้าเป้าหมายไกลกว่าค่านี้จะคืน Failure")]
    public SharedVariable<float> maxCastRange = 6f;
    [Tooltip("Measure the current horizontal distance between actor roots for attacks with an authored ground reach.")]
    public bool usePlanarActorDistance;

    [Tooltip("ถ้าเปิดไว้ จะต้องมี CurrentTarget ที่ยังเห็นอยู่จริงเท่านั้น ถึงจะยิงได้")]
    public SharedVariable<bool> requireLiveTarget = true;

    [Tooltip("ถ้าเปิดไว้ จะต้องมี Line of Sight ถึงเป้าหมายด้วย ถึงจะคืน Success")]
    public SharedVariable<bool> requireLineOfSight = true;

    [Header("Optional Outputs")]
    [Tooltip("จะเขียน GameObject ของศัตรูปัจจุบันลงตัวแปรนี้ ถ้ามีเป้า")]
    public SharedVariable<GameObject> currentEnemy;

    [Tooltip("จะเขียนระยะห่างปัจจุบันจาก sensor ไปยังเป้าหมายลงตัวแปรนี้")]
    public SharedVariable<float> currentDistance;


   

    public override void OnStart()
    {
        sensor = AIContextBinding.Read(context)?.AITargetSensor;
    }

    public override TaskStatus OnUpdate()
    {
        var actor = AIContextBinding.Read(context);
        sensor = actor?.AITargetSensor;
        if (sensor == null)
        {
            ClearOutputs();
            return TaskStatus.Failure;
            
        }

        AITargetSnapshot state = sensor.Snapshot;
        if (requireLiveTarget.Value)
        {
            if (!state.HasLiveTarget)
            {
               
                ClearOutputs();
                return TaskStatus.Failure;
            }
        }
        else
        {
            if (!state.HasAnyTarget)
            {
               
                ClearOutputs();
                return TaskStatus.Failure;
            }
        }

        if (requireLineOfSight.Value && !state.HasLineOfSight)
        {
            
            ClearOutputs();
            return TaskStatus.Failure;
        }

        float dist = MeasureDistance(actor, state, usePlanarActorDistance);

        if (currentDistance != null)
            currentDistance.Value = dist;

        if (currentEnemy != null)
            currentEnemy.Value = state.CurrentTarget != null ? state.CurrentTarget.gameObject : null;

        return ContainsDistance(dist, minCastRange.Value, maxCastRange.Value) ? TaskStatus.Success : TaskStatus.Failure;
    }

    internal static bool ContainsDistance(float distance, float min, float max) =>
        distance >= Mathf.Max(0f, Mathf.Min(min, max)) && distance <= Mathf.Max(0f, Mathf.Max(min, max));

    internal static float MeasureDistance(CharacteContext actor, AITargetSnapshot snapshot, bool planar) =>
        planar && snapshot.Target.IsLive
            ? AICombatTaskUtility.PlanarDistance(actor.transform.position, snapshot.Target.Context.transform.position)
            : snapshot.TargetDistance;

    private void ClearOutputs()
    {
        if (currentEnemy != null) currentEnemy.Value = null;
        if (currentDistance != null) currentDistance.Value = 0f;
    }

    public override void Reset()
    {
        sensor = null;
        minCastRange = 5f;
        maxCastRange = 6f;
        usePlanarActorDistance = false;
        requireLiveTarget = true;
        requireLineOfSight = true;
        currentEnemy = null;
        currentDistance = 0f;
    }
}
