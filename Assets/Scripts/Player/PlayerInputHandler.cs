using UnityEngine;
using UnityEngine.InputSystem;

public class PlayerInputHandler : MonoBehaviour
{
    [SerializeField] PlayerContext ctx;
    [Header("Chain Attack")]
    [SerializeField] SkillChainDef chainAttackDefinition;
    [Header("Melee Soft Target")]
    [SerializeField] float meleeSearchDistance = 4f;

    bool _chainConsumedInteractPress;
    bool _parryPressed;
    readonly bool[] _skillPressed = new bool[3];
    bool _aimHeld;
    bool _fireHeld;
    bool _aimPendingAfterMelee;
    bool _dashNeedsRelease;
    InputAction _dashAction;
    InputAction _crouchAction;
    PlayerComboGraphInputRouter _comboGraphInput;

    /// <summary>
    /// The chain the ChainReady [F] press would run. Exposed so the on-enemy prompt can ask whether
    /// that press would actually be accepted, instead of always advertising itself as available.
    /// </summary>
    public SkillChainDef ChainAttackDefinition => chainAttackDefinition;

    void Awake()
    {
        ResolveReferences();
    }

    void OnEnable()
    {
        ResolveReferences();
        _comboGraphInput = new PlayerComboGraphInputRouter(ctx, GetComponentInParent<PlayerInput>());
    }

    void OnDisable()
    {
        _comboGraphInput?.Dispose();
        _comboGraphInput = null;
        if (ctx?.MeleeController?.IsGraphActive == true) ctx.MeleeController.InterruptMelee();
        ctx?.movement?.CancelSprint();
        ctx?.movement?.ResetCrouchInput();
        _dashNeedsRelease = true;
        _chainConsumedInteractPress = false;
        _parryPressed = false;
        System.Array.Clear(_skillPressed, 0, _skillPressed.Length);
        _aimHeld = false;
        _fireHeld = false;
        _aimPendingAfterMelee = false;
        ctx?.WeaponSystem?.OnAim(false);
        ctx?.stateHub?.RequestCanceledFire();
    }

    void ResolveReferences()
    {
        if (!ctx)
            ctx = GetComponentInParent<PlayerContext>();

        ctx?.ResolveReferences();
        if (_dashAction == null)
        {
            var input = GetComponentInParent<PlayerInput>();
            if (input != null && input.actions != null)
                _dashAction = input.actions.FindAction("Dash", false);
        }
        if (_crouchAction == null)
        {
            var input = GetComponentInParent<PlayerInput>();
            if (input != null && input.actions != null)
                _crouchAction = input.actions.FindAction("Crouch", false);
        }
    }

    void Update()
    {
        _comboGraphInput?.Refresh();
        if (_crouchAction != null && _crouchAction.enabled && !_crouchAction.IsPressed())
            ctx?.movement?.SetCrouchHeld(false);
        // The key may have been released while this input component was disabled.
        if (_dashNeedsRelease && _dashAction != null && _dashAction.enabled && !_dashAction.IsPressed())
        {
            _dashNeedsRelease = false;
            ctx?.movement?.SetDashHeld(false);
        }
        UpdatePendingMeleeAim();
        // Un-aimed gunfire is valid only while sliding.
        if (_fireHeld && !_aimHeld && ctx?.stateHub?.DesiredFireHeld == true &&
            ctx.movement?.IsSliding != true)
            ctx.stateHub.RequestCanceledFire();
    }

    void UpdatePendingMeleeAim()
    {
        if (!_aimPendingAfterMelee) return;
        if (!_aimHeld || ctx == null || ctx.stateHub == null || ctx.WeaponSystem == null)
        {
            _aimPendingAfterMelee = false;
            return;
        }

        var decision = ctx.stateHub.GetAdmission(CharacterAction.Aim);
        if (!decision.Allowed)
        {
            // Only wait for melee; menus, stun and other control loss discard the request.
            bool meleeActive = ctx.MeleeController != null && ctx.MeleeController.IsMeleeActionActive ||
                ctx.AnimBrain != null && ctx.AnimBrain.IsMeleePlaybackActive;
            if (decision.Reason != ActionBlockReason.Busy || !meleeActive)
                _aimPendingAfterMelee = false;
            return;
        }

        _aimPendingAfterMelee = false;
        ctx.WeaponSystem.OnAim(true);
        if (_fireHeld && ctx.WeaponSystem.IsAiming)
            ctx.stateHub.RequestOnFire();
    }
   
    public void OnMove(InputAction.CallbackContext c)
    {
        if (RouteComboGraphInput(c)) { if (ctx != null) ctx.moveInput = Vector2.zero; return; }
        if (ctx == null) return;

        ctx.moveInput = c.ReadValue<Vector2>();

    }
    public void OnLook(InputAction.CallbackContext c)
    {
        if (ctx == null) return;

        ctx.lookInput = c.ReadValue<Vector2>();
    }
    public void OnDash(InputAction.CallbackContext c)
    {
        if (RouteComboGraphInput(c)) return;
        ResolveReferences();
        _dashAction = c.action;
        if (c.canceled)
        {
            _dashNeedsRelease = false;
            ctx?.movement?.SetDashHeld(false);
        }
        if (!c.performed || !c.ReadValueAsButton() || _dashNeedsRelease) return;
        if (ctx?.movement != null) ctx.movement.SetDashHeld(true);
        else ctx?.stateHub?.RequestOnDash();
    }

    public void OnAim(InputAction.CallbackContext c)
    {
        if (RouteComboGraphInput(c)) return;
        ResolveReferences();
        if (c.performed && isActiveAndEnabled)
        {
            _aimHeld = true;
            ctx?.WeaponSystem?.OnAim(true);
            _aimPendingAfterMelee = ctx != null && ctx.WeaponSystem != null && !ctx.WeaponSystem.IsAiming &&
                ctx.MeleeController != null && ctx.MeleeController.IsMeleeActionActive && ctx.stateHub != null &&
                ctx.stateHub.GetAdmission(CharacterAction.Aim).Reason == ActionBlockReason.Busy;
        }
        if (c.canceled)
        {
            _aimHeld = false;
            _aimPendingAfterMelee = false;
            ctx?.WeaponSystem?.OnAim(false);
            ctx?.stateHub?.RequestCanceledFire();
        }
        
    }

    public void OnCrouch(InputAction.CallbackContext c)
    {
        if (RouteComboGraphInput(c)) return;
        ResolveReferences();
        _crouchAction = c.action;
        if (c.canceled) ctx?.movement?.SetCrouchHeld(false);
        else if (c.performed && c.ReadValueAsButton()) ctx?.movement?.SetCrouchHeld(true);
    }

    public void OnMelee(InputAction.CallbackContext c)
    {
        if (RouteComboGraphInput(c)) return;
        ResolveReferences();
        if (!c.performed)
            return;

        RequestMeleePress(MeleeType.Heavy);
    }

    void RequestMeleePress(MeleeType meleeType)
    {
        if (ctx?.baseStats?.playerComboSkill != null) return;
        if (ctx == null || ctx.stateHub == null || !ctx.stateHub.CanStartMelee()) return;
        if (ctx.MeleeController != null && ctx.MeleeController.IsComboActive &&
            ctx.MeleeController.CurrentMeleeType != meleeType) return;
        // Buffered presses must not choose a new heading from the orbiting camera.
        if (ctx.MeleeController == null || !ctx.MeleeController.IsComboActive)
        {
            // Shared selection already owns search range/eligibility. Facing its committed
            // target must not silently fall back to camera yaw beyond the old 4 m assist range.
            float facingRange = ctx.Targeting != null ? 0f : meleeSearchDistance;
            if (ctx.movement != null)
                ctx.movement.PrepareMeleeFacing(facingRange);
            else
                ThirdPersonTargetingUtility.FacePlayerTowardSoftTarget(ctx, facingRange);
        }
        ctx.stateHub.RequestMeleePress(meleeType);
    }

    public void OnFire(InputAction.CallbackContext c)
    {
        if (RouteComboGraphInput(c)) return;
        ResolveReferences();

        if (c.performed && isActiveAndEnabled)
        {
            _fireHeld = true;
            // Keep the prefab's Shoot/OnFire binding; Slide permits firing without held Aim.
            if (_aimHeld)
            {
                ctx?.WeaponSystem?.OnAim(true);
                if (ctx?.WeaponSystem?.IsAiming == true)
                {
                    _aimPendingAfterMelee = false;
                    ctx?.stateHub?.RequestOnFire();
                }
            }
            else if (ctx?.movement?.IsSliding == true) ctx?.stateHub?.RequestOnFire();
            else RequestMeleePress(MeleeType.Light);
           
        }

        if (c.canceled)
        {
            _fireHeld = false;
            ctx?.stateHub?.RequestCanceledFire();
        }
    }

    public void OnInterrace(InputAction.CallbackContext c)
    {
        if (RouteComboGraphInput(c)) return;
        ResolveReferences();

        if (c.performed)
        {
            if (ctx?.partyCommand != null &&
                ctx.partyCommand.TryExecuteChainReadyChainAttack(chainAttackDefinition)
                    == PartyCommandController.ChainReadyInputResult.Consumed)
            {
                _chainConsumedInteractPress = true;
                return;
            }

            ctx?.Interactor?.InteractPressed();
        }

        if (c.canceled)
        {
            if (_chainConsumedInteractPress)
            {
                _chainConsumedInteractPress = false;
                return;
            }

            ctx?.Interactor?.InteractReleased();
        }
    }

    public void OnAllyHelperCall(InputAction.CallbackContext c)
    {
        if (RouteComboGraphInput(c)) return;
        if (!c.performed)
            return;

        ResolveReferences();
        if (ctx == null)
            return;

        if (ctx.partyCommand != null && ctx.partyCommand.HasPartyCommands)
        {
            ctx.partyCommand.TryExecuteSelectedPartyCommand();
            return;
        }

    }

    public void OnPartyCommandNext(InputAction.CallbackContext c)
    {
        if (RouteComboGraphInput(c)) return;
        ResolveReferences();
        if (c.performed && ctx?.partyCommand != null)
            ctx.partyCommand.SelectNextPartyCommand();
    }

    public void OnPartyCommandPrevious(InputAction.CallbackContext c)
    {
        if (RouteComboGraphInput(c)) return;
        ResolveReferences();
        if (c.performed && ctx?.partyCommand != null)
            ctx.partyCommand.SelectPreviousPartyCommand();
    }

    public void OnPartyCommandSlot1(InputAction.CallbackContext c)
    {
        if (RouteComboGraphInput(c)) return;
        ResolveReferences();
        if (c.performed && ctx?.partyCommand != null)
            ctx.partyCommand.TrySelectPartyCommandSlot(0);
    }

    public void OnPartyCommandSlot2(InputAction.CallbackContext c)
    {
        if (RouteComboGraphInput(c)) return;
        ResolveReferences();
        if (c.performed && ctx?.partyCommand != null)
            ctx.partyCommand.TrySelectPartyCommandSlot(1);
    }

    public void OnPartyCommandSlot3(InputAction.CallbackContext c)
    {
        if (RouteComboGraphInput(c)) return;
        ResolveReferences();
        if (c.performed && ctx?.partyCommand != null)
            ctx.partyCommand.TrySelectPartyCommandSlot(2);
    }

    public void OnPartyCommandSlot4(InputAction.CallbackContext c)
    {
        if (RouteComboGraphInput(c)) return;
        ResolveReferences();
        if (c.performed && ctx?.partyCommand != null)
            ctx.partyCommand.TrySelectPartyCommandSlot(3);
    }

    public void OnPartyFollowUpSlot1(InputAction.CallbackContext c)
    {
        TryConsumePartyFollowUp(c, ChainActorRole.PartySlot1);
    }

    public void OnPartyFollowUpSlot2(InputAction.CallbackContext c)
    {
        TryConsumePartyFollowUp(c, ChainActorRole.PartySlot2);
    }

    public void OnPartyFollowUpHelper(InputAction.CallbackContext c)
    {
        TryConsumePartyFollowUp(c, ChainActorRole.Helper);
    }

    void TryConsumePartyFollowUp(InputAction.CallbackContext context, ChainActorRole role)
    {
        if (RouteComboGraphInput(context)) return;
        if (!context.performed)
            return;

        ResolveReferences();
        PartyFollowUpOpportunityController controller = ctx?.partyFollowUpController;
        if (controller == null || !controller.TryGetOffer(role, out PartyFollowUpOfferViewData offer))
            return;

        controller.TryConsumeOffer(role, offer.OfferId, out _);
    }

    public void OnSkillSlot1(InputAction.CallbackContext c) => TryCastSkillSlot(c, 0);
    public void OnSkillSlot2(InputAction.CallbackContext c) => TryCastSkillSlot(c, 1);
    public void OnSkillSlot3(InputAction.CallbackContext c) => TryCastSkillSlot(c, 2);

    void TryCastSkillSlot(InputAction.CallbackContext c, int slotIndex)
    {
        if (RouteComboGraphInput(c)) return;
        if (c.canceled) { _skillPressed[slotIndex] = false; return; }
        if (!c.performed || _skillPressed[slotIndex] || !c.ReadValueAsButton()) return;
        _skillPressed[slotIndex] = true;
        ResolveReferences();
        if (ctx == null || ctx.stateHub == null || ctx.stateHub.GetActionFacts().UI != UIStateId.Normal ||
            GlobalTimeScaleManager.IsCurrentlyPaused) return;
        CharacteContext target = null;
        ctx?.Targeting?.TryGetTarget(out target);
        ctx?.SkillManager?.TryStartCastSlot(slotIndex, SkillTargetHandle.For(target));
    }

    public void OnInterruptionCommand(InputAction.CallbackContext c)
    {
        if (RouteComboGraphInput(c)) return;
        if (c.canceled) { _parryPressed = false; return; }
        if (!c.performed || _parryPressed || !c.ReadValueAsButton()) return;
        _parryPressed = true;
        ResolveReferences();
        if (ctx?.interruptionCommand != null)
            ctx.interruptionCommand.ParryBindingLabel = c.action.GetBindingDisplayString();
        if (GlobalTimeScaleManager.Instance.IsPaused) return;
        ctx?.interruptionCommand?.TryExecuteParryInput(c.time);
    }

    public void OnReload(InputAction.CallbackContext c)
    {
        if (RouteComboGraphInput(c)) return;
        if (!c.performed) return;
        ResolveReferences();
        ctx?.stateHub?.RequestReload();
    }

    public void OpenInventory(InputAction.CallbackContext c)
    {
        if (RouteComboGraphInput(c)) return;
        
        if (!c.performed) return;
        ResolveReferences();
        if (ctx?.playerUIContext?.inventoryUI == null)
            return;

        bool isOpen = ctx.playerUIContext.inventoryUI.activeSelf;
        ctx.CancelSprint();
        ctx.movement?.ResetCrouchInput();
        ctx.playerUIContext.inventoryUI.SetActive(!isOpen);

     
    
    }

    public void OpenChainSkill(InputAction.CallbackContext c)
    {
        if (RouteComboGraphInput(c)) return;
        if (!c.performed)
            return;

        ResolveReferences();
        if (ctx?.partyCommand == null)
            return;

        ctx.partyCommand.TryExecuteChainAttack(chainAttackDefinition);
    }

    bool RouteComboGraphInput(InputAction.CallbackContext callback) => _comboGraphInput?.Route(callback) == true;
}
