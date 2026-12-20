using AtlasPay.Identity.Application.Observability;
using AtlasPay.Observability.Behaviors;
using AtlasPay.Identity.Application.Abstractions;
using AtlasPay.Identity.Application.Abstractions.Identity;
using AtlasPay.Identity.Application.Abstractions.Persistence;

namespace AtlasPay.Identity.Application.Features.Users.Commands.SendAccountActivation;

public sealed class SendAccountActivationHandler(
    CommandMetricsBehavior metrics,
    IUserReadRepository userReadRepository,
    IIdentityProvider identityProvider)
{
    public Task<bool> HandleAsync(
        SendAccountActivationCommand command,
        CancellationToken ct) =>
        metrics.ExecuteIdentityAsync(
            IdentityOperation.SendAccountActivation,
            (_, token) => ExecuteAsync(command, token),
            ct);

    private async Task<bool> ExecuteAsync(
        SendAccountActivationCommand command,
        CancellationToken ct)
    {
        var user = await userReadRepository.GetByCustomerIdAsync(
            command.CustomerId, ct);

        if (user is null)
            return false;

        await identityProvider.SendAccountActivationAsync(
            user.KeycloakUserId,
            ct);

        return true;
    }
}