using KuryeOps.Web.Constants;
using KuryeOps.Web.Data;
using KuryeOps.Web.Models.Entities;
using KuryeOps.Web.Services.Orders;
using Microsoft.EntityFrameworkCore;
using KuryeOps.Web.Services.Freight;

namespace KuryeOps.Web.Services.Tracking;

public enum RatingOutcome { Saved, NotFound, NotDelivered, AlreadyRated, Invalid }

public sealed record RatingState(bool CanRate, int? Score);

/// <summary>Takip sayfasından puan: giriş yok, token ile; yalnızca teslim edilmiş siparişe ve teslimat başına bir kez.</summary>
public interface IRatingService
{
    Task<RatingState?> StateAsync(string token, CancellationToken ct);
    Task<RatingOutcome> RateAsync(string token, int score, string? comment, CancellationToken ct);
}

public sealed class RatingService(KuryeOpsDbContext db, TimeProvider clock) : IRatingService
{
    public const int MaxComment = 300;

    private async Task<(int OrderId, int CustomerId, bool Delivered, int? DeliveryId, int? Score)?> FindAsync(string token, CancellationToken ct)
    {
        if (!TrackingTokens.IsWellFormed(token)) return null;
        var row = await db.Orders.AsNoTracking().Where(o => o.TrackingToken == token)
            .Select(o => new
            {
                o.OrderId, o.CustomerId, Delivered = o.OrderStatus.Code == DeliveryStatuses.Delivered,
                Delivery = db.Deliveries.Where(d => d.OrderId == o.OrderId).OrderByDescending(d => d.DeliveryId)
                    .Select(d => new { d.DeliveryId, Score = d.Rating == null ? (int?)null : d.Rating.Score }).FirstOrDefault()
            }).FirstOrDefaultAsync(ct);
        return row is null ? null : (row.OrderId, row.CustomerId, row.Delivered, row.Delivery?.DeliveryId, row.Delivery?.Score);
    }

    public async Task<RatingState?> StateAsync(string token, CancellationToken ct) =>
        await FindAsync(token, ct) is { } o ? new RatingState(o.Delivered && o.DeliveryId is not null && o.Score is null, o.Score) : null;

    public async Task<RatingOutcome> RateAsync(string token, int score, string? comment, CancellationToken ct)
    {
        if (await FindAsync(token, ct) is not { } o) return RatingOutcome.NotFound;
        if (!o.Delivered || o.DeliveryId is not int deliveryId) return RatingOutcome.NotDelivered;
        if (o.Score is not null) return RatingOutcome.AlreadyRated;
        if (score is < 1 or > 5) return RatingOutcome.Invalid;

        comment = string.IsNullOrWhiteSpace(comment) ? null : comment.Trim();
        if (comment is { Length: > MaxComment }) comment = comment[..MaxComment];
        db.Ratings.Add(new Rating { DeliveryId = deliveryId, CustomerId = o.CustomerId, Score = score, Comment = comment, CreatedAt = TrTime.Now(clock) });
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Aynı anda iki gönderim: veritabanındaki teslimat başına tekil indeks ikincisini reddeder.
            db.ChangeTracker.Clear();
            return RatingOutcome.AlreadyRated;
        }
        return RatingOutcome.Saved;
    }
}
