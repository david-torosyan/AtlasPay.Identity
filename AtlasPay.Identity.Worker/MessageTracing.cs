using System.Diagnostics;
using System.Text;
using AtlasPay.Observability.Tracing;
using Confluent.Kafka;

namespace AtlasPay.Identity.Worker;

internal static class MessageTracing
{
    public static Activity? Start(string name, string? parent, string? state,
        ActivityKind kind = ActivityKind.Internal)
    {
        ActivityContext context = default;
        if (parent is { Length: 55 } && parent.StartsWith("00-", StringComparison.Ordinal))
            new TraceContext(parent, SafeState(state)).TryRestore(out context);

        return AtlasPayActivitySource.Source.StartActivity(name, kind, context);
    }

    private static string? SafeState(string? value) =>
        value is { Length: > 0 and <= 512 } && value.All(c => c is >= ' ' and <= '~')
            ? value : null;

    public static Activity? Produce(Headers headers, string name)
    {
        var span = AtlasPayActivitySource.Source.StartActivity(name, ActivityKind.Producer);
        span?.SetTag("messaging.system", "kafka");
        span?.SetTag("messaging.operation.type", "send");

        if (TraceContext.CaptureCurrent() is { } context)
        {
            headers.Add("traceparent", Encoding.ASCII.GetBytes(context.TraceParent));
            if (SafeState(context.TraceState) is { } state)
                headers.Add("tracestate", Encoding.ASCII.GetBytes(state));
        }

        return span;
    }
}
