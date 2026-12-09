using KuryeOps.Web.Services;
using System.Linq.Expressions;
using KuryeOps.Web.Data;
using KuryeOps.Web.Models.Entities;
using KuryeOps.Web.Models.ViewModels.Admin;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.EntityFrameworkCore;

namespace KuryeOps.Web.Services.Admin.Resources;

public class ZoneAdmin(KuryeOpsDbContext db, IAuditService audit, IServiceProvider services) : AdminResource<Zone, ZoneForm>(db, audit)
{
    // Trafik katsayısı tablosu önbellekte; yedek katsayı değişince ETA hemen yeni değeri kullansın.
    protected override Task<string?> AfterSaveAsync(Zone e, ZoneForm f, bool isNew, CancellationToken ct)
    {
        services.GetService<Microsoft.Extensions.Caching.Memory.IMemoryCache>()?.Remove(TrafficService.CacheKey);
        return Task.FromResult<string?>(null);
    }

    public override string Key => "bolgeler";
    public override string Title => "Bölgeler";
    public override string Singular => "bölge";
    public override string Group => "Bölgeler ve merkezler";
    public override string Description => "Teslimat bölgeleri, harita merkezi ve trafik yedek katsayısı.";

    protected override IReadOnlyList<Column> Columns =>
    [
        new("Bölge", e => e.ZoneName),
        new("Şehir", e => e.City),
        new("Trafik katsayısı", e => e.TrafficFactor, v => new AdminCell("×" + ((decimal)v!).ToString("0.00"), Numeric: true)),
        new("Merkez", e => e.Hubs.Count),
        new("Kurye", e => e.Couriers.Count),
        new("Etkin", e => e.IsActive)
    ];

    protected override Expression<Func<Zone, bool>> Search(string p) => e => EF.Functions.Like(e.ZoneName, p) || EF.Functions.Like(e.City, p);
    protected override string Describe(Zone e) => e.ZoneName;

    protected override ZoneForm ToForm(Zone e) => new()
    {
        ZoneName = e.ZoneName, City = e.City, CenterLat = e.CenterLat, CenterLng = e.CenterLng, TrafficFactor = e.TrafficFactor, IsActive = e.IsActive
    };

    protected override Task ApplyAsync(ZoneForm f, Zone e, AdminScope scope, bool isNew, CancellationToken ct)
    {
        e.ZoneName = f.ZoneName!.Trim();
        e.City = f.City!.Trim();
        e.CenterLat = Math.Round(f.CenterLat, 6);
        e.CenterLng = Math.Round(f.CenterLng, 6);
        e.TrafficFactor = Math.Round(f.TrafficFactor, 2);
        e.IsActive = f.IsActive;
        return Task.CompletedTask;
    }

    protected override Task ValidateAsync(ZoneForm f, Zone? existing, AdminScope scope, ModelStateDictionary state, CancellationToken ct)
    {
        var id = existing?.ZoneId ?? 0;
        if (f.ZoneName is { } name && Db.Zones.Any(z => z.ZoneId != id && z.ZoneName == name.Trim()))
            AddError(state, nameof(f.ZoneName), "Bu ada sahip bir bölge zaten var.");
        return Task.CompletedTask;
    }
}
