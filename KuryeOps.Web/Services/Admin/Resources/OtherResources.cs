using System.Linq.Expressions;
using KuryeOps.Web.Data;
using KuryeOps.Web.Models.Entities;
using KuryeOps.Web.Models.ViewModels.Admin;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace KuryeOps.Web.Services.Admin.Resources;

/// <summary>Sektör profilleri: renk, terimler, harita katmanı. Kod (CSS ve durum akışı anahtarı) değişmez; eklenmez/silinmez.</summary>
public class SectorProfileAdmin(KuryeOpsDbContext db, IAuditService audit, IServiceProvider services) : AdminResource<SectorProfile, SectorProfileForm>(db, audit)
{
    public override string Key => "sektor-profilleri";
    public override string Title => "Sektör profilleri";
    public override string Singular => "sektör profili";
    public override string Group => "Diğer";
    public override bool CanCreate => false;
    public override string Description => "Üst çubuktaki profiller: vurgu rengi, terimler ve harita katmanı.";

    protected override IReadOnlyList<Column> Columns =>
    [
        new("Profil", e => e.ProfileName), new("Kod", e => e.Code),
        new("Renk", e => e.AccentColor, v => new AdminCell(v as string ?? "—", "plain")),
        new("Taşıyıcı", e => e.UnitTerm), new("Gönderi", e => e.ItemTerm), new("Mağaza", e => e.Merchants.Count), new("Etkin", e => e.IsActive)
    ];

    protected override Expression<Func<SectorProfile, bool>> Search(string p) => e => EF.Functions.Like(e.ProfileName, p) || EF.Functions.Like(e.Code, p);
    protected override string Describe(SectorProfile e) => e.ProfileName;
    protected override SectorProfileForm ToForm(SectorProfile e) => new()
    {
        ProfileName = e.ProfileName, AccentColor = e.AccentColor, UnitTerm = e.UnitTerm, ItemTerm = e.ItemTerm, MapLayer = e.MapLayer, IsActive = e.IsActive
    };

    protected override Task ValidateAsync(SectorProfileForm f, SectorProfile? existing, AdminScope scope, ModelStateDictionary state, CancellationToken ct)
    {
        if (f.MapLayer is not null && Choices.MapLayer.All(m => m.Item1 != f.MapLayer)) AddError(state, nameof(f.MapLayer), "Geçersiz harita katmanı.");
        return Task.CompletedTask;
    }

    protected override Task ApplyAsync(SectorProfileForm f, SectorProfile e, AdminScope scope, bool isNew, CancellationToken ct)
    {
        e.ProfileName = f.ProfileName!.Trim();
        e.AccentColor = f.AccentColor!.ToLowerInvariant();
        e.UnitTerm = f.UnitTerm!.Trim();
        e.ItemTerm = f.ItemTerm!.Trim();
        e.MapLayer = f.MapLayer!;
        e.IsActive = f.IsActive;
        return Task.CompletedTask;
    }

    // Üst çubuk profilleri 5 dk önbellekte tutar; değişiklik hemen görünsün.
    protected override Task<string?> AfterSaveAsync(SectorProfile e, SectorProfileForm f, bool isNew, CancellationToken ct)
    {
        services.GetService<IMemoryCache>()?.Remove(SectorProfileService.CacheKey);
        return Task.FromResult<string?>(null);
    }

    protected override Task<string?> DeleteGuardAsync(SectorProfile e, CancellationToken ct)
    {
        services.GetService<IMemoryCache>()?.Remove(SectorProfileService.CacheKey);
        return Task.FromResult<string?>(null);
    }

    protected override Task<AdminOptions> LoadOptionsAsync(AdminScope scope, CancellationToken ct) =>
        Task.FromResult(new AdminOptions { ["layers"] = Choices.Of(Choices.MapLayer) });
}

/// <summary>Müşteriler: API'den gelir (eklenmez); düzenleme ve ayrıntıda sipariş geçmişi + adresler.</summary>
public class CustomerAdmin(KuryeOpsDbContext db, IAuditService audit) : AdminResource<Customer, CustomerForm>(db, audit)
{
    public override string Key => "musteriler";
    public override string Title => "Müşteriler";
    public override string Singular => "müşteri";
    public override string Group => "Diğer";
    public override bool CanCreate => false;
    public override bool HasDetail => true;
    public override string Description => "Mağazaların siparişlerindeki alıcılar; sipariş geçmişi ayrıntıda.";

    protected override IReadOnlyList<Column> Columns =>
    [
        new("Ad soyad", e => e.FullName), new("Telefon", e => e.Phone), new("E-posta", e => e.Email),
        new("Tür", e => e.CustomerType == "Business" ? "Kurumsal" : "Bireysel"),
        new("Sipariş", e => e.Orders.Count), new("Kayıt", e => e.CreatedAt)
    ];

    protected override int DefaultSort => 5;
    protected override bool DefaultDesc => true;
    protected override Expression<Func<Customer, bool>> Search(string p) =>
        e => EF.Functions.Like(e.FullName, p) || (e.Phone != null && EF.Functions.Like(e.Phone, p)) || (e.Email != null && EF.Functions.Like(e.Email, p));
    protected override string Describe(Customer e) => e.FullName;
    protected override CustomerForm ToForm(Customer e) => new() { FullName = e.FullName, Email = e.Email, Phone = e.Phone, CustomerType = e.CustomerType };

    protected override async Task ValidateAsync(CustomerForm f, Customer? existing, AdminScope scope, ModelStateDictionary state, CancellationToken ct)
    {
        if (f.CustomerType is not null && Choices.CustomerType.All(t => t.Item1 != f.CustomerType)) AddError(state, nameof(f.CustomerType), "Geçersiz müşteri türü.");
        var id = existing?.CustomerId ?? 0;
        if (!string.IsNullOrWhiteSpace(f.Email) && await Db.Customers.AnyAsync(c => c.CustomerId != id && c.Email == f.Email.Trim(), ct))
            AddError(state, nameof(f.Email), "Bu e-posta başka bir müşteride kayıtlı.");
    }

    protected override Task ApplyAsync(CustomerForm f, Customer e, AdminScope scope, bool isNew, CancellationToken ct)
    {
        e.FullName = f.FullName!.Trim();
        e.Email = string.IsNullOrWhiteSpace(f.Email) ? null : f.Email.Trim();
        e.Phone = string.IsNullOrWhiteSpace(f.Phone) ? null : f.Phone.Trim();
        e.CustomerType = f.CustomerType!;
        return Task.CompletedTask;
    }

    protected override Task<AdminOptions> LoadOptionsAsync(AdminScope scope, CancellationToken ct) =>
        Task.FromResult(new AdminOptions { ["types"] = Choices.Of(Choices.CustomerType) });

    protected override async Task<IReadOnlyList<AdminDetailSection>> DetailSectionsAsync(Customer e, CancellationToken ct)
    {
        var orders = await Db.Orders.AsNoTracking().Where(o => o.CustomerId == e.CustomerId).OrderByDescending(o => o.CreatedAt).Take(50)
            .Select(o => new { o.OrderNo, Merchant = o.Merchant == null ? "—" : o.Merchant.MerchantName, o.OrderStatus.StatusName, o.TotalAmount, o.CreatedAt })
            .ToListAsync(ct);
        var addresses = await Db.CustomerAddresses.AsNoTracking().Where(a => a.CustomerId == e.CustomerId)
            .Select(a => new { a.Title, Zone = a.Zone.ZoneName, a.IsDefault }).ToListAsync(ct);
        return
        [
            new AdminDetailSection("Sipariş geçmişi (son 50)", ["Sipariş", "Mağaza", "Durum", "Tutar", "Tarih"],
                orders.Select(o => (IReadOnlyList<string>)[o.OrderNo, o.Merchant, o.StatusName, o.TotalAmount.ToString("N2") + " ₺", o.CreatedAt.ToString("dd.MM.yyyy HH:mm")]).ToList(),
                "Henüz sipariş yok."),
            // Tam adres ekranda gösterilmez; bölge ve başlık yeterli (kişisel veri en aza indirilir).
            new AdminDetailSection("Adresler", ["Başlık", "Bölge", "Varsayılan"],
                addresses.Select(a => (IReadOnlyList<string>)[a.Title, a.Zone, a.IsDefault ? "Evet" : "Hayır"]).ToList(), "Adres yok.")
        ];
    }
}

public class RatingAdmin(KuryeOpsDbContext db, IAuditService audit) : ReadOnlyAdmin<Rating>(db, audit)
{
    public override string Key => "puanlar";
    public override string Title => "Puanlar";
    public override string Singular => "puan";
    public override string Group => "Diğer";
    public override string Description => "Müşterilerin takip sayfasından verdiği teslimat puanları.";

    protected override IReadOnlyList<Column> Columns =>
    [
        new("Sipariş", e => e.Delivery.Order.OrderNo),
        new("Puan", e => e.Score, v => new AdminCell(new string('★', (int)v!) + new string('☆', 5 - (int)v!), (int)v! >= 4 ? "ok" : (int)v! <= 2 ? "bad" : "warn")),
        new("Kurye", e => e.Delivery.Courier == null ? null : e.Delivery.Courier.FullName),
        new("Yorum", e => e.Comment), new("Tarih", e => e.CreatedAt)
    ];

    protected override int DefaultSort => 4;
    protected override bool DefaultDesc => true;
    protected override IReadOnlyList<(string, string, Expression<Func<Rating, bool>>)> Filters =>
        [("low", "Düşük puanlar (1–2)", e => e.Score <= 2), ("high", "Yüksek puanlar (4–5)", e => e.Score >= 4)];
    protected override Expression<Func<Rating, bool>> Search(string p) =>
        e => EF.Functions.Like(e.Delivery.Order.OrderNo, p) || (e.Comment != null && EF.Functions.Like(e.Comment, p));
    protected override string Describe(Rating e) => $"Puan #{e.RatingId}";
}

/// <summary>Denetim kayıtları (AuditLogs): salt okunur; kullanıcı adı Identity veritabanından çözülür.</summary>
public class AuditLogAdmin(KuryeOpsDbContext db, IAuditService audit, IServiceProvider services) : ReadOnlyAdmin<AuditLog>(db, audit)
{
    public override string Key => "denetim-kayitlari";
    public override string Title => "Denetim kayıtları";
    public override string Singular => "denetim kaydı";
    public override string Group => "Diğer";
    public override string Description => "Yönetim ekranlarında kim, neyi, ne zaman değiştirdi.";

    private IReadOnlyDictionary<string, string>? users;

    private IReadOnlyDictionary<string, string> Users => users ??=
        services.GetService<ApplicationIdentityDbContext>()?.Users.AsNoTracking().ToDictionary(u => u.Id, u => u.Email ?? u.UserName ?? u.Id)
        ?? new Dictionary<string, string>();

    protected override IReadOnlyList<Column> Columns =>
    [
        new("Tarih", e => e.CreatedAt),
        new("Kullanıcı", e => e.UserId, v => new AdminCell(v is string id ? Users.GetValueOrDefault(id, id) : "Sistem")),
        new("İşlem", e => e.ActionName, v => new AdminCell(v as string ?? "", v switch { "Sil" => "bad", "Pasifleştir" => "warn", "Ekle" => "ok", _ => "plain" })),
        new("Kayıt", e => e.EntityName, v => new AdminCell(EntityLabels.PluralOf(v as string ?? ""))),
        new("No", e => e.EntityId),
        new("Ayrıntı", e => e.Detail)
    ];

    protected override bool DefaultDesc => true;
    protected override IReadOnlyList<(string, string, Expression<Func<AuditLog, bool>>)> Filters =>
    [
        ("Ekle", "Eklemeler", e => e.ActionName == "Ekle"), ("Güncelle", "Güncellemeler", e => e.ActionName == "Güncelle"),
        ("Sil", "Silme ve pasifleştirme", e => e.ActionName == "Sil" || e.ActionName == "Pasifleştir"),
        ("ai", "Yapay zeka asistanı", e => e.EntityName == "Assistant")
    ];
    protected override string? DateRangeLabel => "Tarih";
    protected override Expression<Func<AuditLog, bool>> InRange(DateOnly? from, DateOnly? to)
    {
        DateTime? start = from?.ToDateTime(TimeOnly.MinValue), end = to?.AddDays(1).ToDateTime(TimeOnly.MinValue);
        return e => (start == null || e.CreatedAt >= start) && (end == null || e.CreatedAt < end);
    }
    protected override Expression<Func<AuditLog, bool>> Search(string p) =>
        e => EF.Functions.Like(e.EntityName, p) || (e.Detail != null && EF.Functions.Like(e.Detail, p)) || (e.EntityId != null && EF.Functions.Like(e.EntityId, p));
    protected override string Describe(AuditLog e) => $"Denetim kaydı #{e.AuditLogId}";
}
