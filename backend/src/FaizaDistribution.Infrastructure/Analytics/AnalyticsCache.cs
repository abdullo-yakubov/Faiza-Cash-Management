using System.Security.Cryptography;
using System.Text;
using FaizaDistribution.Application.Analytics;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace FaizaDistribution.Infrastructure.Analytics;

/// <summary>Analytics settings, section <c>Analytics</c>.</summary>
public sealed class AnalyticsSettings
{
    public const string SectionName = "Analytics";
    /// <summary>Seconds an analytics result is reused; 0 turns the cache off. Results carry <c>ComputedAt</c>.</summary>
    public int CacheSeconds { get; set; } = 60;
}

/// <summary>
/// Short-lived cache of read-only analytics results. The key is built from the CONTENT of the caller's scope
/// (cashboxes, branches, debt visibility) and the request parameters, never from the user alone, so two users share
/// an entry only when they would get exactly the same result. Concurrent identical requests run one computation.
/// </summary>
public sealed class AnalyticsCache(IMemoryCache cache, IOptions<AnalyticsSettings> options)
{
    private readonly TimeSpan lifetime = TimeSpan.FromSeconds(Math.Clamp(options.Value.CacheSeconds, 0, 3600));

    public bool Enabled => lifetime > TimeSpan.Zero;

    public static string ScopeKey(AnalyticsScope scope)
    {
        var text = string.Join(',', scope.Cashboxes.Order()) + "|" + (scope.Branches is null ? "*" : string.Join(',', scope.Branches.Order())) + "|" + scope.CanViewDebts;
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..32];
    }

    private static async Task<T> Invoke<T>(Func<CancellationToken, Task<T>> factory, CancellationToken ct) => await factory(ct);

    public async Task<T> GetOrAddAsync<T>(string key, Func<CancellationToken, Task<T>> factory, CancellationToken ct)
    {
        if (!Enabled) return await factory(ct);
        var entry = cache.GetOrCreate("analytics:" + key, e =>
        {
            e.AbsoluteExpirationRelativeToNow = lifetime;
            // The async wrapper turns a synchronous throw into a faulted task, so Lazy never caches an exception.
            return new Lazy<Task<T>>(() => Invoke(factory, ct), LazyThreadSafetyMode.ExecutionAndPublication);
        })!;
        try
        {
            return await entry.Value.WaitAsync(ct);
        }
        catch
        {
            // A failed or cancelled computation (for example, the request that started it was aborted) is not cached.
            if (entry.Value.IsFaulted || entry.Value.IsCanceled) cache.Remove("analytics:" + key);
            if (!ct.IsCancellationRequested && entry.Value.IsCanceled) return await factory(ct);
            throw;
        }
    }
}
