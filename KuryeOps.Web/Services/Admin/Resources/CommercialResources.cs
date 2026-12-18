using System.Linq.Expressions;
using KuryeOps.Web.Data;
using KuryeOps.Web.Models.Entities;
using KuryeOps.Web.Models.ViewModels.Admin;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.EntityFrameworkCore;
using KuryeOps.Web.Services.Freight;

namespace KuryeOps.Web.Services.Admin.Resources;

public class SlaPolicyAdmin(KuryeOpsDbContext db, IAuditService audit) : AdminResource<SlaPolicy, SlaPolicyForm>(db, audit)
{
    public override string Key => "sla-politikalari";
    public override string Title => "SLA politikaları";
    public override string Singular => "SLA politikası";
    public override string Group => "Ticari";
    public override string Description => "Hizmet düzeylerinin hedef ve uyarı süreleri.";

    protected override IReadOnlyList<Column> Columns =>
    [
        new("Politika", e => e.PolicyName), new("API kodu", e => e.Code), new("Hedef (dk)", e => e.TargetMinutes),
        new("Uyarı (dk)", e => e.WarnMinutes), new("Sipariş", e => e.Orders.Count)
    ];

    protected override int DefaultSort => 2;
    protected override Expression<Func<SlaPolicy, bool>> Search(string p) => e => EF.Functions.Like(e.PolicyName, p) || (e.Code != null && EF.Functions.Like(e.Code, p));
    protected override string Describe(SlaPolicy e) => e.PolicyName;
    protected override SlaPolicyForm ToForm(SlaPolicy e) => new() { PolicyName = e.PolicyName, Code = e.Code, TargetMinutes = e.TargetMinutes, WarnMinutes = e.WarnMinutes };

    protected override async Task ValidateAsync(SlaPolicyForm f, SlaPolicy? existing, AdminScope scope, ModelStateDictionary state, CancellationToken ct)
    {
        if (f.WarnMinutes > f.TargetMinutes) AddError(state, nameof(f.WarnMinutes), "Uyarı süresi hedef süreyi aşamaz.");
        var id = existing?.SlaPolicyId ?? 0;
        var code = existing is null ? f.Code?.Trim() : existing.Code;
        if (code is not null && existing is null && await Db.SlaPolicies.AnyAsync(s => s.Code == code, ct))
            AddError(state, nameof(f.Code), "Bu kod başka bir politikada kullanılıyor.");
        if (f.PolicyName is { } n && await Db.SlaPolicies.AnyAsync(s => s.SlaPolicyId != id && s.PolicyName == n.Trim(), ct))
            AddError(state, nameof(f.PolicyName), "Bu ada sahip bir politika zaten var.");
    }

    protected override Task ApplyAsync(SlaPolicyForm f, SlaPolicy e, AdminScope scope, bool isNew, CancellationToken ct)
    {
        e.PolicyName = f.PolicyName!.Trim();
        if (isNew) e.Code = string.IsNullOrWhiteSpace(f.Code) ? null : f.Code.Trim();   // API sözleşmesi: kod sonradan değişmez
        e.TargetMinutes = f.TargetMinutes;
        e.WarnMinutes = f.WarnMinutes;
        return Task.CompletedTask;
    }
}

public class PricingRuleAdmin(KuryeOpsDbContext db, IAuditService audit) : AdminResource<PricingRule, PricingRuleForm>(db, audit)
{
    public override string Key => "tarifeler";
    public override string Title => "Tarifeler";
    public override string Singular => "tarife";
    public override string Group => "Ticari";
    public override string Description => "Teslimat ücreti: açılış + km + kg, en düşük ücret sınırıyla.";

    protected override IReadOnlyList<Column> Columns =>
    [
        new("Tarife", e => e.RuleName), new("Bölge", e => e.Zone == null ? "Tüm bölgeler" : e.Zone.ZoneName),
        new("Açılış", e => e.BaseFee, Money()), new("Km", e => e.PerKmFee, Money()), new("Kg", e => e.PerKgFee, Money()),
        new("En düşük", e => e.MinFee, Money()), new("Etkin", e => e.IsActive)
    ];

    protected override Expression<Func<PricingRule, bool>> Search(string p) => e => EF.Functions.Like(e.RuleName, p);
    protected override string Describe(PricingRule e) => e.RuleName;
    protected override PricingRuleForm ToForm(PricingRule e) => new()
    {
        RuleName = e.RuleName, ZoneId = e.ZoneId, BaseFee = e.BaseFee, PerKmFee = e.PerKmFee, PerKgFee = e.PerKgFee, MinFee = e.MinFee, IsActive = e.IsActive
    };

    protected override Task ApplyAsync(PricingRuleForm f, PricingRule e, AdminScope scope, bool isNew, CancellationToken ct)
    {
        e.RuleName = f.RuleName!.Trim();
        e.ZoneId = f.ZoneId;
        e.BaseFee = Math.Round(f.BaseFee, 2);
        e.PerKmFee = Math.Round(f.PerKmFee, 2);
        e.PerKgFee = Math.Round(f.PerKgFee, 2);
        e.MinFee = Math.Round(f.MinFee, 2);
        e.IsActive = f.IsActive;
        return Task.CompletedTask;
    }

    protected override async Task<AdminOptions> LoadOptionsAsync(AdminScope scope, CancellationToken ct) => new()
    {
        ["zones"] = Choices.From(await Db.Zones.Where(z => z.IsActive).OrderBy(z => z.ZoneName).ToListAsync(ct), z => z.ZoneId, z => z.ZoneName)
    };
}

public class CouponAdmin(KuryeOpsDbContext db, IAuditService audit) : AdminResource<Coupon, CouponForm>(db, audit)
{
    public override string Key => "kuponlar";
    public override string Title => "Kuponlar";
    public override string Singular => "kupon";
    public override string Group => "Ticari";
    public override string Description => "Mağaza API'sinde couponCode ile kullanılan teslimat ücreti indirimleri.";

    protected override IReadOnlyList<Column> Columns =>
    [
        new("Kod", e => e.Code),
        new("İndirim", e => e.DiscountType == "Percent" ? "%" + e.DiscountValue.ToString() : e.DiscountValue.ToString() + " ₺"),
        new("Başlangıç", e => e.ValidFrom), new("Bitiş", e => e.ValidTo),
        new("Kullanım", e => e.UsedCount.ToString() + " / " + e.MaxUses.ToString()),
        new("Etkin", e => e.IsActive)
    ];

    protected override IReadOnlyList<(string, string, Expression<Func<Coupon, bool>>)> Filters =>
    [
        ("valid", "Bugün geçerli", e => e.IsActive && e.ValidFrom <= TrTime.Today(TimeProvider.System) && e.ValidTo >= TrTime.Today(TimeProvider.System) && e.UsedCount < e.MaxUses),
        ("expired", "Süresi dolmuş", e => e.ValidTo < TrTime.Today(TimeProvider.System))
    ];

    protected override Expression<Func<Coupon, bool>> Search(string p) => e => EF.Functions.Like(e.Code, p);
    protected override string Describe(Coupon e) => e.Code;
    protected override CouponForm ToForm(Coupon e) => new()
    {
        Code = e.Code, DiscountType = e.DiscountType, DiscountValue = e.DiscountValue, ValidFrom = e.ValidFrom, ValidTo = e.ValidTo, MaxUses = e.MaxUses, IsActive = e.IsActive
    };

    protected override async Task ValidateAsync(CouponForm f, Coupon? existing, AdminScope scope, ModelStateDictionary state, CancellationToken ct)
    {
        if (f.DiscountType is not null && Choices.DiscountType.All(t => t.Item1 != f.DiscountType)) AddError(state, nameof(f.DiscountType), "Geçersiz indirim türü.");
        if (f.DiscountType == "Percent" && f.DiscountValue > 100) AddError(state, nameof(f.DiscountValue), "Yüzde indirimi 100'ü aşamaz.");
        if (f.ValidFrom is { } from && f.ValidTo is { } to && to < from) AddError(state, nameof(f.ValidTo), "Bitiş tarihi başlangıçtan önce olamaz.");
        if (existing is not null && f.MaxUses < existing.UsedCount) AddError(state, nameof(f.MaxUses), $"Kupon {existing.UsedCount} kez kullanıldı; hak bundan az olamaz.");
        var id = existing?.CouponId ?? 0;
        if (f.Code is { } c)
        {
            var code = c.Trim().ToUpperInvariant();
            if (await Db.Coupons.AnyAsync(x => x.CouponId != id && x.Code.ToUpper() == code, ct)) AddError(state, nameof(f.Code), "Bu kod başka bir kuponda kullanılıyor.");
        }
    }

    protected override Task ApplyAsync(CouponForm f, Coupon e, AdminScope scope, bool isNew, CancellationToken ct)
    {
        e.Code = f.Code!.Trim().ToUpperInvariant();
        e.DiscountType = f.DiscountType!;
        e.DiscountValue = Math.Round(f.DiscountValue, 2);
        e.ValidFrom = f.ValidFrom!.Value;
        e.ValidTo = f.ValidTo!.Value;
        e.MaxUses = f.MaxUses;
        e.IsActive = f.IsActive;
        return Task.CompletedTask;
    }

    protected override Task<AdminOptions> LoadOptionsAsync(AdminScope scope, CancellationToken ct) =>
        Task.FromResult(new AdminOptions { ["types"] = Choices.Of(Choices.DiscountType) });
}

public class PaymentMethodAdmin(KuryeOpsDbContext db, IAuditService audit) : AdminResource<PaymentMethod, PaymentMethodForm>(db, audit)
{
    public override string Key => "odeme-yontemleri";
    public override string Title => "Ödeme yöntemleri";
    public override string Singular => "ödeme yöntemi";
    public override string Group => "Ticari";

    protected override IReadOnlyList<Column> Columns => [new("Yöntem", e => e.MethodName), new("Ödeme", e => e.Payments.Count), new("Etkin", e => e.IsActive)];
    protected override Expression<Func<PaymentMethod, bool>> Search(string p) => e => EF.Functions.Like(e.MethodName, p);
    protected override string Describe(PaymentMethod e) => e.MethodName;
    protected override PaymentMethodForm ToForm(PaymentMethod e) => new() { MethodName = e.MethodName, IsActive = e.IsActive };

    protected override async Task ValidateAsync(PaymentMethodForm f, PaymentMethod? existing, AdminScope scope, ModelStateDictionary state, CancellationToken ct)
    {
        var id = existing?.PaymentMethodId ?? 0;
        if (f.MethodName is { } n && await Db.PaymentMethods.AnyAsync(m => m.PaymentMethodId != id && m.MethodName == n.Trim(), ct))
            AddError(state, nameof(f.MethodName), "Bu ödeme yöntemi zaten var.");
    }

    protected override Task ApplyAsync(PaymentMethodForm f, PaymentMethod e, AdminScope scope, bool isNew, CancellationToken ct)
    {
        e.MethodName = f.MethodName!.Trim();
        e.IsActive = f.IsActive;
        return Task.CompletedTask;
    }
}

/// <summary>Salt okunur ekranların ortak tabanı: form yok, yalnızca liste ve ayrıntı.</summary>
public abstract class ReadOnlyAdmin<TEntity>(KuryeOpsDbContext db, IAuditService audit) : AdminResource<TEntity, NoForm>(db, audit)
    where TEntity : class, new()
{
    public override bool ReadOnly => true;
    protected override NoForm ToForm(TEntity entity) => new();
    protected override Task ApplyAsync(NoForm form, TEntity entity, AdminScope scope, bool isNew, CancellationToken ct) => Task.CompletedTask;
}

public class InvoiceAdmin(KuryeOpsDbContext db, IAuditService audit) : ReadOnlyAdmin<Invoice>(db, audit)
{
    public override string Key => "faturalar";
    public override string Title => "Faturalar";
    public override string Singular => "fatura";
    public override string Group => "Ticari";
    public override string Description => "Kesilen faturalar (salt okunur).";

    protected override IReadOnlyList<Column> Columns =>
    [
        new("Fatura no", e => e.InvoiceNo),
        new("Konu", e => e.Order != null ? "Sipariş " + e.Order.OrderNo : "Abonelik " + e.PeriodStart),
        new("Mağaza", e => e.Merchant != null ? e.Merchant.MerchantName : e.Order != null && e.Order.Merchant != null ? e.Order.Merchant.MerchantName : null),
        new("Tarih", e => e.IssueDate), new("Ara toplam", e => e.Subtotal, Plain2), new("Vergi", e => e.TaxAmount, Plain2), new("Toplam", e => e.Total, Plain2),
        new("Para birimi", e => e.Currency)
    ];

    protected override int DefaultSort => 3;
    protected override bool DefaultDesc => true;
    protected override string? DateRangeLabel => "Fatura tarihi";
    protected override Expression<Func<Invoice, bool>> InRange(DateOnly? from, DateOnly? to) =>
        e => (from == null || e.IssueDate >= from) && (to == null || e.IssueDate <= to);
    // Sipariş faturası TRY, aylık abonelik faturası USD: tutar para birimi sütunuyla birlikte okunur.
    private static AdminCell Plain2(object? v) => new(v is decimal d ? d.ToString("N2", new System.Globalization.CultureInfo("tr-TR")) : "—", Numeric: true);

    protected override IReadOnlyList<(string, string, Expression<Func<Invoice, bool>>)> Filters =>
        [("orders", "Sipariş faturaları", e => e.OrderId != null), ("subscriptions", "Aylık abonelik faturaları", e => e.PeriodStart != null)];

    protected override Expression<Func<Invoice, bool>> Search(string p) =>
        e => EF.Functions.Like(e.InvoiceNo, p) || (e.Order != null && EF.Functions.Like(e.Order.OrderNo, p)) || (e.Merchant != null && EF.Functions.Like(e.Merchant.MerchantName, p));
    protected override string Describe(Invoice e) => "Fatura " + e.InvoiceNo;
    protected override IReadOnlyList<AdminLink> DetailLinks(Invoice e) => e.OrderId is int id ? [new AdminLink("Siparişe git", $"/Orders/Details/{id}")] : [];
}

public class PaymentAdmin(KuryeOpsDbContext db, IAuditService audit) : ReadOnlyAdmin<Payment>(db, audit)
{
    public override string Key => "odemeler";
    public override string Title => "Ödemeler";
    public override string Singular => "ödeme";
    public override string Group => "Ticari";
    public override string Description => "Sipariş ödemeleri (salt okunur).";

    private static readonly (string, string, string?)[] Status = [("Pending", "Bekliyor", "warn"), ("Paid", "Ödendi", "ok"), ("Failed", "Başarısız", "bad"), ("Refunded", "İade edildi", null)];

    protected override IReadOnlyList<Column> Columns =>
    [
        new("Sipariş", e => e.Order.OrderNo), new("Yöntem", e => e.PaymentMethod.MethodName), new("Tutar", e => e.Amount, Money()),
        new("Durum", e => e.Status, Badge(Status)), new("Ödendi", e => e.PaidAt)
    ];

    protected override int DefaultSort => 4;
    protected override bool DefaultDesc => true;
    protected override IReadOnlyList<(string, string, Expression<Func<Payment, bool>>)> Filters =>
        Status.Select(s => (s.Item1, s.Item2, (Expression<Func<Payment, bool>>)(e => e.Status == s.Item1))).ToList();
    protected override Expression<Func<Payment, bool>> Search(string p) => e => EF.Functions.Like(e.Order.OrderNo, p);
    protected override string Describe(Payment e) => $"Ödeme #{e.PaymentId}";
    protected override IReadOnlyList<AdminLink> DetailLinks(Payment e) => [new AdminLink("Siparişe git", $"/Orders/Details/{e.OrderId}")];
}
