using System.Threading.RateLimiting;

namespace ErlikBorcu.Api.Auth;

/// <summary>
/// Sunucunun saatiyle (<see cref="TimeProvider"/>) işleyen sabit pencereli sınırlayıcı. .NET 8'in FixedWindowRateLimiter'ı
/// kendi iç zamanlayıcısını kullanır ve TimeProvider almaz; bu sınıf pencereyi saatten hesaplar: pencere numarası
/// <c>⌊şimdi / pencere⌋</c>, yani pencereler Unix zamanına hizalıdır ve yeni pencere ilk istekte başlar. Testler sahte
/// saati ilerleterek pencereyi gerçek beklemeden bitirir. Kuyruk yoktur (QueueLimit 0): izin yoksa istek hemen reddedilir.
/// </summary>
internal sealed class ClockWindowLimiter : RateLimiter
{
    private readonly object _gate = new();
    private readonly TimeProvider _time;
    private readonly int _permitLimit;
    private readonly long _windowTicks;
    private long _window = long.MinValue;
    private int _used;
    private long _lastUsedTicks;
    private long _successful;
    private long _failed;

    public ClockWindowLimiter(TimeProvider time, int permitLimit, TimeSpan window)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(permitLimit);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(window, TimeSpan.Zero);
        _time = time;
        _permitLimit = permitLimit;
        _windowTicks = window.Ticks;
        _lastUsedTicks = time.GetUtcNow().UtcTicks;
    }

    /// <summary>
    /// Bölümlü sınırlayıcı, boşta kalma süresi 10 saniyeyi geçen bölümü siler ve yerine boş pencereli yeni bir sınırlayıcı
    /// koyar (ASP.NET Core; gerçek zamanlı temizleyici). Bu yüzden içinde kullanılmış izin olan pencere boşta sayılmaz
    /// (<c>null</c>): sayılsaydı sınıra takılan IP 10 saniye bekleyip yeni pencere alırdı. Pencere bitince (izinler sıfırlanınca)
    /// süre son izinden sayılır ve bölüm silinebilir; yenisi aynı durumdan başlar.
    /// </summary>
    public override TimeSpan? IdleDuration
    {
        get
        {
            lock (_gate)
            {
                Roll();
                if (_used > 0)
                {
                    return null;
                }

                return TimeSpan.FromTicks(Math.Max(0, _time.GetUtcNow().UtcTicks - _lastUsedTicks));
            }
        }
    }

    public override RateLimiterStatistics? GetStatistics()
    {
        lock (_gate)
        {
            Roll();
            return new RateLimiterStatistics
            {
                CurrentAvailablePermits = _permitLimit - _used,
                CurrentQueuedCount = 0,
                TotalSuccessfulLeases = _successful,
                TotalFailedLeases = _failed,
            };
        }
    }

    protected override RateLimitLease AttemptAcquireCore(int permitCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(permitCount);
        if (permitCount > _permitLimit)
        {
            throw new ArgumentOutOfRangeException(nameof(permitCount), "İstenen izin pencere sınırını aşıyor.");
        }

        lock (_gate)
        {
            Roll();
            if (permitCount == 0)
            {
                return _used < _permitLimit ? Lease.Granted : Rejected();
            }

            if (_used + permitCount > _permitLimit)
            {
                _failed++;
                return Rejected();
            }

            _used += permitCount;
            _successful++;
            _lastUsedTicks = _time.GetUtcNow().UtcTicks;
            return Lease.Granted;
        }
    }

    protected override ValueTask<RateLimitLease> AcquireAsyncCore(int permitCount, CancellationToken cancellationToken) =>
        ValueTask.FromResult(AttemptAcquireCore(permitCount));

    /// <summary>Saat yeni bir pencereye geçtiyse sayaç sıfırlanır.</summary>
    private void Roll()
    {
        var window = _time.GetUtcNow().UtcTicks / _windowTicks;
        if (window != _window)
        {
            _window = window;
            _used = 0;
        }
    }

    /// <summary>Ret: bir sonraki pencereye kalan süre Retry-After meta verisinde.</summary>
    private Lease Rejected()
    {
        var retry = TimeSpan.FromTicks((_window + 1) * _windowTicks - _time.GetUtcNow().UtcTicks);
        return new Lease(false, retry);
    }

    private sealed class Lease : RateLimitLease
    {
        public static readonly Lease Granted = new(true, null);

        private readonly TimeSpan? _retryAfter;

        public Lease(bool acquired, TimeSpan? retryAfter)
        {
            IsAcquired = acquired;
            _retryAfter = retryAfter;
        }

        public override bool IsAcquired { get; }

        public override IEnumerable<string> MetadataNames => _retryAfter == null ? Array.Empty<string>() : new[] { MetadataName.RetryAfter.Name };

        public override bool TryGetMetadata(string metadataName, out object? metadata)
        {
            if (_retryAfter is { } retry && metadataName == MetadataName.RetryAfter.Name)
            {
                metadata = retry;
                return true;
            }

            metadata = null;
            return false;
        }
    }
}
