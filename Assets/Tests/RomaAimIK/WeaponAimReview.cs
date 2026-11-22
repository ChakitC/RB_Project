using System;
using Animancer;
using UnityEngine;

[DefaultExecutionOrder(10200)]
public sealed class WeaponAimReview : MonoBehaviour
{
    [Serializable]
    public struct Loadout
    {
        public CharacterStats character;
        public GunConfig weapon;
    }

    public Loadout[] loadouts;
    public Transform target;
    CharacterAnimBrain brain;
    ThirdPersonAimRigController rig;
    ThirdPersonAimBoneMap map;
    GameObject model;
    int selected, stage;
    int firingPose;
    float elapsed;
    bool cycle = true;

    static readonly string[] Poses = { "Idle fire", "Diagonal fire", "Slide fire", "Reload", "Full body" };

    void Start() => SelectCharacter(0);

    public void SelectCharacter(int index)
    {
        if (model) { model.SetActive(false); Destroy(model); }
        selected = index;
        var entry = loadouts[index];
        model = Instantiate(entry.character.CharacterPrefab, transform);
        model.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
        var animator = model.GetComponentInChildren<Animator>();
        animator.runtimeAnimatorController = null;
        animator.applyRootMotion = false;
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        map = animator.GetComponent<ThirdPersonAimBoneMap>();
        var animancer = animator.gameObject.AddComponent<AnimancerComponent>();
        animancer.Animator = animator;
        brain = animator.gameObject.AddComponent<CharacterAnimBrain>();
        brain.SetAnimProfileOverride(entry.character.animProfile);
        rig = animator.gameObject.AddComponent<ThirdPersonAimRigController>();
        Transform right = Mount(entry.weapon, map.rightMount, true);
        Transform left = entry.character.weaponHandMode == CharacterWeaponHandMode.BothHands
            ? Mount(entry.weapon, map.leftMount, false) : null;
        rig.BindWeaponRig(map, right, left);
        SetPose(0);
    }

    static Transform Mount(GunConfig gun, Transform mount, bool right)
    {
        var instance = WeaponModelMountUtility.SpawnWeapon(gun, mount, right,
            WeaponModelMountOffset.Identity, WeaponModelMountOffset.Identity);
        var binding = instance ? instance.GetComponent<WeaponMuzzleBinding>() : null;
        return binding && binding.IsValid ? binding.FirePoint : null;
    }

    public void SetPose(int pose)
    {
        stage = pose;
        elapsed = 0f;
        if (pose < 3) firingPose = pose;
        brain.StopStageIntro();
        brain.StopReloadAction();
        int movementPose = pose == 3 ? firingPose : pose;
        brain.IsSliding = movementPose == 2 && brain.ActiveProfile && brain.ActiveProfile.slide.IsValid;
        brain.MoveSpeed01 = movementPose == 0 ? 0 : 1;
        brain.MoveDirLocal = movementPose == 1 ? new Vector2(1, 1).normalized : Vector2.up;
        brain.SetFireHoldContext(pose < 3, pose < 3);
        if (pose == 3) brain.PlayReload(2.2f);
        if (pose == 4 && !brain.TryPlayCommanParry())
        {
            if (brain.ActiveProfile.reloadBodyMode == CharacterAnimProfileSO.ReloadBodyMode.FullBody)
                brain.PlayReload(2.2f);
            else
                brain.TryPlayStageIntro();
        }
    }

    void Update()
    {
        elapsed += Time.deltaTime;
        if (stage == 3)
        {
            if (!cycle && !brain.IsReloadAnimationActive)
            {
                SetPose(firingPose);
                return;
            }
            if (cycle && elapsed > 1.1f) brain.IsSliding = false;
        }
        if (cycle && elapsed >= 2.5f)
        {
            int next = (stage + 1) % Poses.Length;
            if (next == 2 && !brain.ActiveProfile.slide.IsValid) next++;
            SetPose(next);
        }
    }

    void LateUpdate()
    {
        if (!brain || !target) return;
        float weight = brain.GetWeaponAim(stage < 3, out var rightKick, out var leftKick, out var grip, out var gripWeight);
        rig.ApplyWeaponAim(model.transform, target.position, weight, rightKick, leftKick, grip, gripWeight);
    }

    void OnGUI()
    {
        GUILayout.BeginArea(new Rect(12, 12, 530, 100));
        GUILayout.BeginHorizontal();
        for (int i = 0; i < loadouts.Length; i++)
            if (GUILayout.Button(loadouts[i].character.characterName)) SelectCharacter(i);
        cycle = GUILayout.Toggle(cycle, "Loop");
        GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal();
        for (int i = 0; i < Poses.Length; i++)
        {
            GUI.enabled = i != 2 || loadouts[selected].character.animProfile.slide.IsValid;
            if (GUILayout.Button(Poses[i])) { cycle = false; SetPose(i); }
        }
        GUI.enabled = true;
        GUILayout.EndHorizontal();
        GUILayout.Label(loadouts[selected].character.characterName + "  /  " + Poses[stage]);
        GUILayout.EndArea();
    }
}
