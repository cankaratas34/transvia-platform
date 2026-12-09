using System.Linq.Expressions;
using KuryeOps.Web.Data;
using KuryeOps.Web.Models.Entities;
using KuryeOps.Web.Models.ViewModels.Admin;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.EntityFrameworkCore;

namespace KuryeOps.Web.Services.Admin.Resources;

public class HubAdmin(KuryeOpsDbContext db, IAuditService audit) : AdminResource<Hub, HubForm>(db, audit)
{
    public override string Key => "merkezler";
    public override string Title => "Merkezler";
    public override string Singular => "merkez";
    public override string Group => "Bölgeler ve merkezler";
    public override string Description => "Paketlerin hazırlandığı depolar; kurye rotası buradan başlar.";

    protected override IReadOnlyList<Column> Columns =>
    [
        new("Merkez", e => e.HubName),
        new("Bölge", e => e.Zone.ZoneName),
        new("Adres", e => e.AddressLine),
        new("Kurye", e => e.Couriers.Count),
        new("Araç", e => e.Vehicles.Count),
        new("Etkin", e => e.IsActive)
    ];

    protected override Expression<Func<Hub, bool>> Search(string p) =>
        e => EF.Functions.Like(e.HubName, p) || EF.Functions.Like(e.Zone.ZoneName, p);

    protected override string Describe(Hub e) => e.HubName;

    protected override HubForm ToForm(Hub e) => new()
    {
        HubName = e.HubName, ZoneId = e.ZoneId, AddressLine = e.AddressLine, Lat = e.Lat, Lng = e.Lng, IsActive = e.IsActive
    };

    protected override async Task ValidateAsync(HubForm f, Hub? existing, AdminScope scope, ModelStateDictionary state, CancellationToken ct)
    {
        var id = existing?.HubId ?? 0;
        if (f.HubName is { } n && await Db.Hubs.AnyAsync(h => h.HubId != id && h.HubName == n.Trim(), ct))
            AddError(state, nameof(f.HubName), "Bu ada sahip bir merkez zaten var.");
    }

    protected override Task ApplyAsync(HubForm f, Hub e, AdminScope scope, bool isNew, CancellationToken ct)
    {
        e.HubName = f.HubName!.Trim();
        e.ZoneId = f.ZoneId!.Value;
        e.AddressLine = string.IsNullOrWhiteSpace(f.AddressLine) ? null : f.AddressLine.Trim();
        e.Lat = Math.Round(f.Lat, 6);
        e.Lng = Math.Round(f.Lng, 6);
        e.IsActive = f.IsActive;
        return Task.CompletedTask;
    }

    protected override async Task<AdminOptions> LoadOptionsAsync(AdminScope scope, CancellationToken ct) => new()
    {
        ["zones"] = Choices.From(await Db.Zones.Where(z => z.IsActive).OrderBy(z => z.ZoneName).ToListAsync(ct), z => z.ZoneId, z => z.ZoneName)
    };
}

public class ShiftAdmin(KuryeOpsDbContext db, IAuditService audit) : AdminResource<Shift, ShiftForm>(db, audit)
{
    public override string Key => "vardiyalar";
    public override string Title => "Vardiyalar";
    public override string Singular => "vardiya";
    public override string Group => "Bölgeler ve merkezler";
    public override string Description => "Çalışma saatleri; otomatik atama yalnızca vardiyadaki kuryeyi seçer.";

    protected override IReadOnlyList<Column> Columns =>
    [
        new("Vardiya", e => e.ShiftName),
        new("Başlangıç", e => e.StartTime),
        new("Bitiş", e => e.EndTime),
        new("Atama (toplam)", e => e.CourierShifts.Count)
    ];

    protected override int DefaultSort => 1;
    protected override Expression<Func<Shift, bool>> Search(string p) => e => EF.Functions.Like(e.ShiftName, p);
    protected override string Describe(Shift e) => $"{e.ShiftName} {e.StartTime:HH\\:mm}–{e.EndTime:HH\\:mm}";
    protected override ShiftForm ToForm(Shift e) => new() { ShiftName = e.ShiftName, StartTime = e.StartTime, EndTime = e.EndTime };

    protected override Task ValidateAsync(ShiftForm f, Shift? existing, AdminScope scope, ModelStateDictionary state, CancellationToken ct)
    {
        if (f.StartTime is not null && f.StartTime == f.EndTime) AddError(state, nameof(f.EndTime), "Bitiş saati başlangıçla aynı olamaz.");
        return Task.CompletedTask;
    }

    protected override Task ApplyAsync(ShiftForm f, Shift e, AdminScope scope, bool isNew, CancellationToken ct)
    {
        e.ShiftName = f.ShiftName!.Trim();
        e.StartTime = f.StartTime!.Value;
        e.EndTime = f.EndTime!.Value;
        return Task.CompletedTask;
    }
}
