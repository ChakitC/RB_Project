using UnityEngine;

[DefaultExecutionOrder(-200)]
public class PlayerContext : CharacteContext
{
    public static PlayerContext Instance { get; private set; }
    [Header("Modules")]
    public PlayerUIContext playerUIContext;

    [Header("Modules")]
    public PlayerMovementCC movement;
    public PlayerInputHandler inputHandler;
    public PlayerInterruptionController interruptionController;
    public AllyHelperManager allyHelper;
    public FieldAllyManager fieldAllyManager;
    public PartyFormationController partyFormation;
    public ChainAttackCoordinator chainAttackCoordinator;
    [UnityEngine.Serialization.FormerlySerializedAs("partyComboController")]
    public PartyFollowUpOpportunityController partyFollowUpController;
    [UnityEngine.Serialization.FormerlySerializedAs("partyComboExecutor")]
    public PartyFollowUpSkillExecutor partyFollowUpExecutor;
    public PartyCommandController partyCommand;
    public InterruptionCommandController interruptionCommand;
    public ThirdPersonAimController thirdPersonAim;
    public PlayerTargetingController Targeting;

    [Header("Inventory")]
    public PlayerInventory inventory;

    [Header("Aim Target Reference")]
    public Transform aimTarget;

    public override bool UsesWorldSlow => false;
    public override bool IsSprinting => movement != null && movement.IsSprinting;
    public override void CancelSprint() => movement?.CancelSprint();
    public override bool IsCrouching => movement != null && movement.IsCrouching;
    public override bool IsSliding => movement != null && movement.IsSliding;
    public override void CancelSlide() => movement?.CancelSlide();
    public override bool CanStandForDash() => movement == null || movement.CanStandForDash();
    public override void PrepareForAcceptedDash() => movement?.PrepareForAcceptedDash();
    public override AITargetIdentity TargetIdentity => AITargetIdentity.Player;

    void Awake()
    {
        Instance = this;
        ResolveReferences();
        PrepareRuntimeModules();
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    void Start()
    {
        UIMunuBar ui = UnityEngine.Object.FindAnyObjectByType<UIMunuBar>(FindObjectsInactive.Include);
        if (ui != null)
            ui.SetContext(this);
    }

    public override void ResolveReferences()
    {
        base.ResolveReferences();

        if (playerUIContext == null)
            playerUIContext = ResolveActorComponent(playerUIContext);

        if (allyHelper == null)
            allyHelper = ResolveActorComponent(allyHelper);

        if (fieldAllyManager == null)
            fieldAllyManager = ResolveActorComponent(fieldAllyManager);

        if (partyFormation == null)
            partyFormation = ResolveActorComponent(partyFormation);

        if (chainAttackCoordinator == null)
            chainAttackCoordinator = ResolveActorComponent(chainAttackCoordinator);

        if (partyFollowUpController == null)
            partyFollowUpController = ResolveActorComponent(partyFollowUpController);

        if (partyFollowUpExecutor == null)
            partyFollowUpExecutor = ResolveActorComponent(partyFollowUpExecutor);

        if (partyCommand == null)
            partyCommand = ResolveActorComponent(partyCommand);

        if (interruptionCommand == null)
            interruptionCommand = ResolveActorComponent(interruptionCommand);

        if (movement == null)
            movement = ResolveActorComponent(movement);

        if (inputHandler == null)
            inputHandler = ResolveActorComponent(inputHandler);

        if (interruptionController == null)
            interruptionController = ResolveActorComponent(interruptionController);

        if (inventory == null)
            inventory = ResolveActorComponent(inventory);

        if (thirdPersonAim == null)
            thirdPersonAim = ResolveActorComponent(thirdPersonAim);

        if (Targeting == null)
            Targeting = ResolveActorComponent(Targeting);

        if (Application.isPlaying && thirdPersonAim == null)
            thirdPersonAim = gameObject.AddComponent<ThirdPersonAimController>();

        if (WeaponAim == null) WeaponAim = thirdPersonAim;

        if (Application.isPlaying && Targeting == null)
            Targeting = gameObject.AddComponent<PlayerTargetingController>();
    }
}
