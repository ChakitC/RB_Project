using System;
using System.Collections;
using UnityEngine.TestTools;

public sealed class PlayerNormalAttackTests
{
    object activeFixture;

    // Unity can abort a nested IEnumerator without disposing the outer iterator's finally.
    [NUnit.Framework.TearDown]
    public void Cleanup()
    {
        var fixture = activeFixture;
        activeFixture = null;
        fixture?.GetType().GetMethod("TearDown").Invoke(fixture, null);
    }

    [UnityTest] public IEnumerator RectorHeavyOpensOnPointBlankSelfGuard() => Run("RectorHeavyOpensOnPointBlankSelfGuard");
    [UnityTest] public IEnumerator RectorHeavyKnockbackDuringRomaHitOneFront() => Run("RectorHeavyKnockbackDuringRomaHitOne", 0f);
    [UnityTest] public IEnumerator RectorHeavyKnockbackDuringRomaHitOneOffset() => Run("RectorHeavyKnockbackDuringRomaHitOne", -.45f);
    [UnityTest, NUnit.Framework.Category("MeleeApproach")] public IEnumerator MeleeCollisionIgnoresCharactersUntilCompletion() => Run("MeleeCollisionPolicy", true, true);
    [UnityTest, NUnit.Framework.Category("MeleeApproach")] public IEnumerator MeleeCollisionIgnoresCharactersUntilInterrupt() => Run("MeleeCollisionPolicy", true, false);
    [UnityTest, NUnit.Framework.Category("MeleeApproach")] public IEnumerator MeleeCollisionCanKeepCharacterBlocking() => Run("MeleeCollisionPolicy", false, false);
    [UnityTest] public IEnumerator RomaAirborneMeleeIgnoresGrs02Body() => Run("RomaAirborneMeleeIgnoresGrs02Body");
    [UnityTest] public IEnumerator RomaAirborneMeleeBlocksGrs02Body() => Run("RomaAirborneMeleeBlocksGrs02Body");
    [UnityTest] public IEnumerator RomaAirborneWallBlocksGrs02Push() => Run("RomaAirborneWallBlocksGrs02Push");
    [UnityTest] public IEnumerator PlayerParryWindowSuccess() => Run("PlayerParryWindow", "Success");
    [UnityTest] public IEnumerator PlayerParryWindowRequiresInput() => Run("PlayerParryWindow", "NoInput");
    [UnityTest] public IEnumerator PlayerParryWindowTap() => Run("PlayerParryWindow", "Tap");
    [UnityTest] public IEnumerator PlayerParryWindowEarlyHeld() => Run("PlayerParryWindow", "EarlyHeld");
    [UnityTest] public IEnumerator PlayerParryWindowPreservesContinueOutcome() => Run("PlayerParryWindow", "Continue");
    [UnityTest] public IEnumerator PlayerParryWindowThirdImpact() => Run("PlayerParryWindow", "ThirdImpact");
    [UnityTest] public IEnumerator PlayerParryWindowRequiresEnemyWindow() => Run("PlayerParryWindow", "EnemyClosed");
    [UnityTest] public IEnumerator PlayerParryWindowRequiresParryableEnemy() => Run("PlayerParryWindow", "EnemyDisabled");
    [UnityTest] public IEnumerator PlayerParryWindowNoThreat() => Run("PlayerParryWindow", "NoThreat");
    [UnityTest] public IEnumerator PlayerParryWindowCancel() => Run("PlayerParryWindow", "Cancel");
    [UnityTest] public IEnumerator PlayerParryWindowDisabled() => Run("PlayerParryWindow", "Disabled");
    [UnityTest] public IEnumerator PlayerParryWindowOutside() => Run("PlayerParryWindow", "Outside");
    [UnityTest] public IEnumerator PlayerParryWindowObstructed() => Run("PlayerParryWindow", "Obstructed");
    [UnityTest] public IEnumerator PlayerParryWindowMenu() => Run("PlayerParryWindow", "Menu");
    [UnityTest] public IEnumerator PlayerParryWindowMissingProfile() => Run("PlayerParryWindow", "MissingProfile");
    [UnityTest] public IEnumerator HitLagRequiresSuccessfulDamageOncePerActivation()
    {
        var type = Type.GetType("MeleeSkillIntegrationTests, Assembly-CSharp-Editor", true);
        var fixture = Activator.CreateInstance(type);
        try { type.GetMethod("HitLagRequiresSuccessfulDamageOncePerActivation").Invoke(fixture, null); }
        finally { type.GetMethod("Cleanup").Invoke(fixture, null); }
        yield break;
    }

    [UnityTest] public IEnumerator HitLagKeepsCameraShakeRealTime()
    {
        var type = Type.GetType("MeleeSkillIntegrationTests, Assembly-CSharp-Editor", true);
        var fixture = Activator.CreateInstance(type);
        try { yield return (IEnumerator)type.GetMethod("HitLagKeepsCameraShakeRealTime").Invoke(fixture, null); }
        finally { type.GetMethod("Cleanup").Invoke(fixture, null); }
    }
    [UnityTest] public IEnumerator PerHitCameraShake()
    {
        var type = Type.GetType("MeleeSkillIntegrationTests, Assembly-CSharp-Editor", true);
        var fixture = Activator.CreateInstance(type);
        try { type.GetMethod("CameraShakeRequiresDamageAndUsesEachHitStrength").Invoke(fixture, new object[] { .5f }); }
        finally { type.GetMethod("Cleanup").Invoke(fixture, null); }
        yield break;
    }

    [UnityTest] public IEnumerator ClicksAdvanceCombo() => Run("ClicksAdvanceCombo");
    [UnityTest] public IEnumerator HoldingDoesNotQueueAnotherStep() => Run("HoldingDoesNotQueueAnotherStep");
    [UnityTest] public IEnumerator RapidClicksWaitForFullActions() => Run("RapidClicksRespectFullActions", false);
    [UnityTest] public IEnumerator BurstQueuesOnlyOneFollowingAction() => Run("RapidClicksRespectFullActions", true);
    [UnityTest] public IEnumerator RomaFourActionCombo() => Run("RomaFourActionCombo");
    [UnityTest, NUnit.Framework.Category("MeleeApproach")] public IEnumerator RomaVfxFollowsAssistOnSpawnFrame() => Run("MeleeVfxFollowsAssistOnSpawnFrame");
    [UnityTest, NUnit.Framework.Category("MeleeApproach")] public IEnumerator RomaStopDistanceNestedBody() => Run("MeleeRootMotionStopContract", false);
    [UnityTest, NUnit.Framework.Category("MeleeApproach")] public IEnumerator RomaStopDistanceControllerBody() => Run("MeleeRootMotionStopContract", true);
    [UnityTest, NUnit.Framework.Category("MeleeApproach")] public IEnumerator RomaCloseFacingDoesNotReverse() => Run("MeleeCloseFacingDoesNotReverse");
    [UnityTest, NUnit.Framework.Category("MeleeApproach")] public IEnumerator RomaStopDistancePointBlankCombo() => Run("MeleeRootMotionStopsDuringWholeCombo", .85f);
    [UnityTest, NUnit.Framework.Category("MeleeApproach")] public IEnumerator RomaStopDistanceApproachingCombo() => Run("MeleeRootMotionStopsDuringWholeCombo", 2.5f);
    [UnityTest, NUnit.Framework.Category("MeleeApproach")] public IEnumerator RomaAssistsEachAcceptedAction() => Run("MeleeStepAssist");
    [UnityTest, NUnit.Framework.Category("MeleeApproach")] public IEnumerator RomaApproachesDuringPlayback() => Run("MeleeAssistDuringPlayback");
    [UnityTest, NUnit.Framework.Category("MeleeApproach")] public IEnumerator RomaAssistDoesNotChaseOrRetarget() => Run("MeleeAssistLimits", "Retreat");
    [UnityTest, NUnit.Framework.Category("MeleeApproach")] public IEnumerator RomaAssistStopsAtWalls() => Run("MeleeAssistLimits", "Wall");
    [UnityTest, NUnit.Framework.Category("MeleeApproach")] public IEnumerator RomaAssistStopsOnInterrupt() => Run("MeleeAssistLimits", "Interrupt");
    [UnityTest, NUnit.Framework.Category("MeleeApproach")] public IEnumerator RomaAssistStopsOnTargetLoss() => Run("MeleeAssistLimits", "Lost");
    [UnityTest, NUnit.Framework.Category("MeleeApproach")] public IEnumerator RomaAssistSkipsFarTargets() => Run("MeleeAssistLimits", "Far");
    [UnityTest, NUnit.Framework.Category("MeleeApproach")] public IEnumerator RomaAssistSkipsTargetsInRange() => Run("MeleeAssistLimits", "Close");
    [UnityTest] public IEnumerator RomaAction1ReturnsAboveFloor() => Run("RomaReturnsToIdleWithoutSinking", 1);
    [UnityTest] public IEnumerator RomaAction2ReturnsAboveFloor() => Run("RomaReturnsToIdleWithoutSinking", 2);
    [UnityTest] public IEnumerator RomaAction3ReturnsAboveFloor() => Run("RomaReturnsToIdleWithoutSinking", 3);
    [UnityTest] public IEnumerator AimShootsAndReleaseStopsFire() => Run("AimShootsAndReleaseStopsFire");
    [UnityTest] public IEnumerator DisabledInputClearsShooting() => Run("DisabledInputClearsShooting");
    [UnityTest] public IEnumerator BlockedAimDoesNotQueueHipFire() => Run("BlockedAimDoesNotQueueHipFire");
    [UnityTest] public IEnumerator HeldAimStartsAfterLightCombo() => Run("HeldAimStartsAfterMelee", false);
    [UnityTest] public IEnumerator HeldAimStartsAfterHeavyMelee() => Run("HeldAimStartsAfterMelee", true);
    [UnityTest] public IEnumerator HeldAimAndFireStartAfterLightCombo() => Run("HeldAimAndFireStartAfterMelee", "Light");
    [UnityTest] public IEnumerator HeldAimAndFireStartAfterHeavyMelee() => Run("HeldAimAndFireStartAfterMelee", "Heavy");
    [UnityTest] public IEnumerator HoldingFireBeforeAimShootsAfterCombo() => Run("HeldAimAndFireStartAfterMelee", "FireBeforeAim");
    [UnityTest] public IEnumerator SlideFireStopsWithoutAimOnExit() => Run("SlideFireUsesMouseInput", false);
    [UnityTest] public IEnumerator SlideFireContinuesWithAimOnExit() => Run("SlideFireUsesMouseInput", true);
    [UnityTest] public IEnumerator ReleasingAimCancelsPendingMeleeAim() => Run("PendingMeleeAimIsCanceled", "Release");
    [UnityTest] public IEnumerator DisablingInputCancelsPendingMeleeAim() => Run("PendingMeleeAimIsCanceled", "Disable");
    [UnityTest] public IEnumerator OpeningMenuCancelsPendingMeleeAim() => Run("PendingMeleeAimIsCanceled", "Menu");
    [UnityTest] public IEnumerator StunCancelsPendingMeleeAim() => Run("PendingMeleeAimIsCanceled", "Stun");
    [UnityTest] public IEnumerator MenuAndStunBlockAttack() => Run("MenuAndStunBlockAttack");
    [UnityTest] public IEnumerator HeavyRemainsOnE() => Run("HeavyRemainsOnE");
    [UnityTest] public IEnumerator SoftTargetRoot() => Run("SoftTarget", "Root");
    [UnityTest] public IEnumerator SoftTargetNested() => Run("SoftTarget", "Nested");
    [UnityTest] public IEnumerator SoftTargetOutOfRange() => Run("SoftTarget", "Range");
    [UnityTest] public IEnumerator SoftTargetBehindWall() => Run("SoftTarget", "Wall");
    [UnityTest, NUnit.Framework.Category("MeleeApproach")] public IEnumerator LightFacesOriginalTarget() => Run("MeleeFacingTracksOriginalTarget", false);
    [UnityTest, NUnit.Framework.Category("MeleeApproach")] public IEnumerator HeavyFacesOriginalTarget() => Run("MeleeFacingTracksOriginalTarget", true);
    [UnityTest] public IEnumerator NoTargetKeepsMeleeHeading() => Run("MeleeFacingWithoutTarget");
    [UnityTest] public IEnumerator DeadTargetKeepsMeleeHeading() => Run("MeleeFacingLosesTarget", "Dead");
    [UnityTest] public IEnumerator DisabledTargetKeepsMeleeHeading() => Run("MeleeFacingLosesTarget", "Disabled");
    [UnityTest] public IEnumerator DestroyedTargetCannotRetargetCombo() => Run("MeleeFacingLosesTarget", "Destroyed");
    [UnityTest, NUnit.Framework.Category("MeleeApproach")] public IEnumerator SameTargetThroughThreeActions() => Run("SameTargetThroughThreeActions");
    [UnityTest] public IEnumerator ComboTargetSurvivesCameraGap() => Run("ComboTargetSurvivesCameraGap");
    [UnityTest] public IEnumerator NearestTargetAroundPlayer() => Run("NearestTargetAroundPlayer");
    [UnityTest] public IEnumerator AimChangesTargetSelectionMode() => Run("AimChangesTargetSelectionMode");
    [UnityTest] public IEnumerator NearestTargetChangesWithDistance() => Run("NearestTargetChangesWithDistance");
    [UnityTest] public IEnumerator NearestTargetIgnoresDead() => Run("NearestTargetEligibility", "Dead");
    [UnityTest] public IEnumerator NearestTargetIgnoresWalls() => Run("NearestTargetEligibility", "Wall");
    [UnityTest] public IEnumerator NearestTargetRespectsRange() => Run("NearestTargetEligibility", "Range");

    IEnumerator Run(string method, params object[] arguments)
    {
        var type = Type.GetType("PlayerNormalAttackTestFixture, Assembly-CSharp-Editor", true);
        var fixture = Activator.CreateInstance(type);
        activeFixture = fixture;
        try { yield return (IEnumerator)type.GetMethod(method).Invoke(fixture, arguments); }
        finally { Cleanup(); }
    }
}
