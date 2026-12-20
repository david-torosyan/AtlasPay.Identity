using AtlasPay.Observability.Tracing;
using System.Diagnostics;
using AtlasPay.Observability.Behaviors;
using AtlasPay.Observability.Metrics;

namespace AtlasPay.Identity.Application.Observability;

internal enum IdentityOperation
{
    RegisterUser,
    RevokeUserSessions,
    SendAccountActivation,
    SetUserEnabled
}

internal static class CommandExecution
{
    internal static async Task<T> ExecuteIdentityAsync<T>(
        this CommandMetricsBehavior metrics,
        IdentityOperation operation,
        Func<CommandExecutionState, CancellationToken, Task<T>> next,
        CancellationToken ct)
    {
        var state = new CommandExecutionState();
        using var span = AtlasPayActivitySource.Source.StartActivity($"identity.{operation}");
        try
        {
            var result = await metrics.ExecuteAsync(
                operation,
                token => next(state, token),
                classifyException: state.Classify,
                classifyResult: result => result is false ? CommandOutcome.Rejected : state.Outcome,
                ct: ct);
            var outcome = result is false ? CommandOutcome.Rejected : state.Outcome;
            span?.SetTag("atlaspay.outcome", outcome.ToString());
            if (outcome == CommandOutcome.Rejected)
                span?.SetStatus(ActivityStatusCode.Error);
            return result;
        }
        catch (Exception ex)
        {
            var outcome = state.Classify(ex);
            span?.SetTag("atlaspay.outcome", outcome.ToString());
            if (outcome != CommandOutcome.Cancelled)
                span?.SetStatus(ActivityStatusCode.Error);
            throw;
        }
    }
}

internal sealed class CommandExecutionState
{
    internal CommandOutcome Outcome { get; set; } = CommandOutcome.Success;
    private Exception? _rejection;

    internal InvalidOperationException Reject(string message)
    {
        var exception = new InvalidOperationException(message);
        _rejection = exception;
        return exception;
    }

    internal CommandOutcome Classify(Exception exception) => exception switch
    {
        OperationCanceledException => CommandOutcome.Cancelled,
        ArgumentException or KeyNotFoundException or UnauthorizedAccessException => CommandOutcome.Rejected,
        _ when exception == _rejection => CommandOutcome.Rejected,
        _ => CommandOutcome.Error
    };
}
