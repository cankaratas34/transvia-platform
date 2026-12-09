using System.Linq.Expressions;
using KuryeOps.Web.Data;
using KuryeOps.Web.Models.Entities;
using KuryeOps.Web.Models.ViewModels.Admin;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.EntityFrameworkCore;

namespace KuryeOps.Web.Services.Admin.Resources;

public class PackageTypeAdmin(KuryeOpsDbContext db, IAuditService audit) : AdminResource<PackageType, PackageTypeForm>(db, audit)
{
    public override string Key => "paket-tipleri";
    public override string Title => "Paket tipleri";
    public override string Singular => "paket tipi";
    public override string Group => "Katalog";
    public override string Description => "Siparişlerde seçilen koli boyutları ve ağırlık sınırları.";

    protected override IReadOnlyList<Column> Columns =>
    [
        new("Paket tipi", e => e.TypeName),
        new("Azami ağırlık (kg)", e => e.MaxWeightKg),
        new("Kırılabilir", e => e.IsFragile),
        new("Sipariş", e => e.Orders.Count)
    ];

    protected override Expression<Func<PackageType, bool>> Search(string p) => e => EF.Functions.Like(e.TypeName, p);
    protected override string Describe(PackageType e) => e.TypeName;

    protected override PackageTypeForm ToForm(PackageType e) => new() { TypeName = e.TypeName, MaxWeightKg = e.MaxWeightKg, IsFragile = e.IsFragile };

    protected override Task ApplyAsync(PackageTypeForm f, PackageType e, AdminScope scope, bool isNew, CancellationToken ct)
    {
        e.TypeName = f.TypeName!.Trim();
        e.MaxWeightKg = f.MaxWeightKg;
        e.IsFragile = f.IsFragile;
        return Task.CompletedTask;
    }

    protected override async Task ValidateAsync(PackageTypeForm f, PackageType? existing, AdminScope scope, ModelStateDictionary state, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(f.TypeName)) return;
        var name = f.TypeName.Trim().ToLower(Tr);
        var id = existing?.PackageTypeId ?? 0;
        // Bellek içi sağlayıcı ve SQL Server aynı sonucu versin diye karşılaştırma bellekte (tablo küçük).
        var names = await Db.PackageTypes.Where(p => p.PackageTypeId != id).Select(p => p.TypeName).ToListAsync(ct);
        if (names.Any(n => n.ToLower(Tr) == name)) AddError(state, nameof(f.TypeName), "Bu ada sahip bir paket tipi zaten var.");
    }

    private static readonly System.Globalization.CultureInfo Tr = System.Globalization.CultureInfo.GetCultureInfo("tr-TR");
}
