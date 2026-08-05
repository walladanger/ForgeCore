using System.Diagnostics;

namespace ForgeCore.Server.Services;

public sealed class InferenceTelemetryService
{
    private static readonly TimeSpan Retention = TimeSpan.FromMinutes(10);
    private readonly object _gate = new();
    private readonly Queue<InferenceTelemetryEvent> _events = new();
    private int _activeRequests;

    public InferenceTelemetryScope Begin(string route, string runtimeName, string modelName, bool streaming)
    {
        Interlocked.Increment(ref _activeRequests);
        return new InferenceTelemetryScope(this, route, runtimeName, modelName, streaming);
    }

    public InferenceTelemetrySnapshot Snapshot()
    {
        lock (_gate)
        {
            Trim(DateTimeOffset.UtcNow);
            var events = _events.ToList();
            var completed = events.Count;
            var errors = events.Count(item => !item.Succeeded);
            var totalDurationSeconds = events.Sum(item => Math.Max(0.001, item.DurationMs / 1000.0));
            var completionTokens = events.Sum(item => item.CompletionTokens);
            var last = events.LastOrDefault();

            return new InferenceTelemetrySnapshot
            {
                ActiveRequests = Math.Max(0, Volatile.Read(ref _activeRequests)),
                RequestsPerMinute = completed / Math.Max(1.0, Retention.TotalMinutes),
                SuccessRate = completed == 0 ? 100 : 100.0 * (completed - errors) / completed,
                ErrorRate = completed == 0 ? 0 : 100.0 * errors / completed,
                AverageTimeToFirstTokenMs = Average(events.Where(item => item.TimeToFirstTokenMs > 0).Select(item => item.TimeToFirstTokenMs)),
                AverageLatencyMs = Average(events.Select(item => item.DurationMs)),
                OutputTokensPerSecond = totalDurationSeconds > 0 ? completionTokens / totalDurationSeconds : 0,
                PromptTokens = events.Sum(item => item.PromptTokens),
                CompletionTokens = completionTokens,
                TotalTokens = events.Sum(item => item.TotalTokens),
                LastStreaming = last?.Streaming ?? false,
                LastModel = last?.ModelName ?? "",
                LastRuntime = last?.RuntimeName ?? "",
                LastRequestUtc = last?.CompletedAtUtc,
                EstimatedCostUsd = events.Sum(item => item.EstimatedCostUsd),
                RecentRequestCount = completed,
                ErrorCount = errors
            };
        }
    }

    private void Complete(InferenceTelemetryEvent telemetryEvent)
    {
        Interlocked.Decrement(ref _activeRequests);
        lock (_gate)
        {
            _events.Enqueue(telemetryEvent);
            Trim(telemetryEvent.CompletedAtUtc);
        }
    }

    private void Trim(DateTimeOffset now)
    {
        while (_events.TryPeek(out var item) && now - item.CompletedAtUtc > Retention)
        {
            _events.Dequeue();
        }
    }

    private static double Average(IEnumerable<double> values)
    {
        var list = values.Where(value => !double.IsNaN(value) && !double.IsInfinity(value)).ToList();
        return list.Count == 0 ? 0 : list.Average();
    }

    public sealed class InferenceTelemetryScope : IDisposable
    {
        private readonly InferenceTelemetryService _owner;
        private readonly Stopwatch _stopwatch = Stopwatch.StartNew();
        private readonly string _route;
        private readonly string _runtimeName;
        private readonly string _modelName;
        private readonly bool _streaming;
        private bool _completed;
        private double _timeToFirstTokenMs;

        public InferenceTelemetryScope(
            InferenceTelemetryService owner,
            string route,
            string runtimeName,
            string modelName,
            bool streaming)
        {
            _owner = owner;
            _route = route;
            _runtimeName = runtimeName;
            _modelName = modelName;
            _streaming = streaming;
        }

        public void MarkFirstByte()
        {
            if (_timeToFirstTokenMs <= 0)
            {
                _timeToFirstTokenMs = _stopwatch.Elapsed.TotalMilliseconds;
            }
        }

        public void Complete(
            int statusCode,
            int promptTokens,
            int completionTokens,
            int totalTokens,
            double estimatedCostUsd)
        {
            if (_completed)
            {
                return;
            }

            _completed = true;
            _stopwatch.Stop();
            _owner.Complete(new InferenceTelemetryEvent
            {
                Route = _route,
                RuntimeName = _runtimeName,
                ModelName = _modelName,
                Streaming = _streaming,
                StatusCode = statusCode,
                Succeeded = statusCode is >= 200 and < 400,
                TimeToFirstTokenMs = _timeToFirstTokenMs,
                DurationMs = _stopwatch.Elapsed.TotalMilliseconds,
                PromptTokens = promptTokens,
                CompletionTokens = completionTokens,
                TotalTokens = totalTokens > 0 ? totalTokens : promptTokens + completionTokens,
                EstimatedCostUsd = estimatedCostUsd,
                CompletedAtUtc = DateTimeOffset.UtcNow
            });
        }

        public void Dispose()
        {
            if (!_completed)
            {
                Complete(599, 0, 0, 0, 0);
            }
        }
    }
}

public sealed class InferenceTelemetryEvent
{
    public string Route { get; set; } = "";
    public string RuntimeName { get; set; } = "";
    public string ModelName { get; set; } = "";
    public bool Streaming { get; set; }
    public int StatusCode { get; set; }
    public bool Succeeded { get; set; }
    public double TimeToFirstTokenMs { get; set; }
    public double DurationMs { get; set; }
    public int PromptTokens { get; set; }
    public int CompletionTokens { get; set; }
    public int TotalTokens { get; set; }
    public double EstimatedCostUsd { get; set; }
    public DateTimeOffset CompletedAtUtc { get; set; }
}

public sealed class InferenceTelemetrySnapshot
{
    public int ActiveRequests { get; set; }
    public double RequestsPerMinute { get; set; }
    public double SuccessRate { get; set; }
    public double ErrorRate { get; set; }
    public double AverageTimeToFirstTokenMs { get; set; }
    public double AverageLatencyMs { get; set; }
    public double OutputTokensPerSecond { get; set; }
    public int PromptTokens { get; set; }
    public int CompletionTokens { get; set; }
    public int TotalTokens { get; set; }
    public bool LastStreaming { get; set; }
    public string LastModel { get; set; } = "";
    public string LastRuntime { get; set; } = "";
    public DateTimeOffset? LastRequestUtc { get; set; }
    public double EstimatedCostUsd { get; set; }
    public int RecentRequestCount { get; set; }
    public int ErrorCount { get; set; }
}
