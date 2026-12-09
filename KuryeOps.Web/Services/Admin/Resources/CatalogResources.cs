using System.Linq.Expressions;
using KuryeOps.Web.Data;
using KuryeOps.Web.Models.Entities;
using KuryeOps.Web.Models.ViewModels.Admin;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.EntityFrameworkCore;

namespace KuryeOps.Web.Services.Admin.Resources;

public class MerchantAdmin(KuryeOpsDbContext db, IAuditService audit) : AdminResource<Merchant, MerchantForm>(db, audit)
{
    public override string Key => "magazalar";
    public override string Title => "Mağazalar";
    public override string Singular => "mağaza";
    public override string Group => "Katalog";
    public override string Description => "API ile sipariş gönderen mağazalar ve sektör profilleri.";

    protected override IReadOnlyList<Column> Columns =>
    [
        new("Mağaza", e => e.MerchantName),
        new("Bölge", e => e.Zone.ZoneName),
        new("Sektör", e => e.SectorProfile == null ? null : e.SectorProfile.ProfileName),
        new("Telefon", e => e.Phone),
        new("Sipariş", e => e.Orders.Count),
        new("Etkin", e => e.IsActive)
    ];

    protected override Expression<Func<Merchant, bool>> Search(string p) => e => EF.Functions.Like(e.MerchantName, p);
    protected override string Describe(Merchant e) => e.MerchantName;

    protected override MerchantForm ToForm(Merchant e) => new()
    {
        MerchantName = e.MerchantName, Phone = e.Phone, ZoneId = e.ZoneId, SectorProfileId = e.SectorProfileId, AddressLine = e.AddressLine, IsActive = e.IsActive
    };

    protected override async Task ValidateAsync(MerchantForm f, Merchant? existing, AdminScope scope, ModelStateDictionary state, CancellationToken ct)
    {
        var id = existing?.MerchantId ?? 0;
        if (f.MerchantName is { } n && await Db.Merchants.AnyAsync(m => m.MerchantId != id && m.MerchantName == n.Trim(), ct))
            AddError(state, nameof(f.MerchantName), "Bu ada sahip bir mağaza zaten var.");
    }

    protected override Task ApplyAsync(MerchantForm f, Merchant e, AdminScope scope, bool isNew, CancellationToken ct)
    {
        e.MerchantName = f.MerchantName!.Trim();
        e.Phone = string.IsNullOrWhiteSpace(f.Phone) ? null : f.Phone.Trim();
        e.ZoneId = f.ZoneId!.Value;
        e.SectorProfileId = f.SectorProfileId;
        e.AddressLine = string.IsNullOrWhiteSpace(f.AddressLine) ? null : f.AddressLine.Trim();
        e.IsActive = f.IsActive;
        return Task.CompletedTask;
    }

    protected override async Task<AdminOptions> LoadOptionsAsync(AdminScope scope, CancellationToken ct) => new()
    {
        ["zones"] = Choices.From(await Db.Zones.Where(z => z.IsActive).OrderBy(z => z.ZoneName).ToListAsync(ct), z => z.ZoneId, z => z.ZoneName),
        ["profiles"] = Choices.From(await Db.SectorProfiles.Where(p => p.IsActive).OrderBy(p => p.ProfileName).ToListAsync(ct), p => p.SectorProfileId, p => p.ProfileName)
    };
}

public class ProductCategoryAdmin(KuryeOpsDbContext db, IAuditService audit) : AdminResource<ProductCategory, ProductCategoryForm>(db, audit)
{
    public override string Key => "urun-kategorileri";
    public override string Title => "Ürün kategorileri";
    public override string Singular => "kategori";
    public override string Group => "Katalog";

    protected override IReadOnlyList<Column> Columns => [new("Kategori", e => e.CategoryName), new("Ürün", e => e.Products.Count)];
    protected override Expression<Func<ProductCategory, bool>> Search(string p) => e => EF.Functions.Like(e.CategoryName, p);
    protected override string Describe(ProductCategory e) => e.CategoryName;
    protected override ProductCategoryForm ToForm(ProductCategory e) => new() { CategoryName = e.CategoryName };

    protected override async Task ValidateAsync(ProductCategoryForm f, ProductCategory? existing, AdminScope scope, ModelStateDictionary state, CancellationToken ct)
    {
        var id = existing?.ProductCategoryId ?? 0;
        if (f.CategoryName is { } n && await Db.ProductCategories.AnyAsync(c => c.ProductCategoryId != id && c.CategoryName == n.Trim(), ct))
            AddError(state, nameof(f.CategoryName), "Bu ada sahip bir kategori zaten var.");
    }

    protected override Task ApplyAsync(ProductCategoryForm f, ProductCategory e, AdminScope scope, bool isNew, CancellationToken ct)
    {
        e.CategoryName = f.CategoryName!.Trim();
        return Task.CompletedTask;
    }
}

/// <summary>Ürünler: Admin tüm mağazaları, mağaza personeli yalnızca kendi mağazasını görür (başkasının ürünü 404).</summary>
public class ProductAdmin(KuryeOpsDbContext db, IAuditService audit) : AdminResource<Product, ProductForm>(db, audit)
{
    public override string Key => "urunler";
    public override string Title => "Ürünler";
    public override string Singular => "ürün";
    public override string Group => "Katalog";
    public override bool AllowMerchantStaff => true;
    public override string Description => "Mağaza ürünleri, fiyat ve stok.";

    protected override IQueryable<Product> Scoped(IQueryable<Product> q, AdminScope scope) =>
        scope.IsAdmin || scope.MerchantId is not int m ? q : q.Where(p => p.MerchantId == m);

    protected override IReadOnlyList<Column> Columns =>
    [
        new("Ürün", e => e.ProductName),
        new("SKU", e => e.Sku),
        new("Mağaza", e => e.Merchant.MerchantName),
        new("Kategori", e => e.ProductCategory.CategoryName),
        new("Fiyat", e => e.Price, Money()),
        new("Stok", e => e.StockQty, v => v is 0 ? new AdminCell("Tükendi", "bad") : new AdminCell(Plain(v), Numeric: true)),
        new("Satışta", e => e.IsActive)
    ];

    protected override IReadOnlyList<(string, string, Expression<Func<Product, bool>>)> Filters =>
        [("out", "Stokta olmayan", e => e.StockQty == 0), ("low", "Stok 10'un altında", e => e.StockQty < 10)];

    protected override Expression<Func<Product, bool>> Search(string p) =>
        e => EF.Functions.Like(e.ProductName, p) || EF.Functions.Like(e.Sku, p);

    protected override string Describe(Product e) => $"{e.ProductName} ({e.Sku})";

    protected override ProductForm ToForm(Product e) => new()
    {
        MerchantId = e.MerchantId, ProductCategoryId = e.ProductCategoryId, ProductName = e.ProductName, Sku = e.Sku,
        Price = e.Price, WeightKg = e.WeightKg, StockQty = e.StockQty, IsActive = e.IsActive
    };

    protected override Task PrefillAsync(ProductForm f, IReadOnlyDictionary<string, string?> prefill, AdminScope scope, CancellationToken ct)
    {
        if (!scope.IsAdmin && scope.MerchantId is int m) f.MerchantId = m;
        return Task.CompletedTask;
    }

    protected override async Task ValidateAsync(ProductForm f, Product? existing, AdminScope scope, ModelStateDictionary state, CancellationToken ct)
    {
        // Mağaza personeli formdaki mağazayı değiştiremez: kendi mağazası dışı reddedilir.
        if (!scope.IsAdmin && scope.MerchantId is int own && f.MerchantId != own)
            AddError(state, nameof(f.MerchantId), "Yalnızca kendi mağazanıza ürün ekleyebilirsiniz.");
        var id = existing?.ProductId ?? 0;
        if (f.MerchantId is int m && f.Sku is { } sku && await Db.Products.AnyAsync(p => p.ProductId != id && p.MerchantId == m && p.Sku == sku.Trim(), ct))
            AddError(state, nameof(f.Sku), "Bu mağazada aynı stok kodlu bir ürün var.");
    }

    protected override Task ApplyAsync(ProductForm f, Product e, AdminScope scope, bool isNew, CancellationToken ct)
    {
        e.MerchantId = f.MerchantId!.Value;
        e.ProductCategoryId = f.ProductCategoryId!.Value;
        e.ProductName = f.ProductName!.Trim();
        e.Sku = f.Sku!.Trim();
        e.Price = Math.Round(f.Price, 2);
        e.WeightKg = Math.Round(f.WeightKg, 2);
        e.StockQty = f.StockQty;
        e.IsActive = f.IsActive;
        return Task.CompletedTask;
    }

    protected override async Task<AdminOptions> LoadOptionsAsync(AdminScope scope, CancellationToken ct) => new()
    {
        ["merchants"] = Choices.From(await Db.Merchants.Where(m => scope.IsAdmin || m.MerchantId == scope.MerchantId).OrderBy(m => m.MerchantName).ToListAsync(ct),
            m => m.MerchantId, m => m.MerchantName),
        ["categories"] = Choices.From(await Db.ProductCategories.OrderBy(c => c.CategoryName).ToListAsync(ct), c => c.ProductCategoryId, c => c.CategoryName)
    };
}
