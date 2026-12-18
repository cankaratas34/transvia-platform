using KuryeOps.Web.Constants;
using System.Linq.Expressions;
using KuryeOps.Web.Data;
using KuryeOps.Web.Models.Entities;
using KuryeOps.Web.Models.ViewModels.Admin;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.EntityFrameworkCore;
using KuryeOps.Web.Services.Freight;

namespace KuryeOps.Web.Services.Admin.Resources;

internal static class FleetBadges
{
    public static readonly (string, string, string?)[] Courier =
        [("Available", "Müsait", "ok"), ("Busy", "Meşgul", "accent"), ("OnBreak", "Molada", "warn"), ("Offline", "Çevrim dışı", null)];
    public static readonly (string, string, string?)[] Vehicle =
        [("Available", "Müsait", "ok"), ("InUse", "Kullanımda", "accent"), ("Maintenance", "Bakımda", "warn"), ("Retired", "Hizmet dışı", "bad")];
    public static readonly (string, string, string?)[] Document =
        [("Valid", "Geçerli", "ok"), ("Pending", "Onay bekliyor", "warn"), ("Expired", "Süresi doldu", "bad")];
}

/// <summary>Kuryeler: araç, merkez, bölgeler (CourierZones) ve bugünkü vardiyalar (CourierShifts).</summary>
public class CourierAdmin(KuryeOpsDbContext db, IAuditService audit, TimeProvider clock) : AdminResource<Courier, CourierForm>(db, audit)
{
    public override string Key => "kuryeler";
    public override string Title => "Kuryeler";
    public override string Singular => "kurye";
    public override string Group => "Filo";
    public override bool AdminOnly => false;
    public override string Description => "Kurye kartı, aracı, çalıştığı bölgeler ve bugünkü vardiyası.";

    private DateOnly Today => TrTime.Today(clock);

    protected override IReadOnlyList<Column> Columns =>
    [
        new("Ad soyad", e => e.FullName),
        new("Telefon", e => e.Phone),
        new("Merkez", e => e.Hub == null ? null : e.Hub.HubName),
        new("Araç", e => e.Vehicle == null ? null : e.Vehicle.PlateNo),
        new("Durum", e => e.Status, Badge(FleetBadges.Courier)),
        new("Kapasite", e => e.MaxActiveOrders),
        new("Bölge", e => e.Zones.Count),
        new("Etkin", e => e.IsActive)
    ];

    protected override Expression<Func<Courier, bool>> Search(string p) =>
        e => EF.Functions.Like(e.FullName, p) || EF.Functions.Like(e.Phone, p) || (e.Vehicle != null && EF.Functions.Like(e.Vehicle.PlateNo, p));

    protected override IReadOnlyList<(string, string, Expression<Func<Courier, bool>>)> Filters =>
    [
        ("available", "Müsait", e => e.Status == "Available" && e.IsActive),
        ("busy", "Meşgul", e => e.Status == "Busy"),
        ("passive", "Pasif", e => !e.IsActive)
    ];

    protected override string Describe(Courier e) => e.FullName;
    protected override IQueryable<Courier> ForEdit(IQueryable<Courier> q) => q.Include(c => c.Zones).Include(c => c.CourierShifts);

    protected override CourierForm ToForm(Courier e) => new()
    {
        FullName = e.FullName, Phone = e.Phone, HubId = e.HubId, VehicleId = e.VehicleId, Status = e.Status,
        MaxActiveOrders = e.MaxActiveOrders, HireDate = e.HireDate, IsActive = e.IsActive,
        ZoneIds = e.Zones.Select(z => z.ZoneId).Order().ToList(),
        ShiftIds = e.CourierShifts.Where(s => s.ShiftDate == Today).Select(s => s.ShiftId).Order().ToList()
    };

    protected override async Task ValidateAsync(CourierForm f, Courier? existing, AdminScope scope, ModelStateDictionary state, CancellationToken ct)
    {
        if (f.VehicleId is int v)
        {
            var id = existing?.CourierId ?? 0;
            var owner = await Db.Couriers.Where(c => c.VehicleId == v && c.CourierId != id && c.IsActive).Select(c => c.FullName).FirstOrDefaultAsync(ct);
            if (owner is not null) AddError(state, nameof(f.VehicleId), $"Bu araç şu anda {owner} adlı kuryede.");
        }
        if (f.Status is not null && Choices.CourierStatus.All(s => s.Item1 != f.Status)) AddError(state, nameof(f.Status), "Geçersiz durum.");
    }

    protected override async Task ApplyAsync(CourierForm f, Courier e, AdminScope scope, bool isNew, CancellationToken ct)
    {
        e.FullName = f.FullName!.Trim();
        e.Phone = f.Phone!.Trim();
        e.HubId = f.HubId;
        e.VehicleId = f.VehicleId;
        e.Status = f.Status!;
        e.MaxActiveOrders = f.MaxActiveOrders;
        e.HireDate = f.HireDate!.Value;
        e.IsActive = f.IsActive;

        var zones = await Db.Zones.Where(z => f.ZoneIds.Contains(z.ZoneId)).ToListAsync(ct);
        foreach (var z in e.Zones.Where(z => !f.ZoneIds.Contains(z.ZoneId)).ToList()) e.Zones.Remove(z);
        foreach (var z in zones.Where(z => e.Zones.All(x => x.ZoneId != z.ZoneId))) e.Zones.Add(z);

        var today = Today;
        var shiftIds = await Db.Shifts.Where(s => f.ShiftIds.Contains(s.ShiftId)).Select(s => s.ShiftId).ToListAsync(ct);
        foreach (var s in e.CourierShifts.Where(s => s.ShiftDate == today && !shiftIds.Contains(s.ShiftId)).ToList())
        {
            e.CourierShifts.Remove(s);
            Db.CourierShifts.Remove(s);
        }
        foreach (var id in shiftIds.Where(id => !e.CourierShifts.Any(s => s.ShiftDate == today && s.ShiftId == id)))
            e.CourierShifts.Add(new CourierShift { ShiftId = id, ShiftDate = today });
    }

    public override bool HasDetail => true;

    /// <summary>Ayrıntıda bugünün açık rota planı (durak sırası), RoutePlanner'ın yazdığı RoutePlans/RouteStops'tan.</summary>
    protected override async Task<IReadOnlyList<AdminDetailSection>> DetailSectionsAsync(Courier e, CancellationToken ct)
    {
        var stops = await Db.RouteStops.AsNoTracking()
            .Where(s => s.RoutePlan.CourierId == e.CourierId && s.RoutePlan.PlanDate == Today && s.RoutePlan.Status == "Active")
            .OrderBy(s => s.StopOrder)
            .Select(s => new { s.StopOrder, s.Delivery.Order.OrderNo, Zone = s.Delivery.Order.DeliveryAddress.Zone.ZoneName, s.Delivery.Status, s.PlannedArrival })
            .ToListAsync(ct);
        return
        [
            new AdminDetailSection("Bugünkü durak sırası", ["Sıra", "Sipariş", "Bölge", "Durum", "Planlanan varış"],
                stops.Select(s => (IReadOnlyList<string>)[s.StopOrder.ToString(), s.OrderNo, s.Zone, DeliveryStatuses.DisplayName(s.Status), s.PlannedArrival?.ToString("HH:mm") ?? "—"]).ToList(),
                "Açık rota planı yok (kuryenin 2'den az aktif teslimatı var).")
        ];
    }

    protected override async Task<AdminOptions> LoadOptionsAsync(AdminScope scope, CancellationToken ct) => new()
    {
        ["hubs"] = Choices.From(await Db.Hubs.Where(h => h.IsActive).OrderBy(h => h.HubName).ToListAsync(ct), h => h.HubId, h => h.HubName),
        ["vehicles"] = Choices.From(await Db.Vehicles.Include(v => v.VehicleType).Where(v => v.Status != "Retired").OrderBy(v => v.PlateNo).ToListAsync(ct),
            v => v.VehicleId, v => $"{v.PlateNo} · {v.VehicleType.TypeName}"),
        ["status"] = Choices.Of(Choices.CourierStatus),
        ["zones"] = Choices.From(await Db.Zones.Where(z => z.IsActive).OrderBy(z => z.ZoneName).ToListAsync(ct), z => z.ZoneId, z => z.ZoneName),
        ["shifts"] = Choices.From(await Db.Shifts.OrderBy(s => s.StartTime).ToListAsync(ct), s => s.ShiftId, s => $"{s.ShiftName} ({s.StartTime:HH\\:mm}–{s.EndTime:HH\\:mm})")
    };
}

public class VehicleAdmin(KuryeOpsDbContext db, IAuditService audit) : AdminResource<Vehicle, VehicleForm>(db, audit)
{
    public override string Key => "araclar";
    public override string Title => "Araçlar";
    public override string Singular => "araç";
    public override string Group => "Filo";
    public override bool AdminOnly => false;
    public override string Description => "Plaka, tip, bağlı merkez ve kullanım durumu.";

    protected override IReadOnlyList<Column> Columns =>
    [
        new("Plaka", e => e.PlateNo),
        new("Tip", e => e.VehicleType.TypeName),
        new("Marka / model", e => (e.Brand ?? "") + " " + (e.Model ?? "")),
        new("Merkez", e => e.Hub == null ? null : e.Hub.HubName),
        new("Durum", e => e.Status, Badge(FleetBadges.Vehicle)),
        new("Kurye", e => e.Couriers.Where(c => c.IsActive).Select(c => c.FullName).FirstOrDefault())
    ];

    protected override Expression<Func<Vehicle, bool>> Search(string p) =>
        e => EF.Functions.Like(e.PlateNo, p) || (e.Brand != null && EF.Functions.Like(e.Brand, p)) || (e.Model != null && EF.Functions.Like(e.Model, p));

    protected override string Describe(Vehicle e) => e.PlateNo;

    protected override VehicleForm ToForm(Vehicle e) => new()
    {
        PlateNo = e.PlateNo, VehicleTypeId = e.VehicleTypeId, HubId = e.HubId, Brand = e.Brand, Model = e.Model, Status = e.Status
    };

    protected override async Task ValidateAsync(VehicleForm f, Vehicle? existing, AdminScope scope, ModelStateDictionary state, CancellationToken ct)
    {
        var id = existing?.VehicleId ?? 0;
        if (f.PlateNo is { } plate && await Db.Vehicles.AnyAsync(v => v.VehicleId != id && v.PlateNo == plate.Trim().ToUpper(), ct))
            AddError(state, nameof(f.PlateNo), "Bu plakada bir araç zaten kayıtlı.");
        if (f.Status is not null && Choices.VehicleStatus.All(s => s.Item1 != f.Status)) AddError(state, nameof(f.Status), "Geçersiz durum.");
    }

    protected override Task ApplyAsync(VehicleForm f, Vehicle e, AdminScope scope, bool isNew, CancellationToken ct)
    {
        e.PlateNo = f.PlateNo!.Trim().ToUpper(System.Globalization.CultureInfo.GetCultureInfo("tr-TR"));
        e.VehicleTypeId = f.VehicleTypeId!.Value;
        e.HubId = f.HubId;
        e.Brand = string.IsNullOrWhiteSpace(f.Brand) ? null : f.Brand.Trim();
        e.Model = string.IsNullOrWhiteSpace(f.Model) ? null : f.Model.Trim();
        e.Status = f.Status!;
        return Task.CompletedTask;
    }

    protected override async Task<AdminOptions> LoadOptionsAsync(AdminScope scope, CancellationToken ct) => new()
    {
        ["types"] = Choices.From(await Db.VehicleTypes.OrderBy(t => t.TypeName).ToListAsync(ct), t => t.VehicleTypeId, t => t.TypeName),
        ["hubs"] = Choices.From(await Db.Hubs.Where(h => h.IsActive).OrderBy(h => h.HubName).ToListAsync(ct), h => h.HubId, h => h.HubName),
        ["status"] = Choices.Of(Choices.VehicleStatus)
    };
}

public class VehicleTypeAdmin(KuryeOpsDbContext db, IAuditService audit) : AdminResource<VehicleType, VehicleTypeForm>(db, audit)
{
    public override string Key => "arac-tipleri";
    public override string Title => "Araç tipleri";
    public override string Singular => "araç tipi";
    public override string Group => "Filo";
    public override string Description => "Yük sınırı ve tahmini teslim süresinde kullanılan ortalama hız.";

    protected override IReadOnlyList<Column> Columns =>
    [
        new("Araç tipi", e => e.TypeName),
        new("Azami yük (kg)", e => e.MaxLoadKg),
        new("Ortalama hız (km/sa)", e => e.AvgSpeedKmh),
        new("Araç", e => e.Vehicles.Count)
    ];

    protected override Expression<Func<VehicleType, bool>> Search(string p) => e => EF.Functions.Like(e.TypeName, p);
    protected override string Describe(VehicleType e) => e.TypeName;
    protected override VehicleTypeForm ToForm(VehicleType e) => new() { TypeName = e.TypeName, MaxLoadKg = e.MaxLoadKg, AvgSpeedKmh = e.AvgSpeedKmh };

    protected override async Task ValidateAsync(VehicleTypeForm f, VehicleType? existing, AdminScope scope, ModelStateDictionary state, CancellationToken ct)
    {
        var id = existing?.VehicleTypeId ?? 0;
        if (f.TypeName is { } n && await Db.VehicleTypes.AnyAsync(t => t.VehicleTypeId != id && t.TypeName == n.Trim(), ct))
            AddError(state, nameof(f.TypeName), "Bu ada sahip bir araç tipi zaten var.");
    }

    protected override Task ApplyAsync(VehicleTypeForm f, VehicleType e, AdminScope scope, bool isNew, CancellationToken ct)
    {
        e.TypeName = f.TypeName!.Trim();
        e.MaxLoadKg = Math.Round(f.MaxLoadKg, 2);
        e.AvgSpeedKmh = Math.Round(f.AvgSpeedKmh, 1);
        return Task.CompletedTask;
    }
}

public class MaintenanceAdmin(KuryeOpsDbContext db, IAuditService audit) : AdminResource<VehicleMaintenance, MaintenanceForm>(db, audit)
{
    public override string Key => "bakim-kayitlari";
    public override string Title => "Bakım kayıtları";
    public override string Singular => "bakım kaydı";
    public override string Group => "Filo";
    public override bool AdminOnly => false;
    public override string Description => "Araç bakımları ve masrafları.";

    protected override IReadOnlyList<Column> Columns =>
    [
        new("Araç", e => e.Vehicle.PlateNo),
        new("Tarih", e => e.MaintenanceDate),
        new("Bakım türü", e => e.MaintenanceType),
        new("Tutar", e => e.Cost, Money())
    ];

    protected override int DefaultSort => 1;
    protected override bool DefaultDesc => true;
    protected override string? DateRangeLabel => "Tarih";
    protected override Expression<Func<VehicleMaintenance, bool>> InRange(DateOnly? from, DateOnly? to) =>
        e => (from == null || e.MaintenanceDate >= from) && (to == null || e.MaintenanceDate <= to);

    protected override Expression<Func<VehicleMaintenance, bool>> Search(string p) =>
        e => EF.Functions.Like(e.Vehicle.PlateNo, p) || EF.Functions.Like(e.MaintenanceType, p);

    protected override string Describe(VehicleMaintenance e) => $"{e.MaintenanceType} ({e.MaintenanceDate:dd.MM.yyyy})";

    protected override MaintenanceForm ToForm(VehicleMaintenance e) => new()
    {
        VehicleId = e.VehicleId, MaintenanceDate = e.MaintenanceDate, MaintenanceType = e.MaintenanceType, Cost = e.Cost, Description = e.Description
    };

    protected override Task ApplyAsync(MaintenanceForm f, VehicleMaintenance e, AdminScope scope, bool isNew, CancellationToken ct)
    {
        e.VehicleId = f.VehicleId!.Value;
        e.MaintenanceDate = f.MaintenanceDate!.Value;
        e.MaintenanceType = f.MaintenanceType!.Trim();
        e.Cost = Math.Round(f.Cost, 2);
        e.Description = string.IsNullOrWhiteSpace(f.Description) ? null : f.Description.Trim();
        return Task.CompletedTask;
    }

    protected override async Task<AdminOptions> LoadOptionsAsync(AdminScope scope, CancellationToken ct) => new()
    {
        ["vehicles"] = Choices.From(await Db.Vehicles.OrderBy(v => v.PlateNo).ToListAsync(ct), v => v.VehicleId, v => v.PlateNo)
    };
}

public class FuelLogAdmin(KuryeOpsDbContext db, IAuditService audit) : AdminResource<FuelLog, FuelLogForm>(db, audit)
{
    public override string Key => "yakit-kayitlari";
    public override string Title => "Yakıt kayıtları";
    public override string Singular => "yakıt kaydı";
    public override string Group => "Filo";
    public override bool AdminOnly => false;
    public override string Description => "Araç başına yakıt alımları.";

    protected override IReadOnlyList<Column> Columns =>
    [
        new("Araç", e => e.Vehicle.PlateNo),
        new("Kurye", e => e.Courier == null ? null : e.Courier.FullName),
        new("Tarih", e => e.LogDate),
        new("Litre", e => e.Liters),
        new("Tutar", e => e.TotalCost, Money()),
        new("Km", e => e.OdometerKm)
    ];

    protected override int DefaultSort => 2;
    protected override bool DefaultDesc => true;
    protected override string? DateRangeLabel => "Tarih";
    protected override Expression<Func<FuelLog, bool>> InRange(DateOnly? from, DateOnly? to) =>
        e => (from == null || e.LogDate >= from) && (to == null || e.LogDate <= to);

    protected override Expression<Func<FuelLog, bool>> Search(string p) =>
        e => EF.Functions.Like(e.Vehicle.PlateNo, p) || (e.Courier != null && EF.Functions.Like(e.Courier.FullName, p));

    protected override string Describe(FuelLog e) => $"{e.Liters:0.##} L ({e.LogDate:dd.MM.yyyy})";

    protected override FuelLogForm ToForm(FuelLog e) => new()
    {
        VehicleId = e.VehicleId, CourierId = e.CourierId, LogDate = e.LogDate, Liters = e.Liters, TotalCost = e.TotalCost, OdometerKm = e.OdometerKm
    };

    protected override Task ApplyAsync(FuelLogForm f, FuelLog e, AdminScope scope, bool isNew, CancellationToken ct)
    {
        e.VehicleId = f.VehicleId!.Value;
        e.CourierId = f.CourierId;
        e.LogDate = f.LogDate!.Value;
        e.Liters = Math.Round(f.Liters, 2);
        e.TotalCost = Math.Round(f.TotalCost, 2);
        e.OdometerKm = f.OdometerKm;
        return Task.CompletedTask;
    }

    protected override async Task<AdminOptions> LoadOptionsAsync(AdminScope scope, CancellationToken ct) => new()
    {
        ["vehicles"] = Choices.From(await Db.Vehicles.OrderBy(v => v.PlateNo).ToListAsync(ct), v => v.VehicleId, v => v.PlateNo),
        ["couriers"] = Choices.From(await Db.Couriers.Where(c => c.IsActive).OrderBy(c => c.FullName).ToListAsync(ct), c => c.CourierId, c => c.FullName)
    };
}

/// <summary>Kurye belgeleri: dosya wwwroot dışında rastgele adla saklanır, indirme yetkili uç noktadan (DocumentsController).</summary>
public class CourierDocumentAdmin(KuryeOpsDbContext db, IAuditService audit, IDocumentStore store) : AdminResource<CourierDocument, CourierDocumentForm>(db, audit)
{
    public override string Key => "kurye-belgeleri";
    public override string Title => "Kurye belgeleri";
    public override string Singular => "belge";
    public override string Group => "Filo";
    public override bool AdminOnly => false;
    public override bool HasFileUpload => true;
    public override bool HasDetail => true;
    public override string Description => "Ehliyet, SRC gibi belgeler; dosyalar yalnızca yetkili kullanıcıya indirilir.";

    private string? previousFile;

    protected override IReadOnlyList<Column> Columns =>
    [
        new("Kurye", e => e.Courier.FullName),
        new("Belge", e => e.DocumentType),
        new("Numara", e => e.DocumentNo),
        new("Geçerlilik", e => e.ExpiryDate),
        new("Durum", e => e.Status, Badge(FleetBadges.Document)),
        new("Dosya", e => e.OriginalFileName)
    ];

    protected override IReadOnlyList<(string, string, Expression<Func<CourierDocument, bool>>)> Filters =>
    [
        ("expired", "Süresi dolmuş", e => e.Status == "Expired" || (e.ExpiryDate != null && e.ExpiryDate < TrTime.Today(TimeProvider.System))),
        ("pending", "Onay bekleyen", e => e.Status == "Pending")
    ];

    protected override Expression<Func<CourierDocument, bool>> Search(string p) =>
        e => EF.Functions.Like(e.Courier.FullName, p) || EF.Functions.Like(e.DocumentType, p) || (e.DocumentNo != null && EF.Functions.Like(e.DocumentNo, p));

    protected override string Describe(CourierDocument e) => e.DocumentType + (e.DocumentNo is null ? "" : " " + e.DocumentNo);

    protected override CourierDocumentForm ToForm(CourierDocument e) => new()
    {
        CourierId = e.CourierId, DocumentType = e.DocumentType, DocumentNo = e.DocumentNo, ExpiryDate = e.ExpiryDate, Status = e.Status
    };

    protected override Task ValidateAsync(CourierDocumentForm f, CourierDocument? existing, AdminScope scope, ModelStateDictionary state, CancellationToken ct)
    {
        if (f.File is not null && DocumentRules.Check(f.File) is { } error) AddError(state, nameof(f.File), error);
        if (f.Status is not null && Choices.DocumentStatus.All(s => s.Item1 != f.Status)) AddError(state, nameof(f.Status), "Geçersiz durum.");
        return Task.CompletedTask;
    }

    protected override async Task ApplyAsync(CourierDocumentForm f, CourierDocument e, AdminScope scope, bool isNew, CancellationToken ct)
    {
        if (isNew) e.CourierId = f.CourierId!.Value;
        e.DocumentType = f.DocumentType!.Trim();
        e.DocumentNo = string.IsNullOrWhiteSpace(f.DocumentNo) ? null : f.DocumentNo.Trim();
        e.ExpiryDate = f.ExpiryDate;
        e.Status = f.Status!;
        if (f.File is { } file)
        {
            previousFile = e.StoredFileName;
            var ext = DocumentRules.ExtensionOf(file.FileName);
            e.StoredFileName = await store.SaveAsync(file, ct);
            e.OriginalFileName = Path.GetFileName(file.FileName).Length > 260 ? Path.GetFileName(file.FileName)[..260] : Path.GetFileName(file.FileName);
            e.ContentType = DocumentRules.ContentTypes[ext];
            e.FileSizeBytes = (int)file.Length;
            e.UploadedAt = TrTime.Now(TimeProvider.System);
        }
    }

    protected override Task<string?> AfterSaveAsync(CourierDocument e, CourierDocumentForm f, bool isNew, CancellationToken ct)
    {
        if (f.File is null) return Task.FromResult<string?>(null);
        if (previousFile is not null && previousFile != e.StoredFileName) store.Delete(previousFile);
        return Task.FromResult<string?>($"dosya yüklendi ({e.FileSizeBytes / 1024} KB)");
    }

    protected override async Task<AdminOptions> LoadOptionsAsync(AdminScope scope, CancellationToken ct) => new()
    {
        ["couriers"] = Choices.From(await Db.Couriers.OrderBy(c => c.FullName).ToListAsync(ct), c => c.CourierId, c => c.FullName),
        ["status"] = Choices.Of(Choices.DocumentStatus)
    };

    protected override IReadOnlyList<AdminLink> DetailLinks(CourierDocument e) =>
        e.StoredFileName is null ? [] : [new AdminLink("Dosyayı indir", $"/Yonetim/kurye-belgeleri/{e.CourierDocumentId}/dosya", Primary: true)];

    protected override void AfterDelete(CourierDocument e) => store.Delete(e.StoredFileName);
}
