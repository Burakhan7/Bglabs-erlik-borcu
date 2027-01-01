using System.Collections;
using System.Collections.Concurrent;
using System.Globalization;
using Microsoft.Extensions.Logging;

namespace ErlikBorcu.Api.Tests.Privacy;

/// <summary>
/// Yapılandırılmış günlük yakalayıcı: her kaydın kategorisi, düzeyi, olay kimliği, biçimlenmiş iletisi, şablonu
/// (<c>{OriginalFormat}</c>), özellikleri, kapsam (scope) özellikleri ve istisna iletileri. Sunucu günlüğüne düşen bir
/// sayı bir gün istemciye ya da üçüncü bir tarafa gider; gizlilik taraması (F2-07) bunları okur.
/// </summary>
public sealed class LogCapture : ILoggerProvider, ISupportExternalScope
{
    private readonly ConcurrentQueue<LogRecord> _records = new();
    private IExternalScopeProvider _scopes = new LoggerExternalScopeProvider();

    public IReadOnlyList<LogRecord> Records => _records.ToArray();

    public ILogger CreateLogger(string categoryName) => new Logger(this, categoryName);

    public void SetScopeProvider(IExternalScopeProvider scopeProvider) => _scopes = scopeProvider;

    public void Dispose()
    {
    }

    private static string Format(object? value) => value switch
    {
        null => "",
        string s => s,
        IEnumerable items => string.Join(",", items.Cast<object?>().Select(Format)),
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString() ?? "",
    };

    private sealed class Logger(LogCapture owner, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => owner._scopes.Push(state);

        public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            var properties = new List<LogProperty>();
            if (state is IEnumerable<KeyValuePair<string, object?>> pairs)
            {
                properties.AddRange(pairs.Select(p => new LogProperty(p.Key, Format(p.Value))));
            }

            owner._scopes.ForEachScope((scope, list) =>
            {
                if (scope is IEnumerable<KeyValuePair<string, object?>> scopePairs)
                {
                    list.AddRange(scopePairs.Select(p => new LogProperty("scope." + p.Key, Format(p.Value))));
                }
                else
                {
                    list.Add(new LogProperty("scope", Format(scope)));
                }
            }, properties);

            var exceptions = new List<string>();
            for (var e = exception; e != null; e = e.InnerException)
            {
                exceptions.Add(e.GetType().FullName + ": " + e.Message);
            }

            owner._records.Enqueue(new LogRecord(category, logLevel, eventId.Id, eventId.Name, formatter(state, exception), properties, exceptions));
        }
    }
}

/// <summary>Bir günlük kaydı. <see cref="Template"/> yoksa (yapılandırılmamış kayıt) ileti tek özellik sayılır.</summary>
public sealed record LogRecord(string Category, LogLevel Level, int EventId, string? EventName, string Message,
    IReadOnlyList<LogProperty> Properties, IReadOnlyList<string> Exceptions)
{
    public string? Template => Properties.FirstOrDefault(p => p.Name == "{OriginalFormat}")?.Value;
}

public sealed record LogProperty(string Name, string Value);
