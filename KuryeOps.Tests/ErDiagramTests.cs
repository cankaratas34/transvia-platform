using KuryeOps.Web.Infrastructure;
using KuryeOps.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace KuryeOps.Tests;

public class ErDiagramTests
{
    /// <summary>Tablo adları ilişkisel sağlayıcıyla belirlenir; model kurulurken veritabanına bağlanılmaz.</summary>
    private static KuryeOpsDbContext SqlModel() =>
        new(new DbContextOptionsBuilder<KuryeOpsDbContext>().UseSqlServer("Server=.;Database=yok;Trusted_Connection=True").Options);

    [Fact]
    public void Er_Contains_All_Entity_Types()
    {
        using var db = SqlModel();
        var model = db.Model;

        var markdown = ErDiagram.Generate(model);

        var full = markdown[markdown.IndexOf("## Tüm tablolar", StringComparison.Ordinal)..];
        foreach (var e in model.GetEntityTypes().Where(t => t.GetViewName() is null))
            Assert.Contains($"    {e.GetTableName()} {{", full);
        Assert.Contains("Orders ||--o{ Deliveries", full);
        Assert.Contains("int OrderId PK", full);
        Assert.Contains("```mermaid", markdown);
        Assert.Contains("## Sipariş ve teslimat", markdown);
        Assert.DoesNotContain("vw_", full);
    }

    [Fact]
    public void Every_Table_Belongs_To_A_Group()
    {
        using var db = SqlModel();
        var tables = db.Model.GetEntityTypes().Where(t => t.GetViewName() is null).Select(t => t.GetTableName()!);
        Assert.DoesNotContain(tables, t => ErDiagram.GroupOf(t) is null);
    }
}

public class ModelCustomizationTests
{
    [Fact]
    public void Merchant_Has_Many_Subscriptions_With_Filtered_Unique_Active_Index()
    {
        using var db = new KuryeOpsDbContext(new DbContextOptionsBuilder<KuryeOpsDbContext>().UseSqlServer("Server=.;Database=yok;Trusted_Connection=True").Options);
        var fk = db.Model.FindEntityType(typeof(KuryeOps.Web.Models.Entities.Subscription))!.GetForeignKeys().Single(f => f.PrincipalEntityType.ClrType == typeof(KuryeOps.Web.Models.Entities.Merchant));
        Assert.False(fk.IsUnique);
        var index = db.Model.FindEntityType(typeof(KuryeOps.Web.Models.Entities.Subscription))!.GetIndexes().Single(i => i.GetDatabaseName() == "UX_Subscriptions_ActiveMerchant");
        Assert.True(index.IsUnique);
        Assert.Equal("([Status]=N'Active')", index.GetFilter());
    }
}
