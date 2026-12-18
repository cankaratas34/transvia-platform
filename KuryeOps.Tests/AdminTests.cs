using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using KuryeOps.Web.Constants;
using KuryeOps.Web.Controllers;
using KuryeOps.Web.Data;
using KuryeOps.Web.Models.Entities;
using KuryeOps.Web.Models.ViewModels.Admin;
using KuryeOps.Web.Services.Admin;
using KuryeOps.Web.Services.Admin.Resources;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using KuryeOps.Web.Services;

namespace KuryeOps.Tests;

/// <summary>Yönetim ekranlarının ortak altyapısı: denetim kaydı, silme kuralı, doğrulama, liste ve yetki.</summary>
public class AdminTests
{
    public static readonly AdminScope AdminUser = new("admin-1", IsAdmin: true, IsDispatcher: false, MerchantId: null);
    public static readonly AdminScope DispatcherUser = new("disp-1", IsAdmin: false, IsDispatcher: true, MerchantId: null);

    /// <summary>Controller'ın yaptığı gibi DataAnnotations doğrulamasını ModelState'e yazar.</summary>
    public static ModelStateDictionary Validate(object form)
    {
        var state = new ModelStateDictionary();
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(form, new ValidationContext(form), results, validateAllProperties: true);
        foreach (var r in results)
            foreach (var m in r.MemberNames.DefaultIfEmpty(""))
                state.AddModelError(m, r.ErrorMessage!);
        return state;
    }

    public static async Task<AdminResult> Save(IAdminResource resource, string? id, object form, AdminScope? scope = null) =>
        await resource.SaveAsync(scope ?? AdminUser, id, form, Validate(form), CancellationToken.None);

    [Fact]
    public async Task Audit_Writes_Row_With_Actor_And_Summary()
    {
        using var db = TestDb.Create();
        var audit = new AuditService(db, TimeProvider.System);

        await audit.LogAsync("u-7", "Güncelle", "Zone", "3", "Ad: 'A' → 'B'");

        var row = db.AuditLogs.Single();
        Assert.Equal("u-7", row.UserId);
        Assert.Equal("Güncelle", row.ActionName);
        Assert.Equal("Zone", row.EntityName);
        Assert.Equal("3", row.EntityId);
        Assert.Equal("Ad: 'A' → 'B'", row.Detail);
        Assert.True(row.CreatedAt > KuryeOps.Web.Services.Freight.TrTime.Now(TimeProvider.System).AddMinutes(-1));
    }

    [Fact]
    public async Task Create_And_Update_Are_Audited_With_Changed_Fields()
    {
        using var db = TestDb.Create();
        var resource = new PackageTypeAdmin(db, new AuditService(db, TimeProvider.System));

        var created = await Save(resource, null, new PackageTypeForm { TypeName = "Büyük koli", MaxWeightKg = 20m, IsFragile = false });
        Assert.True(created.Ok, created.Error);
        var form = (PackageTypeForm)(await resource.GetFormAsync(AdminUser, created.Id!, default))!;
        form.MaxWeightKg = 25m;
        Assert.True((await Save(resource, created.Id, form)).Ok);

        var logs = db.AuditLogs.OrderBy(a => a.AuditLogId).ToList();
        Assert.Equal(["Ekle", "Güncelle"], logs.Select(l => l.ActionName));
        Assert.All(logs, l => Assert.Equal("admin-1", l.UserId));
        Assert.All(logs, l => Assert.Equal(created.Id, l.EntityId));
        Assert.Contains("Büyük koli", logs[0].Detail);
        Assert.Contains("20", logs[1].Detail);
        Assert.Contains("25", logs[1].Detail);
        Assert.DoesNotContain("TypeName", logs[1].Detail);   // değişmeyen alan yazılmaz
    }

    [Fact]
    public async Task Create_Validates()
    {
        using var db = TestDb.Create();
        var resource = new PackageTypeAdmin(db, new AuditService(db, TimeProvider.System));
        var form = new PackageTypeForm { TypeName = "", MaxWeightKg = 0m };
        var state = Validate(form);

        var result = await resource.SaveAsync(AdminUser, null, form, state, default);

        Assert.False(result.Ok);
        Assert.Contains("zorunludur", state[nameof(PackageTypeForm.TypeName)]!.Errors.Single().ErrorMessage);
        Assert.NotEmpty(state[nameof(PackageTypeForm.MaxWeightKg)]!.Errors);
        Assert.Empty(db.PackageTypes);
        Assert.Empty(db.AuditLogs);
    }

    [Fact]
    public async Task Create_Rejects_Duplicate_Name_In_Turkish()
    {
        using var db = TestDb.Create();
        TestDb.SeedOrderScenario(db);
        var resource = new PackageTypeAdmin(db, new AuditService(db, TimeProvider.System));
        var form = new PackageTypeForm { TypeName = "küçük KOLİ", MaxWeightKg = 3m };
        var state = Validate(form);

        Assert.False((await resource.SaveAsync(AdminUser, null, form, state, default)).Ok);
        Assert.Equal("Bu ada sahip bir paket tipi zaten var.", state[nameof(PackageTypeForm.TypeName)]!.Errors.Single().ErrorMessage);
    }

    [Fact]
    public async Task Delete_Blocked_When_Referenced()
    {
        using var db = TestDb.Create();
        TestDb.SeedOrderScenario(db);     // paket tipi 1 siparişte kullanılıyor
        var resource = new PackageTypeAdmin(db, new AuditService(db, TimeProvider.System));

        var result = await resource.DeleteAsync(AdminUser, "1", default);

        Assert.False(result.Ok);
        Assert.StartsWith("Bu kayıt kullanıldığı için silinemez", result.Error);
        Assert.Contains("Siparişler", result.Error);
        Assert.Single(db.PackageTypes);
        Assert.Empty(db.AuditLogs);
    }

    [Fact]
    public async Task Delete_Removes_Unreferenced_And_Audits()
    {
        using var db = TestDb.Create();
        db.PackageTypes.Add(new PackageType { PackageTypeId = 9, TypeName = "Boş", MaxWeightKg = 1 });
        db.SaveChanges();
        var resource = new PackageTypeAdmin(db, new AuditService(db, TimeProvider.System));

        var result = await resource.DeleteAsync(AdminUser, "9", default);

        Assert.True(result.Ok, result.Error);
        Assert.Empty(db.PackageTypes);
        Assert.Equal("Sil", db.AuditLogs.Single().ActionName);
    }

    [Fact]
    public async Task Delete_Passivates_When_Entity_Has_IsActive_And_Second_Call_Reactivates()
    {
        using var db = TestDb.Create();
        TestDb.SeedOrderScenario(db);
        var resource = new ZoneAdmin(db, new AuditService(db, TimeProvider.System), new ServiceCollection().BuildServiceProvider());

        var first = await resource.DeleteAsync(AdminUser, "1", default);
        Assert.True(first.Ok, first.Error);
        Assert.False(db.Zones.Single().IsActive);
        var second = await resource.DeleteAsync(AdminUser, "1", default);
        Assert.True(second.Ok);
        Assert.True(db.Zones.Single().IsActive);
        Assert.Equal(["Pasifleştir", "Etkinleştir"], db.AuditLogs.OrderBy(a => a.AuditLogId).Select(a => a.ActionName));
    }

    [Fact]
    public async Task Saving_Zone_Clears_Traffic_Cache()
    {
        using var db = TestDb.Create();
        TestDb.SeedOrderScenario(db);
        var services = new ServiceCollection().AddMemoryCache().BuildServiceProvider();
        var cache = services.GetRequiredService<IMemoryCache>();
        cache.Set(TrafficService.CacheKey, "eski tablo");
        var resource = new ZoneAdmin(db, new AuditService(db, TimeProvider.System), services);
        var form = (ZoneForm)(await resource.GetFormAsync(AdminUser, "1", default))!;
        form.TrafficFactor = 2.1m;

        Assert.True((await Save(resource, "1", form)).Ok);

        Assert.False(cache.TryGetValue(TrafficService.CacheKey, out _));
    }

    [Fact]
    public async Task List_Searches_Sorts_And_Pages_By_20()
    {
        using var db = TestDb.Create();
        for (var i = 1; i <= 45; i++)
            db.PackageTypes.Add(new PackageType { PackageTypeId = i, TypeName = $"Tip {i:00}", MaxWeightKg = i });
        db.SaveChanges();
        var resource = new PackageTypeAdmin(db, new AuditService(db, TimeProvider.System));

        var page3 = await resource.ListAsync(AdminUser, new AdminListQuery(null, Page: 3, Sort: 0), default);
        Assert.Equal(45, page3.Total);
        Assert.Equal(5, page3.Rows.Count);
        Assert.Equal("Tip 41", page3.Rows[0].Cells[0].Text);

        var desc = await resource.ListAsync(AdminUser, new AdminListQuery(null, Sort: 1, Desc: true), default);
        Assert.Equal("Tip 45", desc.Rows[0].Cells[0].Text);

        var search = await resource.ListAsync(AdminUser, new AdminListQuery("tip 1"), default);
        Assert.Equal(10, search.Total);     // Tip 10..19

        var beyond = await resource.ListAsync(AdminUser, new AdminListQuery(null, Page: 99), default);
        Assert.Equal(3, beyond.Page);       // son sayfaya çekilir
    }

    // ---------- yetki (controller) ----------

    private static AdminController Controller(KuryeOpsDbContext db, params string[] roles)
    {
        var audit = new AuditService(db, TimeProvider.System);
        var registry = new AdminRegistry([new PackageTypeAdmin(db, audit), new ZoneAdmin(db, audit, new ServiceCollection().BuildServiceProvider()), new TestOpsResource(db, audit)]);
        var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, "u1") };
        claims.AddRange(roles.Select(r => new Claim(ClaimTypes.Role, r)));
        return new AdminController(registry)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(claims, "test")) }
            }
        };
    }

    [Fact]
    public async Task Dispatcher_Cannot_Edit_Admin_Only_Entities()
    {
        using var db = TestDb.Create();
        TestDb.SeedOrderScenario(db);
        var controller = Controller(db, Roles.Dispatcher);

        Assert.Equal(403, Assert.IsType<StatusCodeResult>(await controller.List("bolgeler", null, 1, null, false, null, null, null, default)).StatusCode);
        Assert.Equal(403, Assert.IsType<StatusCodeResult>(await controller.Edit("bolgeler", "1", default)).StatusCode);
        Assert.Equal(403, Assert.IsType<StatusCodeResult>(await controller.Delete("bolgeler", "1", default)).StatusCode);
        Assert.True(db.Zones.Single().IsActive);
        Assert.IsType<ViewResult>(await controller.List("test-ops", null, 1, null, false, null, null, null, default));
    }

    [Theory]
    [InlineData(Roles.Courier)]
    [InlineData(Roles.MerchantStaff)]
    [InlineData(Roles.Customer)]
    public async Task Non_Operations_Roles_Get_403(string role)
    {
        using var db = TestDb.Create();
        TestDb.SeedOrderScenario(db);
        var controller = Controller(db, role);

        Assert.Equal(403, Assert.IsType<StatusCodeResult>(await controller.List("test-ops", null, 1, null, false, null, null, null, default)).StatusCode);
        Assert.Equal(403, Assert.IsType<StatusCodeResult>(controller.Index()).StatusCode);
    }

    [Fact]
    public async Task Unknown_Resource_Is_404()
    {
        using var db = TestDb.Create();
        Assert.IsType<NotFoundResult>(await Controller(db, Roles.Admin).List("yok", null, 1, null, false, null, null, null, default));
        Assert.IsType<NotFoundResult>(await Controller(db, Roles.Admin).Edit("paket-tipleri", "999", default));
    }

    /// <summary>Admin ve Dispatcher'ın birlikte gördüğü örnek kaynak (paket tipleri üzerinden).</summary>
    private sealed class TestOpsResource(KuryeOpsDbContext db, IAuditService audit) : PackageTypeAdmin(db, audit)
    {
        public override string Key => "test-ops";
        public override bool AdminOnly => false;
    }
}

public class DecimalInputTests
{
    [Theory]
    [InlineData("1,30", 1.30)]
    [InlineData("1.30", 1.30)]
    [InlineData("1.250,75", 1250.75)]
    [InlineData("1,250.75", 1250.75)]
    [InlineData(" 49 ", 49)]
    [InlineData("-0,5", -0.5)]
    public void Parses_Comma_Or_Dot_As_Decimal_Separator(string text, double expected) =>
        Assert.Equal((decimal)expected, KuryeOps.Web.Infrastructure.DecimalInput.Parse(text));

    [Theory]
    [InlineData("abc")]
    [InlineData("1,2,3")]
    [InlineData("")]
    public void Rejects_Garbage(string text) => Assert.Null(KuryeOps.Web.Infrastructure.DecimalInput.Parse(text));
}
