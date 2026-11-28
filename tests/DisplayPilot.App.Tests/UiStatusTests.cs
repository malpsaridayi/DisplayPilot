using DisplayPilot.App;
using DisplayPilot.Windows;

namespace DisplayPilot.App.Tests;

[TestClass]
public class UiStatusTests
{
    [TestMethod]
    public void DisplaySuccessWithAudioFailureRemainsPartialSuccess()
    {
        var display = UiStatusCatalog.TransitionResult("Konsol Modu",
            new DisplayTransitionExecutionResult(DisplayTransitionOutcome.AppliedConfirmed, "verified"));

        var result = UiStatusCatalog.WithAudio(display, false, "TV ses çıkışı seçilemedi.");

        Assert.AreEqual(UiStatusKind.Partial, result.Kind);
        StringAssert.Contains(result.Message, "Konsol Modu etkinleştirildi");
        StringAssert.Contains(result.Message, "TV ses çıkışı seçilemedi");
    }

    [TestMethod]
    public void RollbackAndFailedRollbackHaveDistinctStates()
    {
        var rolledBack = UiStatusCatalog.TransitionResult("Masaüstü Modu",
            new DisplayTransitionExecutionResult(DisplayTransitionOutcome.RolledBack, "restored"));
        var failed = UiStatusCatalog.TransitionResult("Masaüstü Modu",
            new DisplayTransitionExecutionResult(DisplayTransitionOutcome.RecoveryFailed, "restore failed"));

        Assert.AreEqual(UiStatusKind.Recovery, rolledBack.Kind);
        Assert.AreEqual(UiStatusKind.Error, failed.Kind);
        Assert.AreNotEqual(rolledBack.Heading, failed.Heading);
    }
}
