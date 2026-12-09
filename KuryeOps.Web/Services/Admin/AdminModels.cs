using Microsoft.AspNetCore.Mvc.Rendering;

namespace KuryeOps.Web.Services.Admin;

/// <summary>İsteği yapan kullanıcının yönetim kapsamı. MerchantId yalnızca mağaza personelinde dolu.</summary>
public sealed record AdminScope(string? UserId, bool IsAdmin, bool IsDispatcher, int? MerchantId)
{
    public bool IsOperations => IsAdmin || IsDispatcher;
}

public sealed record AdminListQuery(string? Search, int Page = 1, int? Sort = null, bool Desc = false,
    string? Filter = null, DateOnly? From = null, DateOnly? To = null);

/// <summary>Tablo hücresi: metin ve isteğe bağlı rozet sınıfı (ok/warn/bad).</summary>
public sealed record AdminCell(string Text, string? Badge = null, bool Numeric = false);

public sealed record AdminRow(string Id, IReadOnlyList<AdminCell> Cells, bool Inactive);

public sealed record AdminFilterOption(string Key, string Label);

public sealed record AdminListPage(
    IReadOnlyList<string> Headers, IReadOnlyList<AdminRow> Rows, int Total, int Page, int PageSize,
    AdminListQuery Query, IReadOnlyList<AdminFilterOption> Filters, bool HasDateRange, string? DateRangeLabel)
{
    public int PageCount => Math.Max(1, (int)Math.Ceiling(Total / (double)PageSize));
}

public sealed record AdminResult(bool Ok, string? Error = null, string? Id = null)
{
    public static AdminResult Invalid { get; } = new(false);
    public static AdminResult NotFound { get; } = new(false, "Kayıt bulunamadı.");
}

public sealed record AdminDetailSection(string Title, IReadOnlyList<string> Headers, IReadOnlyList<IReadOnlyList<string>> Rows, string? Empty = null);

/// <summary>Bir kaydın salt okunur görünümü (alanlar + ilişkili listeler + ek bağlantılar).</summary>
public sealed record AdminDetail(string Title, IReadOnlyList<KeyValuePair<string, string>> Fields,
    IReadOnlyList<AdminDetailSection> Sections, IReadOnlyList<AdminLink> Links);

public sealed record AdminLink(string Label, string Url, bool Primary = false);

public sealed class AdminOptions : Dictionary<string, IReadOnlyList<SelectListItem>>;

/// <summary>Formdaki açılır liste / çoklu seçim alanının seçenek anahtarı (AdminOptions içinde).</summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class LookupAttribute(string key) : Attribute
{
    public string Key { get; } = key;
}

/// <summary>Alan yalnızca yeni kayıtta düzenlenir; düzenlemede salt okunur görünür.</summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class CreateOnlyAttribute : Attribute;
