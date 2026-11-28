namespace DisplayPilot.Core;

public enum SafeTransitionOutcome { Confirmed, Rejected, RolledBack, RecoveryFailed }
public sealed record SafeTransitionResult(SafeTransitionOutcome Outcome, string Message);

// The host supplies native operations; tests use an in-memory implementation.
public interface ISafeTransitionSteps
{
    Task ValidateAsync(CancellationToken cancellationToken);
    Task ArmIndependentRecoveryAsync(CancellationToken cancellationToken);
    Task ApplyAsync();
    Task<bool> VerifyAsync();
    Task<bool> RequestUserConfirmationAsync(CancellationToken cancellationToken);
    Task CommitConfirmationAsync();
    Task<bool> RollbackAsync();
}

public sealed class SafeTransitionRunner
{
    public async Task<SafeTransitionResult> RunAsync(ISafeTransitionSteps steps,
        TimeSpan confirmationWindow, CancellationToken cancellationToken = default)
    {
        if (confirmationWindow <= TimeSpan.Zero || confirmationWindow > TimeSpan.FromSeconds(20))
            throw new ArgumentOutOfRangeException(nameof(confirmationWindow));
        return await RunCoreAsync(steps, confirmationWindow, cancellationToken);
    }

    public Task<SafeTransitionResult> RunVerifiedAsync(ISafeTransitionSteps steps,
        CancellationToken cancellationToken = default) =>
        RunCoreAsync(steps, null, cancellationToken);

    private static async Task<SafeTransitionResult> RunCoreAsync(ISafeTransitionSteps steps,
        TimeSpan? confirmationWindow, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(steps);
        bool recoveryArmed = false;
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            await steps.ValidateAsync(cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            await steps.ArmIndependentRecoveryAsync(cancellationToken);
            recoveryArmed = true;
            cancellationToken.ThrowIfCancellationRequested();
            await steps.ApplyAsync();
            if (!await steps.VerifyAsync())
                throw new InvalidOperationException("Post-apply verification failed.");
            if (confirmationWindow is { } window)
            {
                using var confirmationTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                confirmationTimeout.CancelAfter(window);
                bool confirmed;
                try
                {
                    confirmed = await steps.RequestUserConfirmationAsync(confirmationTimeout.Token)
                        .WaitAsync(confirmationTimeout.Token);
                }
                catch (OperationCanceledException) { confirmed = false; }
                if (!confirmed) throw new InvalidOperationException("User confirmation was not received in time.");
            }
            if (!await steps.VerifyAsync())
                throw new InvalidOperationException("Topology changed before saving.");
            await steps.CommitConfirmationAsync();
            return new(SafeTransitionOutcome.Confirmed, confirmationWindow is null
                ? "Configuration verified and saved." : "Configuration confirmed.");
        }
        catch (Exception ex)
        {
            if (!recoveryArmed) return new(SafeTransitionOutcome.Rejected, ex.Message);
            try
            {
                bool restored = await steps.RollbackAsync();
                return new(restored ? SafeTransitionOutcome.RolledBack : SafeTransitionOutcome.RecoveryFailed,
                    ex.Message + (restored ? " Previous topology restored." : " Rollback was not verified."));
            }
            catch (Exception rollbackError)
            {
                return new(SafeTransitionOutcome.RecoveryFailed,
                    ex.Message + " Rollback failed: " + rollbackError.Message);
            }
        }
    }
}
