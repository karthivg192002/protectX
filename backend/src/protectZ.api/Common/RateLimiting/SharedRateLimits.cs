using System.Diagnostics;
using System.Threading.RateLimiting;
using StackExchange.Redis;

namespace protectZ.api.Common.RateLimiting;

/// <summary>
/// Makes the limiters of the API. With ConnectionStrings:Redis all instances count together; without it each process counts
/// for itself, so the effective limit grows with the number of instances. While Redis is away every process counts for
/// itself too: requests are neither refused nor unlimited.
/// </summary>
public sealed partial class SharedRateLimits : IAsyncDisposable
{
    private readonly Lazy<ConnectionMultiplexer>? _redis;
    private readonly ILogger<SharedRateLimits> _logger;
    private long _lastWarning;

    public SharedRateLimits(IConfiguration configuration, ILogger<SharedRateLimits> logger)
    {
        _logger = logger;
        if (configuration.GetConnectionString("Redis") is not { Length: > 0 } address) return;
        var options = ConfigurationOptions.Parse(address);
        // A limit must not cost more time than the request. It connects again in the background.
        (options.AbortOnConnectFail, options.ConnectTimeout, options.AsyncTimeout, options.ClientName) = (false, 1000, 500, "protectz-limits");
        options.BacklogPolicy = BacklogPolicy.FailFast;
        _redis = new(() => ConnectionMultiplexer.Connect(options));
    }

    /// <param name="name">What is limited, such as user. Part of the counter's name.</param>
    /// <param name="key">Whose requests are counted.</param>
    /// <param name="permits">Requests per minute.</param>
    public RateLimitPartition<TKey> PerMinute<TKey>(string name, TKey key, int permits) where TKey : notnull =>
        RateLimitPartition.Get(key, k => _redis is null ? Local(permits) : new RedisLimiter(this, $"limit:{name}:{k}", permits));

    private static FixedWindowRateLimiter Local(int permits) =>
        new(new FixedWindowRateLimiterOptions { PermitLimit = permits, Window = Window, QueueLimit = 0 });

    private static readonly TimeSpan Window = TimeSpan.FromMinutes(1);

    /// <returns>Requests in the running window, this one included, and how long the window still lasts. Null if Redis does not answer.</returns>
    private async ValueTask<(long Count, TimeSpan Left)?> CountAsync(string key)
    {
        // One script, so that a counter never stays without an end.
        const string Script = """
            local n = redis.call('INCR', KEYS[1])
            if n == 1 then redis.call('PEXPIRE', KEYS[1], ARGV[1]) end
            return { n, redis.call('PTTL', KEYS[1]) }
            """;
        try
        {
            var result = (RedisResult[])(await _redis!.Value.GetDatabase().ScriptEvaluateAsync(Script, [key], [(long)Window.TotalMilliseconds]))!;
            return ((long)result[0], TimeSpan.FromMilliseconds(Math.Max(1, (long)result[1])));
        }
        catch (Exception e) when (e is RedisException or TimeoutException)
        {
            var now = Stopwatch.GetTimestamp();
            var last = Interlocked.Read(ref _lastWarning);
            if ((last == 0 || Stopwatch.GetElapsedTime(last, now) > Window) && Interlocked.CompareExchange(ref _lastWarning, now, last) == last)
                LogUnavailable(e);
            return null;
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_redis is { IsValueCreated: true }) await _redis.Value.DisposeAsync();
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Redis is not available; each API process counts requests for itself")]
    private partial void LogUnavailable(Exception exception);

    private sealed class RedisLimiter(SharedRateLimits shared, string key, int permits) : RateLimiter
    {
        private readonly FixedWindowRateLimiter _fallback = Local(permits);
        private long _lastUse = Stopwatch.GetTimestamp();

        /// <summary>Lets the owner drop limiters of clients that have gone.</summary>
        public override TimeSpan? IdleDuration => Stopwatch.GetElapsedTime(Interlocked.Read(ref _lastUse));

        public override RateLimiterStatistics? GetStatistics() => null;

        /// <summary>Counting needs the network, so the synchronous way always refuses and callers go on to the asynchronous one.</summary>
        protected override RateLimitLease AttemptAcquireCore(int permitCount) => Lease.Refused;

        protected override async ValueTask<RateLimitLease> AcquireAsyncCore(int permitCount, CancellationToken cancellationToken)
        {
            Interlocked.Exchange(ref _lastUse, Stopwatch.GetTimestamp());
            if (await shared.CountAsync(key) is not { } used) return await _fallback.AcquireAsync(permitCount, cancellationToken);
            return used.Count <= permits ? Lease.Granted : new Lease(false, used.Left);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _fallback.Dispose();
            base.Dispose(disposing);
        }
    }

    private sealed class Lease(bool acquired, TimeSpan? retryAfter) : RateLimitLease
    {
        public static readonly Lease Granted = new(true, null);
        public static readonly Lease Refused = new(false, null);

        public override bool IsAcquired => acquired;
        public override IEnumerable<string> MetadataNames => retryAfter is null ? [] : [MetadataName.RetryAfter.Name];

        public override bool TryGetMetadata(string metadataName, out object? metadata)
        {
            metadata = metadataName == MetadataName.RetryAfter.Name ? retryAfter : null;
            return metadata is not null;
        }
    }
}
