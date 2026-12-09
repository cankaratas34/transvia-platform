using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace KuryeOps.Web.Services.Admin;

/// <summary>
/// Bir yönetim ekranı (liste + form + silme). Somut sınıflar <see cref="AdminResource{TEntity,TForm}"/>'dan türer;
/// controller ve görünümler yalnızca bu arayüzü bilir.
/// </summary>
public interface IAdminResource
{
    string Key { get; }
    string Title { get; }
    string Singular { get; }
    string Group { get; }
    string? Description { get; }
    bool AdminOnly { get; }
    bool AllowMerchantStaff { get; }
    bool CanCreate { get; }
    bool CanEdit { get; }
    bool CanDelete { get; }
    bool HasDetail { get; }
    bool SoftDelete { get; }
    bool HasFileUpload { get; }
    Type FormType { get; }

    bool IsAllowed(AdminScope scope);
    Task<object> NewFormAsync(AdminScope scope, IReadOnlyDictionary<string, string?> prefill, CancellationToken ct);
    Task<AdminListPage> ListAsync(AdminScope scope, AdminListQuery query, CancellationToken ct);
    Task<object?> GetFormAsync(AdminScope scope, string id, CancellationToken ct);
    Task<AdminOptions> OptionsAsync(AdminScope scope, CancellationToken ct);
    Task<AdminResult> SaveAsync(AdminScope scope, string? id, object form, ModelStateDictionary state, CancellationToken ct);
    Task<AdminResult> DeleteAsync(AdminScope scope, string id, CancellationToken ct);
    Task<AdminDetail?> DetailAsync(AdminScope scope, string id, CancellationToken ct);
}

/// <summary>Kayıtlı tüm yönetim ekranları; menü ve controller buradan bulur.</summary>
public sealed class AdminRegistry(IEnumerable<IAdminResource> resources)
{
    public static readonly string[] GroupOrder = ["Filo", "Bölgeler ve merkezler", "Operasyon", "Katalog", "Ticari", "Diğer"];

    private readonly IReadOnlyList<IAdminResource> all = resources.ToList();

    public IReadOnlyList<IAdminResource> All => all;

    public IAdminResource? Find(string key) => all.FirstOrDefault(r => string.Equals(r.Key, key, StringComparison.OrdinalIgnoreCase));

    public IReadOnlyList<IGrouping<string, IAdminResource>> MenuFor(AdminScope scope) => all
        .Where(r => r.IsAllowed(scope))
        .GroupBy(r => r.Group)
        .OrderBy(g => Array.IndexOf(GroupOrder, g.Key) is var i && i < 0 ? 99 : i)
        .ToList();
}
