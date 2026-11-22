using UnityEngine;

public sealed partial class CharacterAnimBrain
{
    private sealed class Action_Empty : ActionState
    {
        private readonly CharacterAnimBrain owner;
        public Action_Empty(CharacterAnimBrain owner) => this.owner = owner;

        public override void OnEnterState()
        {
            owner.presentation.FadeOutActions();
        }

        public override void Update()
        {
            if (!owner.AnimProfile.useWeaponAimIK) return;
            var weapon = owner.ctx ? owner.ctx.WeaponSystem : null;
            owner.presentation.SetAimPose(weapon && weapon.IsAiming &&
                owner.CurrentAnimationMode == CharacterAnimationMode.Locomotion);
        }
    }
}
