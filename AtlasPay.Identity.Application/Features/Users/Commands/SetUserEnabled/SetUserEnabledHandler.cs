using AtlasPay.Identity.Application.Observability;
using AtlasPay.Observability.Behaviors;
using AtlasPay.Identity.Application.Abstractions.Identity;
using AtlasPay.Identity.Application.Abstractions.Persistence;

namespace AtlasPay.Identity.Application.Features.Users.Commands.SetUserEnabled;

public sealed class SetUserEnabledHandler(
    CommandMetricsBehavior metrics,
    IUserReadRepository userReadRepository,
    IIdentityProvider identityProvider)
{
    public Task<bool> HandleAsync(
        SetUserEnabledCommand command,
        CancellationToken ct) =>
        metrics.ExecuteIdentityAsync(
            IdentityOperation.SetUserEnabled,
            (_, token) => ExecuteAsync(command, token),
            ct);

    private async Task<bool> ExecuteAsync(
        SetUserEnabledCommand command,
        CancellationToken ct)
    {
        var user = await userReadRepository.GetByCustomerIdAsync(
            command.CustomerId, ct);

        if (user is null)
            return false;

        await identityProvider.SetUserEnabledAsync(
            user.KeycloakUserId,
            command.Enabled,
            ct);

        return true;
    }
}