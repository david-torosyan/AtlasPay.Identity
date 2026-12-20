using AtlasPay.Observability.Tracing;
using AtlasPay.Identity.Application.Abstractions.Persistence;
using AtlasPay.Identity.Domain.Entities;

namespace AtlasPay.Identity.Infrastructure.Persistence.Repositories;

public sealed class OutboxRepository(IdentityDbContext dbContext)
    : IOutboxRepository
{
    public void Add(OutboxMessage message)
    {
        var context = TraceContext.CaptureCurrent();
        message.SetTraceContext(context?.TraceParent, context?.TraceState);
        dbContext.OutboxMessages.Add(message);
    }
}