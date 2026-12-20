using AtlasPay.Observability.Metrics;
using System.Diagnostics;
using Confluent.Kafka;

namespace AtlasPay.Identity.Worker.Kafka;

public sealed class KafkaProducer(
    IProducer<string, string> producer,
    WorkerMetrics metrics)
{
    public async Task PublishAsync(
        string topic,
        string key,
        string payload,
        CancellationToken ct)
    {
        var headers = new Headers();
        using var span = MessageTracing.Produce(headers, "kafka.publish");
        var started = Stopwatch.GetTimestamp();
        var outcome = KafkaOutcome.Error;
        try
        {
            var result = await producer.ProduceAsync(
                topic,
                new Message<string, string>
                {
                    Key = key,
                    Value = payload,
                    Headers = headers
                },
                ct);

            if (result.Status != PersistenceStatus.Persisted)
            {
                throw new KafkaException(
                    new Error(
                        ErrorCode.Local_Fail,
                        "Kafka did not confirm persistence."));
            }

            outcome = KafkaOutcome.Success;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            outcome = KafkaOutcome.Cancelled;
            throw;
        }
        finally
        {
            if (outcome == KafkaOutcome.Error)
                span?.SetStatus(ActivityStatusCode.Error);
            metrics.RecordKafka(outcome, Stopwatch.GetElapsedTime(started));
        }
    }
}