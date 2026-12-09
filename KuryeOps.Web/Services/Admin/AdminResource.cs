using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Linq.Expressions;
using System.Reflection;
using KuryeOps.Web.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace KuryeOps.Web.Services.Admin;

/// <summary>
/// Yönetim ekranlarının ortak servisi (BaseService): liste (arama, 20'şer sayfa, sıralama), form (ViewModel ↔ varlık),
/// silme kuralı ve denetim kaydı. Somut sınıf yalnızca sütunları, aramayı ve ViewModel eşlemesini tanımlar.
/// Silme: varlıkta IsActive varsa pasife çekilir (tekrar basılırsa etkinleşir); yoksa bağlı kayıt yoksa silinir,
/// varsa Türkçe engel mesajı döner. Form hiçbir zaman varlığa doğrudan bağlanmaz (overposting yok).
/// </summary>
public abstract class AdminResource<TEntity, TForm>(KuryeOpsDbContext db, IAuditService audit) : IAdminResource
    where TEntity : class, new()
    where TForm : class, new()
{
    public const int PageSize = 20;
    public const string ReferencedMessage = "Bu kayıt kullanıldığı için silinemez";
    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

    protected KuryeOpsDbContext Db => db;
    protected IAuditService AuditLog => audit;

    public abstract string Key { get; }
    public abstract string Title { get; }
    public abstract string Singular { get; }
    public abstract string Group { get; }
    public virtual string? Description => null;
    public virtual bool AdminOnly => true;
    public virtual bool AllowMerchantStaff => false;
    public virtual bool ReadOnly => false;
    public virtual bool CanCreate => !ReadOnly;
    public virtual bool CanEdit => !ReadOnly;
    public virtual bool CanDelete => !ReadOnly;
    public virtual bool HasDetail => ReadOnly;
    public virtual bool HasFileUpload => false;
    public bool SoftDelete => ActiveProperty is not null;
    public Type FormType => typeof(TForm);

    private IEntityType EntityType => db.Model.FindEntityType(typeof(TEntity))!;
    private IProperty KeyProperty => EntityType.FindPrimaryKey()!.Properties[0];
    private IProperty? ActiveProperty => EntityType.FindProperty("IsActive") is { } p && p.ClrType == typeof(bool) ? p : null;

    public virtual bool IsAllowed(AdminScope scope) =>
        scope.IsAdmin || (!AdminOnly && scope.IsDispatcher) || (AllowMerchantStaff && scope.MerchantId is not null);

    // ---------- somut sınıfın tanımladıkları ----------

    /// <summary>Liste sütunu. İsteğe bağlı gezinme özelliği için "e.Hub == null ? null : e.Hub.HubName" yazılır.</summary>
    protected sealed record Column(string Header, Expression<Func<TEntity, object?>> Value, Func<object?, AdminCell>? Format = null, bool Sortable = true);

    protected abstract IReadOnlyList<Column> Columns { get; }
    /// <summary>Arama koşulu; <paramref name="pattern"/> hazır LIKE kalıbıdır ("%terim%"): EF.Functions.Like(e.Ad, pattern).</summary>
    protected abstract Expression<Func<TEntity, bool>> Search(string pattern);
    protected abstract TForm ToForm(TEntity entity);
    protected abstract Task ApplyAsync(TForm form, TEntity entity, AdminScope scope, bool isNew, CancellationToken ct);
    protected abstract string Describe(TEntity entity);

    protected virtual int DefaultSort => 0;
    protected virtual bool DefaultDesc => false;
    protected virtual IReadOnlyList<(string Key, string Label, Expression<Func<TEntity, bool>> Predicate)> Filters => [];
    protected virtual string? DateRangeLabel => null;
    protected virtual Expression<Func<TEntity, bool>>? InRange(DateOnly? from, DateOnly? to) => null;
    /// <summary>Kapsam süzgeci (ör. mağaza personeli yalnız kendi mağazası). Kapsam dışı kayıt 404 olur.</summary>
    protected virtual IQueryable<TEntity> Scoped(IQueryable<TEntity> query, AdminScope scope) => query;
    /// <summary>Düzenleme için yüklenecek ilişkiler (ör. çoklu seçim koleksiyonları).</summary>
    protected virtual IQueryable<TEntity> ForEdit(IQueryable<TEntity> query) => query;
    protected virtual Task ValidateAsync(TForm form, TEntity? existing, AdminScope scope, ModelStateDictionary state, CancellationToken ct) => Task.CompletedTask;
    protected virtual Task<AdminOptions> LoadOptionsAsync(AdminScope scope, CancellationToken ct) => Task.FromResult(new AdminOptions());
    protected virtual Task PrefillAsync(TForm form, IReadOnlyDictionary<string, string?> prefill, AdminScope scope, CancellationToken ct) => Task.CompletedTask;
    /// <summary>Kayıt veritabanına yazıldıktan sonra (ör. dosyayı diske yazmak). Denetim özetine eklenecek metni döndürebilir.</summary>
    protected virtual Task<string?> AfterSaveAsync(TEntity entity, TForm form, bool isNew, CancellationToken ct) => Task.FromResult<string?>(null);
    /// <summary>Silmeye özel engel (ör. sistemin kullandığı kayıt). Metin dönerse silinmez.</summary>
    protected virtual Task<string?> DeleteGuardAsync(TEntity entity, CancellationToken ct) => Task.FromResult<string?>(null);
    /// <summary>Kalıcı silmeden sonra (ör. diskteki dosyayı silmek).</summary>
    protected virtual void AfterDelete(TEntity entity) { }
    protected virtual Task<IReadOnlyList<AdminDetailSection>> DetailSectionsAsync(TEntity entity, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<AdminDetailSection>>([]);
    protected virtual IReadOnlyList<AdminLink> DetailLinks(TEntity entity) => [];

    // ---------- IAdminResource ----------

    public async Task<object> NewFormAsync(AdminScope scope, IReadOnlyDictionary<string, string?> prefill, CancellationToken ct)
    {
        var form = new TForm();
        await PrefillAsync(form, prefill, scope, ct);
        return form;
    }

    public async Task<AdminOptions> OptionsAsync(AdminScope scope, CancellationToken ct) => await LoadOptionsAsync(scope, ct);

    public async Task<AdminListPage> ListAsync(AdminScope scope, AdminListQuery query, CancellationToken ct)
    {
        var q = Scoped(db.Set<TEntity>().AsNoTracking(), scope);
        if (!string.IsNullOrWhiteSpace(query.Search)) q = q.Where(Search(LikePattern(query.Search)));
        if (Filters.FirstOrDefault(f => f.Key == query.Filter) is { Predicate: not null } filter) q = q.Where(filter.Predicate);
        if ((query.From is not null || query.To is not null) && InRange(query.From, query.To) is { } range) q = q.Where(range);

        var total = await q.CountAsync(ct);
        var pageCount = Math.Max(1, (int)Math.Ceiling(total / (double)PageSize));
        var page = Math.Clamp(query.Page, 1, pageCount);
        var sort = query.Sort is int s && s >= 0 && s < Columns.Count && Columns[s].Sortable ? s : DefaultSort;
        var desc = query.Sort is null ? DefaultDesc : query.Desc;

        var ordered = OrderBy(q, Columns[sort].Value, desc, then: false);
        ordered = OrderBy(ordered, KeyLambda(), desc, then: true);
        var raw = await ordered.Skip((page - 1) * PageSize).Take(PageSize).Select(RowProjection()).ToListAsync(ct);

        var rows = raw.Select(r => new AdminRow(
            Convert.ToString(r[0], CultureInfo.InvariantCulture)!,
            Columns.Select((c, i) => (c.Format ?? DefaultFormat)(r[i + 2])).ToList(),
            Inactive: r[1] is false)).ToList();

        return new AdminListPage(Columns.Select(c => c.Header).ToList(), rows, total, page, PageSize,
            query with { Page = page, Sort = sort, Desc = desc },
            Filters.Select(f => new AdminFilterOption(f.Key, f.Label)).ToList(), DateRangeLabel is not null, DateRangeLabel);
    }

    public async Task<object?> GetFormAsync(AdminScope scope, string id, CancellationToken ct) =>
        await FindAsync(scope, id, ct) is { } entity ? ToForm(entity) : null;

    public async Task<AdminResult> SaveAsync(AdminScope scope, string? id, object form, ModelStateDictionary state, CancellationToken ct)
    {
        if ((id is null && !CanCreate) || (id is not null && !CanEdit)) return new AdminResult(false, "Bu kayıt düzenlenemez.");
        var input = (TForm)form;
        TEntity? entity = null;
        if (id is not null && (entity = await FindAsync(scope, id, ct)) is null) return AdminResult.NotFound;

        await ValidateAsync(input, entity, scope, state, ct);
        if (!state.IsValid) return AdminResult.Invalid;

        var isNew = entity is null;
        entity ??= new TEntity();
        await ApplyAsync(input, entity, scope, isNew, ct);
        if (isNew) db.Set<TEntity>().Add(entity);
        var changes = isNew ? Describe(entity) : Changes(entity);

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            db.ChangeTracker.Clear();
            return new AdminResult(false, "Kayıt kaydedilemedi: veritabanı kuralına uymuyor (aynı ad, geçersiz ilişki ya da aralık dışı değer).");
        }

        var key = KeyOf(entity);
        if (await AfterSaveAsync(entity, input, isNew, ct) is { } extra) changes = string.IsNullOrEmpty(changes) ? extra : changes + "; " + extra;
        if (isNew || changes.Length > 0)
            await audit.LogAsync(scope.UserId, isNew ? "Ekle" : "Güncelle", typeof(TEntity).Name, key,
                isNew ? changes : $"{Describe(entity)}: {changes}", ct);
        return new AdminResult(true, null, key);
    }

    public async Task<AdminResult> DeleteAsync(AdminScope scope, string id, CancellationToken ct)
    {
        if (!CanDelete) return new AdminResult(false, "Bu kayıt silinemez.");
        if (await FindAsync(scope, id, ct) is not { } entity) return AdminResult.NotFound;
        if (await DeleteGuardAsync(entity, ct) is { } guard) return new AdminResult(false, guard);
        var key = KeyOf(entity);
        var name = Describe(entity);

        if (ActiveProperty is { } active)
        {
            var property = db.Entry(entity).Property(active.Name);
            var nowActive = !(bool)property.CurrentValue!;
            property.CurrentValue = nowActive;
            await db.SaveChangesAsync(ct);
            await audit.LogAsync(scope.UserId, nowActive ? "Etkinleştir" : "Pasifleştir", typeof(TEntity).Name, key, name, ct);
            return new AdminResult(true, null, key);
        }

        var references = await ReferencesAsync(entity, ct);
        if (references.Count > 0)
            return new AdminResult(false, $"{ReferencedMessage}; bağlı kayıtlar: {string.Join(", ", references)}.");

        db.Remove(entity);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            db.ChangeTracker.Clear();
            return new AdminResult(false, ReferencedMessage + ".");
        }
        AfterDelete(entity);
        await audit.LogAsync(scope.UserId, "Sil", typeof(TEntity).Name, key, name, ct);
        return new AdminResult(true, null, key);
    }

    public async Task<AdminDetail?> DetailAsync(AdminScope scope, string id, CancellationToken ct)
    {
        if (await FindAsync(scope, id, ct) is not { } entity) return null;
        var values = await Scoped(db.Set<TEntity>().AsNoTracking(), scope).Where(KeyEquals(KeyOf(entity))!)
            .Select(RowProjection()).SingleAsync(ct);
        var fields = Columns.Select((c, i) => new KeyValuePair<string, string>(c.Header, (c.Format ?? DefaultFormat)(values[i + 2]).Text)).ToList();
        return new AdminDetail(Describe(entity), fields, await DetailSectionsAsync(entity, ct), DetailLinks(entity));
    }

    // ---------- yardımcılar ----------

    protected async Task<TEntity?> FindAsync(AdminScope scope, string id, CancellationToken ct) =>
        KeyEquals(id) is { } match ? await Scoped(ForEdit(db.Set<TEntity>()), scope).FirstOrDefaultAsync(match, ct) : null;

    protected string KeyOf(TEntity entity) =>
        Convert.ToString(db.Entry(entity).Property(KeyProperty.Name).CurrentValue, CultureInfo.InvariantCulture)!;

    private Expression<Func<TEntity, bool>>? KeyEquals(string id)
    {
        object value;
        try { value = Convert.ChangeType(id, KeyProperty.ClrType, CultureInfo.InvariantCulture); }
        catch (Exception e) when (e is FormatException or OverflowException or InvalidCastException) { return null; }
        var p = Expression.Parameter(typeof(TEntity), "e");
        return Expression.Lambda<Func<TEntity, bool>>(
            Expression.Equal(Expression.Property(p, KeyProperty.Name), Expression.Constant(value, KeyProperty.ClrType)), p);
    }

    private LambdaExpression KeyLambda()
    {
        var p = Expression.Parameter(typeof(TEntity), "e");
        return Expression.Lambda(Expression.Property(p, KeyProperty.Name), p);
    }

    /// <summary>Tek SQL sorgusunda [anahtar, etkin mi, sütun1, sütun2, ...] dizisi.</summary>
    private Expression<Func<TEntity, object?[]>> RowProjection()
    {
        var p = Expression.Parameter(typeof(TEntity), "e");
        var items = new List<Expression>
        {
            Expression.Convert(Expression.Property(p, KeyProperty.Name), typeof(object)),
            ActiveProperty is { } a ? Expression.Convert(Expression.Property(p, a.Name), typeof(object)) : Expression.Constant(true, typeof(object))
        };
        items.AddRange(Columns.Select(c => (Expression)Expression.Convert(new Rebind(c.Value.Parameters[0], p).Visit(c.Value.Body)!, typeof(object))));
        return Expression.Lambda<Func<TEntity, object?[]>>(Expression.NewArrayInit(typeof(object), items), p);
    }

    private static IQueryable<TEntity> OrderBy(IQueryable<TEntity> query, LambdaExpression column, bool desc, bool then)
    {
        var body = column.Body is UnaryExpression { NodeType: ExpressionType.Convert } u ? u.Operand : column.Body;
        var lambda = Expression.Lambda(body, column.Parameters);
        var method = (then, desc) switch
        {
            (false, false) => nameof(Queryable.OrderBy), (false, true) => nameof(Queryable.OrderByDescending),
            (true, false) => nameof(Queryable.ThenBy), _ => nameof(Queryable.ThenByDescending)
        };
        var call = Expression.Call(typeof(Queryable), method, [typeof(TEntity), body.Type], query.Expression, Expression.Quote(lambda));
        return query.Provider.CreateQuery<TEntity>(call);
    }

    private string Changes(TEntity entity)
    {
        var labels = typeof(TForm).GetProperties()
            .ToDictionary(p => p.Name, p => p.GetCustomAttribute<DisplayAttribute>()?.GetName() ?? p.Name);
        return string.Join("; ", db.Entry(entity).Properties
            .Where(p => p.IsModified && !Equals(p.OriginalValue, p.CurrentValue))
            .Select(p => $"{labels.GetValueOrDefault(p.Metadata.Name, p.Metadata.Name)}: '{Plain(p.OriginalValue)}' → '{Plain(p.CurrentValue)}'"));
    }

    private async Task<List<string>> ReferencesAsync(TEntity entity, CancellationToken ct)
    {
        var found = new List<string>();
        foreach (var nav in db.Entry(entity).Navigations)
        {
            var principalSide = nav.Metadata switch
            {
                INavigation n => !n.IsOnDependent,
                ISkipNavigation => true,
                _ => false
            };
            if (!principalSide) continue;
            var query = nav switch
            {
                CollectionEntry c => c.Query(),
                ReferenceEntry r => r.Query(),
                _ => null
            };
            if (query is not null && await AnyAsync(query, ct))
                found.Add(EntityLabels.PluralOf(nav.Metadata.TargetEntityType.ClrType.Name));
        }
        return found;
    }

    private static readonly MethodInfo AnyAsyncMethod = typeof(EntityFrameworkQueryableExtensions).GetMethods()
        .Single(m => m.Name == nameof(EntityFrameworkQueryableExtensions.AnyAsync) && m.GetParameters().Length == 2);

    private static Task<bool> AnyAsync(IQueryable query, CancellationToken ct) =>
        (Task<bool>)AnyAsyncMethod.MakeGenericMethod(query.ElementType).Invoke(null, [query, ct])!;

    protected static string Plain(object? value) => value switch
    {
        null => "",
        bool b => b ? "Evet" : "Hayır",
        DateTime d => d.ToString("dd.MM.yyyy HH:mm", Tr),
        DateOnly d => d.ToString("dd.MM.yyyy", Tr),
        TimeOnly t => t.ToString("HH:mm", Tr),
        decimal m => m.ToString("0.##", Tr),
        IFormattable f => f.ToString(null, Tr),
        _ => value.ToString() ?? ""
    };

    protected static AdminCell DefaultFormat(object? value) => value switch
    {
        null => new AdminCell("—"),
        bool b => new AdminCell(b ? "Evet" : "Hayır", b ? "ok" : null),
        decimal or int or long or double or byte => new AdminCell(Plain(value), Numeric: true),
        DateTime or DateOnly or TimeOnly => new AdminCell(Plain(value), Numeric: true),
        _ => new AdminCell(Plain(value))
    };

    protected static Func<object?, AdminCell> Money(string currency = "₺") =>
        v => v is decimal m ? new AdminCell(m.ToString("N2", Tr) + " " + currency, Numeric: true) : new AdminCell("—");

    /// <summary>Durum kodunu Türkçe etikete ve rozet rengine çevirir.</summary>
    protected static Func<object?, AdminCell> Badge(params (string Code, string Label, string? Css)[] map) =>
        v => map.FirstOrDefault(m => m.Code == v as string) is { Label: not null } hit
            ? new AdminCell(hit.Label, hit.Css ?? "plain")
            : new AdminCell(v as string ?? "—");

    /// <summary>Kullanıcı metninden LIKE kalıbı: %, _ ve [ kaçışlanır; SQL Server ve bellek içi sağlayıcıda büyük/küçük harf duyarsız.</summary>
    public static string LikePattern(string term) =>
        "%" + term.Trim().Replace("[", "[[]").Replace("%", "[%]").Replace("_", "[_]") + "%";

    protected static void AddError(ModelStateDictionary state, string field, string message) => state.AddModelError(field, message);

    private sealed class Rebind(ParameterExpression from, ParameterExpression to) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) => node == from ? to : node;
    }
}
