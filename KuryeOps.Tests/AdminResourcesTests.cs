using System.Text;
using KuryeOps.Web.Services.Freight;
using KuryeOps.Web.Data;
using KuryeOps.Web.Models.Entities;
using KuryeOps.Web.Models.ViewModels.Admin;
using KuryeOps.Web.Services.Admin;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace KuryeOps.Tests;

/// <summary>Tüm yönetim ekranları: boş form reddi, bağlı kayıt engeli, rol kapsamı, belge yükleme.</summary>
public class AdminResourcesTests
{
    public static (ServiceProvider Sp, KuryeOpsDbContext Db, string Docs) Build()
    {
        var db = TestDb.Create();
        var docs = Path.Combine(Path.GetTempPath(), "ko-docs-" + Guid.NewGuid().ToString("N"));
        var services = new ServiceCollection();
        services.AddSingleton(db);
        services.AddSingleton(TimeProvider.System);
        services.AddAdminScreens(docs);
        return (services.BuildServiceProvider(), db, docs);
    }

    public static IAdminResource Resource(ServiceProvider sp, string key) => sp.GetRequiredService<AdminRegistry>().Find(key)!;

    public static TheoryData<string> CreatableKeys()
    {
        var (sp, _, _) = Build();
        var data = new TheoryData<string>();
        foreach (var r in sp.GetRequiredService<AdminRegistry>().All.Where(r => r.CanCreate)) data.Add(r.Key);
        return data;
    }

    [Theory]
    [MemberData(nameof(CreatableKeys))]
    public async Task Every_Resource_Create_Validates_Empty_Form(string key)
    {
        var (sp, db, _) = Build();
        var resource = Resource(sp, key);
        var form = await resource.NewFormAsync(AdminTests.AdminUser, new Dictionary<string, string?>(), default);
        var state = AdminTests.Validate(form);

        var result = await resource.SaveAsync(AdminTests.AdminUser, null, form, state, default);

        Assert.False(result.Ok);
        Assert.False(state.IsValid);
        Assert.All(state.Values.SelectMany(v => v.Errors), e => Assert.DoesNotContain("field", e.ErrorMessage, StringComparison.OrdinalIgnoreCase));
        Assert.Empty(db.AuditLogs);
    }

    [Fact]
    public void Dispatcher_Sees_Exactly_The_Operations_Screens()
    {
        var (sp, _, _) = Build();
        var registry = sp.GetRequiredService<AdminRegistry>();
        string[] expected = ["bakim-kayitlari", "iade-talepleri", "kurye-belgeleri", "kuryeler", "araclar", "olaylar", "tazminatlar", "yakit-kayitlari"];

        var allowed = registry.All.Where(r => r.IsAllowed(AdminTests.DispatcherUser)).Select(r => r.Key).Order().ToArray();

        Assert.Equal(expected.Order().ToArray(), allowed);
        Assert.All(registry.All, r => Assert.True(r.IsAllowed(AdminTests.AdminUser)));
        Assert.DoesNotContain(registry.All, r => r.IsAllowed(new AdminScope("c", false, false, null)));
    }

    [Theory]
    [InlineData("arac-tipleri", "1", "Araçlar")]
    [InlineData("vardiyalar", "1", "Kurye vardiyaları")]
    [InlineData("olay-tipleri", "1", "Olaylar")]
    [InlineData("teslim-edilemedi-nedenleri", "1", "Teslimatlar")]
    [InlineData("araclar", "1", "Yakıt kayıtları")]
    public async Task Delete_Blocked_When_Referenced(string key, string id, string expectedRelation)
    {
        var (sp, db, _) = Build();
        SeedFleet(db);

        var result = await Resource(sp, key).DeleteAsync(AdminTests.AdminUser, id, default);

        Assert.False(result.Ok);
        Assert.StartsWith("Bu kayıt kullanıldığı için silinemez", result.Error);
        Assert.Contains(expectedRelation, result.Error);
    }

    [Fact]
    public async Task Sla_Incident_Types_Cannot_Be_Deleted_Or_Recoded()
    {
        var (sp, db, _) = Build();
        db.IncidentTypes.Add(new IncidentType { IncidentTypeId = 7, TypeName = "SLA riski", Code = "SLA_RISK" });
        db.SaveChanges();
        var resource = Resource(sp, "olay-tipleri");

        Assert.Contains("SLA izleme", (await resource.DeleteAsync(AdminTests.AdminUser, "7", default)).Error);
        var form = (IncidentTypeForm)(await resource.GetFormAsync(AdminTests.AdminUser, "7", default))!;
        form.Code = "BASKA";
        Assert.False((await AdminTests.Save(resource, "7", form)).Ok);
        Assert.Equal("SLA_RISK", db.IncidentTypes.Single().Code);
    }

    [Fact]
    public async Task Courier_Form_Syncs_Zones_And_Todays_Shifts()
    {
        var (sp, db, _) = Build();
        SeedFleet(db);
        db.Zones.Add(new Zone { ZoneId = 2, ZoneName = "Moda", City = "İstanbul", IsActive = true, TrafficFactor = 1 });
        db.Shifts.Add(new Shift { ShiftId = 2, ShiftName = "Akşam", StartTime = new(16, 0), EndTime = new(23, 59) });
        db.SaveChanges();
        var resource = Resource(sp, "kuryeler");
        var form = (CourierForm)(await resource.GetFormAsync(AdminTests.AdminUser, "1", default))!;
        Assert.Equal([1], form.ShiftIds);

        form.ZoneIds = [2];
        form.ShiftIds = [2];
        Assert.True((await AdminTests.Save(resource, "1", form)).Ok);

        var courier = db.Couriers.Single();
        Assert.Equal([2], courier.Zones.Select(z => z.ZoneId));
        var today = TrTime.Today(TimeProvider.System);   // uygulamayla aynı kural: İstanbul takvim günü
        Assert.Equal([2], db.CourierShifts.Where(s => s.ShiftDate == today).Select(s => s.ShiftId));
        Assert.Single(db.CourierShifts.Where(s => s.ShiftDate < today));     // geçmiş vardiyalar korunur
    }

    [Fact]
    public async Task Incident_Takes_Delivery_And_Courier_From_Order_And_Sets_ResolvedAt()
    {
        var (sp, db, _) = Build();
        SeedFleet(db);
        var resource = Resource(sp, "olaylar");
        var form = (IncidentForm)await resource.NewFormAsync(AdminTests.AdminUser, new Dictionary<string, string?> { ["orderId"] = "1" }, default);
        Assert.Equal(1, form.OrderId);
        form.IncidentTypeId = 1; form.Severity = "High"; form.Status = "Open"; form.Description = "Paket ezik";

        var created = await AdminTests.Save(resource, null, form);
        Assert.True(created.Ok, created.Error);
        var incident = db.Incidents.Single(i => i.Description == "Paket ezik");
        Assert.Equal(1, incident.DeliveryId);
        Assert.Equal(1, incident.CourierId);
        Assert.Null(incident.ResolvedAt);

        form.Status = "Resolved";
        Assert.True((await AdminTests.Save(resource, created.Id, form)).Ok);
        Assert.NotNull(db.Incidents.Single(i => i.Description == "Paket ezik").ResolvedAt);
    }

    [Fact]
    public async Task Compensation_Is_Created_From_Incident_For_Its_Customer()
    {
        var (sp, db, _) = Build();
        SeedFleet(db);
        var resource = Resource(sp, "tazminatlar");
        var form = (CompensationForm)await resource.NewFormAsync(AdminTests.AdminUser, new Dictionary<string, string?> { ["incidentId"] = "1" }, default);
        form.Amount = 150m; form.Status = "Pending";

        Assert.True((await AdminTests.Save(resource, null, form)).Ok);
        var c = db.Compensations.Single();
        Assert.Equal(1, c.IncidentId);
        Assert.Equal(1, c.CustomerId);
    }

    // ---------- kurye belgeleri ----------

    private static IFormFile File(string name, byte[] bytes, string contentType) =>
        new FormFile(new MemoryStream(bytes), 0, bytes.Length, "File", name) { Headers = new HeaderDictionary(), ContentType = contentType };

    private static readonly byte[] Pdf = Encoding.ASCII.GetBytes("%PDF-1.4\n%test\n");

    [Fact]
    public async Task Document_Upload_Stores_Outside_Wwwroot_With_Random_Name()
    {
        var (sp, db, docs) = Build();
        SeedFleet(db);
        var resource = Resource(sp, "kurye-belgeleri");
        var form = new CourierDocumentForm { CourierId = 1, DocumentType = "Ehliyet", Status = "Valid", File = File("ehliyet ön yüz.pdf", Pdf, "application/pdf") };

        var result = await AdminTests.Save(resource, null, form);

        Assert.True(result.Ok, result.Error);
        var doc = db.CourierDocuments.Single();
        Assert.Equal("ehliyet ön yüz.pdf", doc.OriginalFileName);
        Assert.Matches("^[0-9a-f]{32}\\.pdf$", doc.StoredFileName);
        var path = sp.GetRequiredService<IDocumentStore>().PathOf(doc.StoredFileName!);
        Assert.NotNull(path);
        Assert.StartsWith(Path.GetFullPath(docs), path);
        Assert.DoesNotContain("wwwroot", path);
        Assert.Equal(Pdf, await System.IO.File.ReadAllBytesAsync(path!));
    }

    [Theory]
    [InlineData("virus.exe", "application/pdf", "pdf")]                 // uzantı
    [InlineData("sahte.pdf", "application/pdf", "içeriği uzantısıyla")]              // PDF imzası yok
    [InlineData("buyuk.pdf", "application/pdf", "5 MB")]
    public async Task Document_Upload_Rejects_Bad_Files(string name, string contentType, string expectedError)
    {
        var (sp, db, docs) = Build();
        SeedFleet(db);
        var bytes = name switch
        {
            "buyuk.pdf" => Pdf.Concat(new byte[5 * 1024 * 1024]).ToArray(),
            "sahte.pdf" => Encoding.ASCII.GetBytes("MZ\x90\0 not a pdf"),
            _ => Pdf
        };
        var form = new CourierDocumentForm { CourierId = 1, DocumentType = "Ehliyet", Status = "Valid", File = File(name, bytes, contentType) };
        var state = AdminTests.Validate(form);

        var result = await Resource(sp, "kurye-belgeleri").SaveAsync(AdminTests.AdminUser, null, form, state, default);

        Assert.False(result.Ok);
        Assert.Contains(expectedError, state[nameof(CourierDocumentForm.File)]!.Errors.Single().ErrorMessage);
        Assert.Empty(db.CourierDocuments);
        Assert.False(Directory.Exists(docs) && Directory.EnumerateFiles(docs).Any());
    }

    [Fact]
    public void Document_Store_Rejects_Path_Traversal()
    {
        var (sp, _, _) = Build();
        var store = sp.GetRequiredService<IDocumentStore>();
        Assert.Null(store.PathOf("..\\..\\appsettings.json"));
        Assert.Null(store.PathOf("../secrets.json"));
        Assert.Null(store.PathOf("0123456789abcdef0123456789abcdef.pdf"));   // biçim doğru ama dosya yok
    }

    /// <summary>Araç tipi + araç + kurye (bugün ve dün vardiyada) + yakıt + teslimat (neden) + olay.</summary>
    internal static void SeedFleet(KuryeOpsDbContext db)
    {
        TestDb.SeedOrderScenario(db);
        var today = TrTime.Today(TimeProvider.System);   // uygulamayla aynı kural: İstanbul takvim günü
        db.VehicleTypes.Add(new VehicleType { VehicleTypeId = 1, TypeName = "Motosiklet", MaxLoadKg = 20, AvgSpeedKmh = 30 });
        db.Vehicles.Add(new Vehicle { VehicleId = 1, VehicleTypeId = 1, PlateNo = "34 KO 1", Status = "InUse" });
        db.Shifts.Add(new Shift { ShiftId = 1, ShiftName = "Sabah", StartTime = new(8, 0), EndTime = new(16, 0) });
        var courier = new Courier { CourierId = 1, FullName = "Emre Kaya", Phone = "05550000001", VehicleId = 1, MaxActiveOrders = 4, Status = "Available", HireDate = today, IsActive = true };
        courier.Zones.Add(db.Zones.Find(1)!);
        db.Couriers.Add(courier);
        db.CourierShifts.Add(new CourierShift { CourierShiftId = 1, CourierId = 1, ShiftId = 1, ShiftDate = today });
        db.CourierShifts.Add(new CourierShift { CourierShiftId = 2, CourierId = 1, ShiftId = 1, ShiftDate = today.AddDays(-1) });
        db.FuelLogs.Add(new FuelLog { FuelLogId = 1, VehicleId = 1, CourierId = 1, LogDate = today, Liters = 5, TotalCost = 200 });
        db.FailureReasons.Add(new FailureReason { FailureReasonId = 1, ReasonName = "Alıcı yok" });
        db.Deliveries.Add(new Delivery { DeliveryId = 1, OrderId = 1, CourierId = 1, Status = "Failed", FailureReasonId = 1 });
        db.IncidentTypes.Add(new IncidentType { IncidentTypeId = 1, TypeName = "Hasarlı paket", Code = "DAMAGED" });
        db.Incidents.Add(new Incident { IncidentId = 1, OrderId = 1, DeliveryId = 1, CourierId = 1, IncidentTypeId = 1, Severity = "Medium", Status = "Open", CreatedAt = TrTime.Now(TimeProvider.System) });
        db.SaveChanges();
    }
}

public class DocumentDownloadTests
{
    private static KuryeOps.Web.Controllers.DocumentsController Controller(KuryeOpsDbContext db, IDocumentStore store, string role)
    {
        var user = new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity(
            [new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.Role, role)], "test"));
        return new KuryeOps.Web.Controllers.DocumentsController(db, store)
        {
            ControllerContext = new Microsoft.AspNetCore.Mvc.ControllerContext { HttpContext = new DefaultHttpContext { User = user } }
        };
    }

    [Fact]
    public async Task Download_Only_For_Operations_And_As_Original_Name()
    {
        var (sp, db, _) = AdminResourcesTests.Build();
        AdminResourcesTests.SeedFleet(db);
        var store = sp.GetRequiredService<IDocumentStore>();
        var bytes = Encoding.ASCII.GetBytes("%PDF-1.4 x");
        var stored = await store.SaveAsync(new FormFile(new MemoryStream(bytes), 0, bytes.Length, "File", "a.pdf"), default);
        db.CourierDocuments.Add(new CourierDocument { CourierDocumentId = 5, CourierId = 1, DocumentType = "Ehliyet", Status = "Valid",
            StoredFileName = stored, OriginalFileName = "ehliyet.pdf", ContentType = "application/pdf" });
        db.SaveChanges();

        var ok = Assert.IsType<Microsoft.AspNetCore.Mvc.PhysicalFileResult>(await Controller(db, store, KuryeOps.Web.Constants.Roles.Dispatcher).Download(5, default));
        Assert.Equal("ehliyet.pdf", ok.FileDownloadName);
        Assert.Equal("application/pdf", ok.ContentType);
        Assert.Equal(403, Assert.IsType<Microsoft.AspNetCore.Mvc.StatusCodeResult>(await Controller(db, store, KuryeOps.Web.Constants.Roles.Courier).Download(5, default)).StatusCode);
        Assert.IsType<Microsoft.AspNetCore.Mvc.NotFoundResult>(await Controller(db, store, KuryeOps.Web.Constants.Roles.Admin).Download(99, default));
    }
}

public class CatalogAdminTests
{
    private static readonly AdminScope Staff1 = new("staff-1", false, false, MerchantId: 1);

    private static (ServiceProvider Sp, KuryeOpsDbContext Db) Seed()
    {
        var (sp, db, _) = AdminResourcesTests.Build();
        TestDb.SeedOrderScenario(db);
        db.Merchants.Add(new Merchant { MerchantId = 2, MerchantName = "Başka Mağaza", ZoneId = 1, IsActive = true });
        db.ProductCategories.Add(new ProductCategory { ProductCategoryId = 1, CategoryName = "Kitap" });
        db.Products.AddRange(
            new Product { ProductId = 1, MerchantId = 1, ProductCategoryId = 1, ProductName = "Roman", Sku = "R-1", Price = 100, WeightKg = 0.4m, StockQty = 3, IsActive = true },
            new Product { ProductId = 2, MerchantId = 2, ProductCategoryId = 1, ProductName = "Gizli ürün", Sku = "G-1", Price = 50, WeightKg = 0.4m, StockQty = 1, IsActive = true });
        db.SaveChanges();
        return (sp, db);
    }

    [Fact]
    public void MerchantStaff_Sees_Only_Products_Screen()
    {
        var (sp, _) = Seed();
        Assert.Equal(["urunler"], sp.GetRequiredService<AdminRegistry>().All.Where(r => r.IsAllowed(Staff1)).Select(r => r.Key));
    }

    [Fact]
    public async Task MerchantStaff_Cannot_See_Or_Edit_Other_Merchants_Products()
    {
        var (sp, db) = Seed();
        var products = AdminResourcesTests.Resource(sp, "urunler");

        var list = await products.ListAsync(Staff1, new AdminListQuery(null), default);
        Assert.Equal(["Roman"], list.Rows.Select(r => r.Cells[0].Text));
        Assert.Null(await products.GetFormAsync(Staff1, "2", default));
        Assert.Null(await products.DetailAsync(Staff1, "2", default));
        Assert.Equal(AdminResult.NotFound, await products.DeleteAsync(Staff1, "2", default));
        Assert.Equal(AdminResult.NotFound, await AdminTests.Save(products, "2", new ProductForm { MerchantId = 2, ProductCategoryId = 1, ProductName = "X", Sku = "G-1", Price = 1, WeightKg = 1 }, Staff1));

        // Kendi mağazası için yeni ürün: form önceden kendi mağazasıyla dolu; başka mağaza seçilirse reddedilir.
        var form = (ProductForm)await products.NewFormAsync(Staff1, new Dictionary<string, string?>(), default);
        Assert.Equal(1, form.MerchantId);
        form.MerchantId = 2; form.ProductCategoryId = 1; form.ProductName = "Sızma"; form.Sku = "S-1"; form.Price = 1;
        Assert.False((await AdminTests.Save(products, null, form, Staff1)).Ok);
        Assert.True(db.Products.Single(p => p.ProductId == 2).IsActive);
        Assert.DoesNotContain(db.Products, p => p.ProductName == "Sızma");
        var options = await products.OptionsAsync(Staff1, default);
        Assert.Equal(["1"], options["merchants"].Select(o => o.Value));
    }

    [Fact]
    public async Task Sla_Warn_Cannot_Exceed_Target_And_Code_Is_Create_Only()
    {
        var (sp, db) = Seed();
        var sla = AdminResourcesTests.Resource(sp, "sla-politikalari");
        var form = (SlaPolicyForm)(await sla.GetFormAsync(AdminTests.AdminUser, "1", default))!;
        form.WarnMinutes = 45;
        Assert.False((await AdminTests.Save(sla, "1", form)).Ok);

        form.WarnMinutes = 25; form.Code = "degisti";
        Assert.True((await AdminTests.Save(sla, "1", form)).Ok);
        Assert.Equal("express", db.SlaPolicies.Single().Code);
    }

    [Theory]
    [InlineData("Percent", 120, "100")]
    [InlineData("Amount", 10, null)]
    public async Task Coupon_Rules(string type, decimal value, string? error)
    {
        var (sp, db) = Seed();
        var form = new CouponForm { Code = "yeni-kod", DiscountType = type, DiscountValue = value, MaxUses = 5 };
        var state = AdminTests.Validate(form);

        var result = await AdminResourcesTests.Resource(sp, "kuponlar").SaveAsync(AdminTests.AdminUser, null, form, state, default);

        if (error is null)
        {
            Assert.True(result.Ok, result.Error);
            Assert.Equal("YENI-KOD", db.Coupons.Single().Code);
        }
        else Assert.Contains(error, state[nameof(CouponForm.DiscountValue)]!.Errors.Single().ErrorMessage);
    }

    [Fact]
    public async Task Customer_Detail_Shows_Order_History_Without_Full_Address()
    {
        var (sp, _) = Seed();

        var detail = await AdminResourcesTests.Resource(sp, "musteriler").DetailAsync(AdminTests.AdminUser, "1", default);

        Assert.NotNull(detail);
        Assert.Equal("KO-1", detail.Sections[0].Rows.Single()[0]);
        Assert.DoesNotContain(detail.Sections.SelectMany(s => s.Rows).SelectMany(r => r), v => v.Contains("Moda Cd."));
    }

    [Fact]
    public async Task Read_Only_Screens_Reject_Writes()
    {
        var (sp, _) = Seed();
        foreach (var key in new[] { "faturalar", "odemeler", "denetim-kayitlari" })
        {
            var r = AdminResourcesTests.Resource(sp, key);
            Assert.False(r.CanCreate || r.CanEdit || r.CanDelete, key);
            Assert.False((await r.DeleteAsync(AdminTests.AdminUser, "1", default)).Ok);
            Assert.False((await r.SaveAsync(AdminTests.AdminUser, null, new NoForm(), new(), default)).Ok);
        }
    }
}
