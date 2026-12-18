using System.Linq.Expressions;
using KuryeOps.Web.Data;
using KuryeOps.Web.Models.Entities;
using KuryeOps.Web.Models.ViewModels.Admin;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.EntityFrameworkCore;
using KuryeOps.Web.Services.Freight;

namespace KuryeOps.Web.Services.Admin.Resources;

internal static class OpsBadges
{
    public static readonly (string, string, string?)[] Severity = [("Low", "Düşük", null), ("Medium", "Orta", "warn"), ("High", "Yüksek", "bad")];
    public static readonly (string, string, string?)[] IncidentStatus = [("Open", "Açık", "bad"), ("Investigating", "İnceleniyor", "warn"), ("Resolved", "Çözüldü", "ok")];
    public static readonly (string, string, string?)[] Compensation = [("Pending", "Bekliyor", "warn"), ("Approved", "Onaylandı", "accent"), ("Paid", "Ödendi", "ok"), ("Rejected", "Reddedildi", "bad")];
    public static readonly (string, string, string?)[] Return = [("Pending", "Bekliyor", "warn"), ("Approved", "Onaylandı", "accent"), ("Completed", "Tamamlandı", "ok"), ("Rejected", "Reddedildi", "bad")];
}

/// <summary>Olaylar: sipariş detayından "Olay bildir" ile açılır (?orderId=), SLA izleme servisi de buraya yazar.</summary>
public class IncidentAdmin(KuryeOpsDbContext db, IAuditService audit, TimeProvider clock) : AdminResource<Incident, IncidentForm>(db, audit)
{
    public override string Key => "olaylar";
    public override string Title => "Olaylar";
    public override string Singular => "olay";
    public override string Group => "Operasyon";
    public override bool AdminOnly => false;
    public override bool HasDetail => true;
    public override string Description => "Hasar, kayıp, kaza ve SLA olayları; tazminat olaydan açılır.";

    protected override IReadOnlyList<Column> Columns =>
    [
        new("Sipariş", e => e.Order.OrderNo),
        new("Tip", e => e.IncidentType.TypeName),
        new("Önem", e => e.Severity, Badge(OpsBadges.Severity)),
        new("Durum", e => e.Status, Badge(OpsBadges.IncidentStatus)),
        new("Kurye", e => e.Courier == null ? null : e.Courier.FullName),
        new("Açıldı", e => e.CreatedAt),
        new("Açıklama", e => e.Description)
    ];

    protected override int DefaultSort => 5;
    protected override bool DefaultDesc => true;
    protected override IReadOnlyList<(string, string, Expression<Func<Incident, bool>>)> Filters =>
    [
        ("open", "Açık olaylar", e => e.Status != "Resolved"),
        ("sla", "SLA olayları", e => e.IncidentType.Code == "SLA_RISK" || e.IncidentType.Code == "SLA_LATE"),
        ("slaopen", "Açık SLA olayları", e => e.Status != "Resolved" && (e.IncidentType.Code == "SLA_RISK" || e.IncidentType.Code == "SLA_LATE")),
        ("resolved", "Çözülenler", e => e.Status == "Resolved")
    ];
    protected override string? DateRangeLabel => "Açılış";
    protected override Expression<Func<Incident, bool>> InRange(DateOnly? from, DateOnly? to)
    {
        DateTime? start = from?.ToDateTime(TimeOnly.MinValue), end = to?.AddDays(1).ToDateTime(TimeOnly.MinValue);
        return e => (start == null || e.CreatedAt >= start) && (end == null || e.CreatedAt < end);
    }

    protected override Expression<Func<Incident, bool>> Search(string p) =>
        e => EF.Functions.Like(e.Order.OrderNo, p) || EF.Functions.Like(e.IncidentType.TypeName, p) || (e.Description != null && EF.Functions.Like(e.Description, p));

    protected override string Describe(Incident e) => $"Olay #{e.IncidentId}";

    protected override IncidentForm ToForm(Incident e) => new()
    {
        OrderId = e.OrderId, IncidentTypeId = e.IncidentTypeId, Severity = e.Severity, Status = e.Status, Description = e.Description
    };

    protected override Task PrefillAsync(IncidentForm f, IReadOnlyDictionary<string, string?> prefill, AdminScope scope, CancellationToken ct)
    {
        if (prefill.TryGetValue("orderId", out var v) && int.TryParse(v, out var id)) f.OrderId = id;
        return Task.CompletedTask;
    }

    protected override async Task ValidateAsync(IncidentForm f, Incident? existing, AdminScope scope, ModelStateDictionary state, CancellationToken ct)
    {
        if (existing is null && f.OrderId is int o && !await Db.Orders.AnyAsync(x => x.OrderId == o, ct))
            AddError(state, nameof(f.OrderId), "Sipariş bulunamadı.");
        if (f.Severity is not null && Choices.IncidentSeverity.All(s => s.Item1 != f.Severity)) AddError(state, nameof(f.Severity), "Geçersiz önem.");
        if (f.Status is not null && Choices.IncidentStatus.All(s => s.Item1 != f.Status)) AddError(state, nameof(f.Status), "Geçersiz durum.");
    }

    protected override async Task ApplyAsync(IncidentForm f, Incident e, AdminScope scope, bool isNew, CancellationToken ct)
    {
        var now = TrTime.Now(clock);
        if (isNew)
        {
            e.OrderId = f.OrderId!.Value;
            e.CreatedAt = now;
            var delivery = await Db.Deliveries.Where(d => d.OrderId == e.OrderId).OrderByDescending(d => d.DeliveryId)
                .Select(d => new { d.DeliveryId, d.CourierId }).FirstOrDefaultAsync(ct);
            e.DeliveryId = delivery?.DeliveryId;
            e.CourierId = delivery?.CourierId;
        }
        e.IncidentTypeId = f.IncidentTypeId!.Value;
        e.Severity = f.Severity!;
        e.Description = string.IsNullOrWhiteSpace(f.Description) ? null : f.Description.Trim();
        if (f.Status == "Resolved" && e.Status != "Resolved") e.ResolvedAt = now < e.CreatedAt ? e.CreatedAt : now;
        if (f.Status != "Resolved") e.ResolvedAt = null;
        e.Status = f.Status!;
    }

    protected override async Task<AdminOptions> LoadOptionsAsync(AdminScope scope, CancellationToken ct) => new()
    {
        ["orders"] = Choices.From(await Db.Orders.OrderByDescending(o => o.CreatedAt).Take(300)
                .Select(o => new { o.OrderId, o.OrderNo, Customer = o.Customer.FullName }).ToListAsync(ct),
            o => o.OrderId, o => $"{o.OrderNo} · {o.Customer}"),
        ["types"] = Choices.From(await Db.IncidentTypes.OrderBy(t => t.TypeName).ToListAsync(ct), t => t.IncidentTypeId, t => t.TypeName),
        ["severity"] = Choices.Of(Choices.IncidentSeverity),
        ["status"] = Choices.Of(Choices.IncidentStatus)
    };

    protected override async Task<IReadOnlyList<AdminDetailSection>> DetailSectionsAsync(Incident e, CancellationToken ct)
    {
        var comps = await Db.Compensations.Where(c => c.IncidentId == e.IncidentId).OrderBy(c => c.CreatedAt).ToListAsync(ct);
        return
        [
            new AdminDetailSection("Tazminatlar", ["Tutar", "Durum", "Tarih"],
                comps.Select(c => (IReadOnlyList<string>)[c.Amount.ToString("N2") + " ₺", Choices.CompensationStatus.LabelOf(c.Status), c.CreatedAt.ToString("dd.MM.yyyy HH:mm")]).ToList(),
                "Bu olay için tazminat yok.")
        ];
    }

    protected override IReadOnlyList<AdminLink> DetailLinks(Incident e) =>
    [
        new AdminLink("Tazminat oluştur", $"/Yonetim/tazminatlar/yeni?incidentId={e.IncidentId}", Primary: true),
        new AdminLink("Siparişe git", $"/Orders/Details/{e.OrderId}")
    ];
}

/// <summary>Tazminat: yalnızca bir olaydan oluşturulur; müşteri olayın siparişinden gelir.</summary>
public class CompensationAdmin(KuryeOpsDbContext db, IAuditService audit, TimeProvider clock) : AdminResource<Compensation, CompensationForm>(db, audit)
{
    public override string Key => "tazminatlar";
    public override string Title => "Tazminatlar";
    public override string Singular => "tazminat";
    public override string Group => "Operasyon";
    public override bool AdminOnly => false;
    public override string Description => "Hasar ve kayıp olaylarından doğan müşteri ödemeleri.";

    protected override IReadOnlyList<Column> Columns =>
    [
        new("Olay", e => "#" + e.IncidentId + " · " + e.Incident.Order.OrderNo),
        new("Müşteri", e => e.Customer.FullName),
        new("Tutar", e => e.Amount, Money()),
        new("Durum", e => e.Status, Badge(OpsBadges.Compensation)),
        new("Tarih", e => e.CreatedAt)
    ];

    protected override int DefaultSort => 4;
    protected override bool DefaultDesc => true;
    protected override Expression<Func<Compensation, bool>> Search(string p) =>
        e => EF.Functions.Like(e.Customer.FullName, p) || EF.Functions.Like(e.Incident.Order.OrderNo, p);
    protected override string Describe(Compensation e) => $"Tazminat #{e.CompensationId} ({e.Amount:N2} ₺)";
    protected override CompensationForm ToForm(Compensation e) => new() { IncidentId = e.IncidentId, Amount = e.Amount, Status = e.Status };

    protected override Task PrefillAsync(CompensationForm f, IReadOnlyDictionary<string, string?> prefill, AdminScope scope, CancellationToken ct)
    {
        if (prefill.TryGetValue("incidentId", out var v) && int.TryParse(v, out var id)) f.IncidentId = id;
        return Task.CompletedTask;
    }

    protected override async Task ValidateAsync(CompensationForm f, Compensation? existing, AdminScope scope, ModelStateDictionary state, CancellationToken ct)
    {
        if (existing is null && f.IncidentId is int i && !await Db.Incidents.AnyAsync(x => x.IncidentId == i, ct))
            AddError(state, nameof(f.IncidentId), "Olay bulunamadı.");
        if (f.Status is not null && Choices.CompensationStatus.All(s => s.Item1 != f.Status)) AddError(state, nameof(f.Status), "Geçersiz durum.");
    }

    protected override async Task ApplyAsync(CompensationForm f, Compensation e, AdminScope scope, bool isNew, CancellationToken ct)
    {
        if (isNew)
        {
            e.IncidentId = f.IncidentId!.Value;
            e.CustomerId = await Db.Incidents.Where(i => i.IncidentId == e.IncidentId).Select(i => i.Order.CustomerId).SingleAsync(ct);
            e.CreatedAt = TrTime.Now(clock);
        }
        e.Amount = Math.Round(f.Amount, 2);
        e.Status = f.Status!;
    }

    protected override async Task<AdminOptions> LoadOptionsAsync(AdminScope scope, CancellationToken ct) => new()
    {
        ["incidents"] = Choices.From(await Db.Incidents.OrderByDescending(i => i.CreatedAt).Take(300)
                .Select(i => new { i.IncidentId, i.Order.OrderNo, Type = i.IncidentType.TypeName }).ToListAsync(ct),
            i => i.IncidentId, i => $"#{i.IncidentId} · {i.OrderNo} · {i.Type}"),
        ["status"] = Choices.Of(Choices.CompensationStatus)
    };
}

/// <summary>İade talepleri: sipariş Failed → Returned olunca durum makinesi açar; burada yalnızca durum güncellenir.</summary>
public class ReturnRequestAdmin(KuryeOpsDbContext db, IAuditService audit) : AdminResource<ReturnRequest, ReturnRequestForm>(db, audit)
{
    public override string Key => "iade-talepleri";
    public override string Title => "İade talepleri";
    public override string Singular => "iade talebi";
    public override string Group => "Operasyon";
    public override bool AdminOnly => false;
    public override bool CanCreate => false;
    public override bool CanDelete => false;
    public override string Description => "Teslim edilemeyip iadeye dönen siparişler (otomatik açılır).";

    protected override IReadOnlyList<Column> Columns =>
    [
        new("Sipariş", e => e.Order.OrderNo),
        new("Müşteri", e => e.Customer.FullName),
        new("Neden", e => e.Reason),
        new("Durum", e => e.Status, Badge(OpsBadges.Return)),
        new("Açıldı", e => e.CreatedAt)
    ];

    protected override int DefaultSort => 4;
    protected override bool DefaultDesc => true;
    protected override IReadOnlyList<(string, string, Expression<Func<ReturnRequest, bool>>)> Filters =>
        [("pending", "Bekleyenler", e => e.Status == "Pending")];
    protected override Expression<Func<ReturnRequest, bool>> Search(string p) =>
        e => EF.Functions.Like(e.Order.OrderNo, p) || EF.Functions.Like(e.Customer.FullName, p) || EF.Functions.Like(e.Reason, p);
    protected override string Describe(ReturnRequest e) => $"İade talebi #{e.ReturnRequestId}";
    protected override ReturnRequestForm ToForm(ReturnRequest e) => new() { Reason = e.Reason, Status = e.Status };

    protected override Task ValidateAsync(ReturnRequestForm f, ReturnRequest? existing, AdminScope scope, ModelStateDictionary state, CancellationToken ct)
    {
        if (f.Status is not null && Choices.ReturnStatus.All(s => s.Item1 != f.Status)) AddError(state, nameof(f.Status), "Geçersiz durum.");
        return Task.CompletedTask;
    }

    protected override Task ApplyAsync(ReturnRequestForm f, ReturnRequest e, AdminScope scope, bool isNew, CancellationToken ct)
    {
        e.Reason = f.Reason!.Trim();
        e.Status = f.Status!;
        return Task.CompletedTask;
    }

    protected override Task<AdminOptions> LoadOptionsAsync(AdminScope scope, CancellationToken ct) =>
        Task.FromResult(new AdminOptions { ["status"] = Choices.Of(Choices.ReturnStatus) });
}

public class FailureReasonAdmin(KuryeOpsDbContext db, IAuditService audit) : AdminResource<FailureReason, FailureReasonForm>(db, audit)
{
    public override string Key => "teslim-edilemedi-nedenleri";
    public override string Title => "Teslim edilemedi nedenleri";
    public override string Singular => "neden";
    public override string Group => "Operasyon";
    public override string Description => "Kuryenin \"Teslim edilemedi\" derken seçtiği nedenler.";

    protected override IReadOnlyList<Column> Columns => [new("Neden", e => e.ReasonName), new("Teslimat", e => e.Deliveries.Count)];
    protected override Expression<Func<FailureReason, bool>> Search(string p) => e => EF.Functions.Like(e.ReasonName, p);
    protected override string Describe(FailureReason e) => e.ReasonName;
    protected override FailureReasonForm ToForm(FailureReason e) => new() { ReasonName = e.ReasonName };

    protected override async Task ValidateAsync(FailureReasonForm f, FailureReason? existing, AdminScope scope, ModelStateDictionary state, CancellationToken ct)
    {
        var id = existing?.FailureReasonId ?? 0;
        if (f.ReasonName is { } n && await Db.FailureReasons.AnyAsync(r => r.FailureReasonId != id && r.ReasonName == n.Trim(), ct))
            AddError(state, nameof(f.ReasonName), "Bu neden zaten var.");
    }

    protected override Task ApplyAsync(FailureReasonForm f, FailureReason e, AdminScope scope, bool isNew, CancellationToken ct)
    {
        e.ReasonName = f.ReasonName!.Trim();
        return Task.CompletedTask;
    }
}

public class IncidentTypeAdmin(KuryeOpsDbContext db, IAuditService audit) : AdminResource<IncidentType, IncidentTypeForm>(db, audit)
{
    public static readonly string[] SystemCodes = ["SLA_RISK", "SLA_LATE"];
    private const string SystemMessage = "Bu olay tipi SLA izleme servisi tarafından kullanılır; silinemez ve kodu değiştirilemez.";

    public override string Key => "olay-tipleri";
    public override string Title => "Olay tipleri";
    public override string Singular => "olay tipi";
    public override string Group => "Operasyon";
    public override string Description => "Olay kayıtlarının türleri; SLA_RISK ve SLA_LATE sisteme aittir.";

    protected override IReadOnlyList<Column> Columns => [new("Olay tipi", e => e.TypeName), new("Kod", e => e.Code), new("Olay", e => e.Incidents.Count)];
    protected override Expression<Func<IncidentType, bool>> Search(string p) => e => EF.Functions.Like(e.TypeName, p) || (e.Code != null && EF.Functions.Like(e.Code, p));
    protected override string Describe(IncidentType e) => e.TypeName;
    protected override IncidentTypeForm ToForm(IncidentType e) => new() { TypeName = e.TypeName, Code = e.Code };

    protected override async Task ValidateAsync(IncidentTypeForm f, IncidentType? existing, AdminScope scope, ModelStateDictionary state, CancellationToken ct)
    {
        var id = existing?.IncidentTypeId ?? 0;
        var code = string.IsNullOrWhiteSpace(f.Code) ? null : f.Code.Trim();
        if (existing?.Code is { } old && SystemCodes.Contains(old) && code != old) AddError(state, nameof(f.Code), SystemMessage);
        else if (existing is null && code is not null && SystemCodes.Contains(code)) AddError(state, nameof(f.Code), "Bu kod sisteme ayrılmış.");
        if (f.TypeName is { } n && await Db.IncidentTypes.AnyAsync(t => t.IncidentTypeId != id && t.TypeName == n.Trim(), ct))
            AddError(state, nameof(f.TypeName), "Bu ada sahip bir olay tipi zaten var.");
        if (code is not null && await Db.IncidentTypes.AnyAsync(t => t.IncidentTypeId != id && t.Code == code, ct))
            AddError(state, nameof(f.Code), "Bu kod başka bir olay tipinde kullanılıyor.");
    }

    protected override Task ApplyAsync(IncidentTypeForm f, IncidentType e, AdminScope scope, bool isNew, CancellationToken ct)
    {
        e.TypeName = f.TypeName!.Trim();
        e.Code = string.IsNullOrWhiteSpace(f.Code) ? null : f.Code.Trim();
        return Task.CompletedTask;
    }

    protected override Task<string?> DeleteGuardAsync(IncidentType e, CancellationToken ct) =>
        Task.FromResult(e.Code is { } c && SystemCodes.Contains(c) ? SystemMessage : null);
}
