using System.Net.Http.Headers;
using System.Text;
using KuryeOps.Web.Data;
using Microsoft.EntityFrameworkCore;
using KuryeOps.Web.Services.Freight;

namespace KuryeOps.Web.Services.Webhooks;

/// <summary>
/// Kuyruktaki webhook'ları gönderir. İlk deneme hemen; başarısızsa 5 sn, 30 sn ve 2 dk sonra
/// yeniden denenir, sonra bırakılır (NextAttemptAt = null). Hata hiçbir zaman dışarı taşmaz.
/// </summary>
public sealed class WebhookSenderService(
    IServiceScopeFactory scopes,
    IHttpClientFactory http,
    TimeProvider clock,
    ILogger<WebhookSenderService> logger) : BackgroundService
{
    public const string HttpClientName = "webhooks";
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    /// <summary>n. başarısız denemeden sonraki bekleme.</summary>
    public static readonly TimeSpan[] Backoff = [TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(2)];

    /// <summary>İlk deneme + yeniden denemeler.</summary>
    public static int MaxAttempts => Backoff.Length + 1;

    private const int BatchSize = 20;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(2));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try { await RunOnceAsync(stoppingToken); }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Webhook gönderim turu başarısız.");
            }
        }
    }

    /// <summary>Vakti gelmiş bekleyen gönderimleri bir kez dener.</summary>
    public async Task RunOnceAsync(CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<KuryeOpsDbContext>();
        var now = TrTime.Now(clock);

        var due = await db.WebhookDeliveries
            .Include(d => d.WebhookEndpoint)
            .Where(d => !d.Success && d.NextAttemptAt != null && d.NextAttemptAt <= now)
            .OrderBy(d => d.NextAttemptAt).ThenBy(d => d.WebhookDeliveryId)
            .Take(BatchSize)
            .ToListAsync(ct);

        foreach (var delivery in due)
        {
            var endpoint = delivery.WebhookEndpoint;
            if (!endpoint.IsActive)
            {
                delivery.NextAttemptAt = null;
                delivery.LastError = "Webhook adresi devre dışı bırakıldı.";
                continue;
            }

            int? status = null;
            string? error = null;
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, endpoint.Url)
                {
                    Content = new StringContent(delivery.Payload, Encoding.UTF8, "application/json")
                };
                request.Headers.Add(WebhookDispatcher.SignatureHeader, WebhookDispatcher.Sign(endpoint.Secret, delivery.Payload));
                request.Headers.Add("X-KuryeOps-Event", delivery.EventType);
                request.Headers.Add("X-KuryeOps-Delivery", delivery.WebhookDeliveryId.ToString());
                request.Headers.UserAgent.Add(new ProductInfoHeaderValue("KuryeOps-Webhook", "1.0"));

                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                timeout.CancelAfter(Timeout);
                using var response = await http.CreateClient(HttpClientName).SendAsync(request, timeout.Token);
                status = (int)response.StatusCode;
                if (!response.IsSuccessStatusCode) error = $"HTTP {status}";
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                error = $"Zaman aşımı ({Timeout.TotalSeconds:0} sn).";
            }
            catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or UriFormatException)
            {
                error = ex.Message;
            }

            delivery.Attempts++;
            delivery.LastStatusCode = status;
            if (error is null)
            {
                delivery.Success = true;
                delivery.NextAttemptAt = null;
                delivery.LastError = null;
            }
            else
            {
                delivery.LastError = error.Length > 300 ? error[..300] : error;
                delivery.NextAttemptAt = delivery.Attempts < MaxAttempts ? now + Backoff[delivery.Attempts - 1] : null;
                logger.LogWarning("Webhook {Id} gönderilemedi (deneme {Attempt}/{Max}): {Error}",
                    delivery.WebhookDeliveryId, delivery.Attempts, MaxAttempts, delivery.LastError);
            }
        }

        if (due.Count > 0) await db.SaveChangesAsync(ct);
    }
}
