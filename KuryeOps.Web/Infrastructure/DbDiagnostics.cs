using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace KuryeOps.Web.Infrastructure;

/// <summary>
/// Veritabanı tanılama: eşikten (varsayılan 200 ms) uzun süren her komut uyarı olarak günlüğe yazılır; istek başına komut
/// sayısı ve toplam süre tutulur (N+1 aramak için). Development'ta yanıta X-Db-Queries / X-Db-Ms başlıkları eklenir.
/// SQL metni parametre adlarıyla yazılır, değerler yazılmaz (EF hassas veri günlüğü kapalı).
/// </summary>
public sealed class SlowQueryInterceptor(ILogger<SlowQueryInterceptor> logger, IHttpContextAccessor http, TimeSpan threshold) : DbCommandInterceptor
{
    public const string CountKey = "kuryeops.db.count";
    public const string ElapsedKey = "kuryeops.db.ms";
    private const int MaxSqlLength = 600;

    public TimeSpan Threshold => threshold;

    public override DbDataReader ReaderExecuted(DbCommand command, CommandExecutedEventData eventData, DbDataReader result)
    { Record(command, eventData.Duration); return result; }

    public override ValueTask<DbDataReader> ReaderExecutedAsync(DbCommand command, CommandExecutedEventData eventData, DbDataReader result, CancellationToken cancellationToken = default)
    { Record(command, eventData.Duration); return ValueTask.FromResult(result); }

    public override int NonQueryExecuted(DbCommand command, CommandExecutedEventData eventData, int result)
    { Record(command, eventData.Duration); return result; }

    public override ValueTask<int> NonQueryExecutedAsync(DbCommand command, CommandExecutedEventData eventData, int result, CancellationToken cancellationToken = default)
    { Record(command, eventData.Duration); return ValueTask.FromResult(result); }

    public override object? ScalarExecuted(DbCommand command, CommandExecutedEventData eventData, object? result)
    { Record(command, eventData.Duration); return result; }

    public override ValueTask<object?> ScalarExecutedAsync(DbCommand command, CommandExecutedEventData eventData, object? result, CancellationToken cancellationToken = default)
    { Record(command, eventData.Duration); return ValueTask.FromResult(result); }

    /// <summary>Testlerden de çağrılır: süreyi isteğe ekler, eşiği aşarsa uyarı yazar. Uyarı yazıldıysa true.</summary>
    public bool Record(DbCommand? command, TimeSpan duration) => Record(command?.CommandText, duration);

    public bool Record(string? sql, TimeSpan duration)
    {
        if (http.HttpContext is { } ctx)
        {
            ctx.Items[CountKey] = (ctx.Items[CountKey] as int? ?? 0) + 1;
            ctx.Items[ElapsedKey] = (ctx.Items[ElapsedKey] as double? ?? 0) + duration.TotalMilliseconds;
        }
        if (duration < threshold) return false;
        var text = sql ?? "";
        if (text.Length > MaxSqlLength) text = text[..MaxSqlLength] + " …";
        logger.LogWarning("Yavaş sorgu: {Ms:0} ms (eşik {Threshold:0} ms), istek {Path}. SQL: {Sql}",
            duration.TotalMilliseconds, threshold.TotalMilliseconds, http.HttpContext?.Request.Path.Value ?? "-", text);
        return true;
    }
}

public static class DbDiagnosticsExtensions
{
    public const string Section = "Performance:SlowQueryMs";
    public const int DefaultSlowQueryMs = 200;

    public static IServiceCollection AddKuryeOpsDbDiagnostics(this IServiceCollection services, IConfiguration config) =>
        services.AddSingleton(sp => new SlowQueryInterceptor(
            sp.GetRequiredService<ILogger<SlowQueryInterceptor>>(), sp.GetRequiredService<IHttpContextAccessor>(),
            TimeSpan.FromMilliseconds(config.GetValue(Section, DefaultSlowQueryMs))));

    /// <summary>Yalnızca Development: yanıta istek başına sorgu sayısı ve toplam veritabanı süresi.</summary>
    public static IApplicationBuilder UseKuryeOpsDbHeaders(this IApplicationBuilder app) =>
        app.Use(async (ctx, next) =>
        {
            ctx.Response.OnStarting(() =>
            {
                if (ctx.Items[SlowQueryInterceptor.CountKey] is int n)
                {
                    ctx.Response.Headers["X-Db-Queries"] = n.ToString();
                    ctx.Response.Headers["X-Db-Ms"] = ((ctx.Items[SlowQueryInterceptor.ElapsedKey] as double?) ?? 0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
                }
                return Task.CompletedTask;
            });
            await next();
        });
}
