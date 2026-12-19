using System.Text.RegularExpressions;
using KuryeOps.Web.Models.Entities;

namespace KuryeOps.Tests;

/// <summary>scripts_v7_toplu.sql yalnızca ekleyici olmalı ve modele scaffold edilmiş olmalı.</summary>
public class SchemaV7Tests
{
    internal static string ScriptText(string file = "scripts_v7_toplu.sql")
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, file))) dir = dir.Parent;
        Assert.NotNull(dir);
        // Yorumlar denetime girmez: yalnızca çalışan SQL.
        var text = File.ReadAllText(Path.Combine(dir!.FullName, file));
        text = Regex.Replace(text, @"/\*.*?\*/", "", RegexOptions.Singleline);
        return Regex.Replace(text, @"--[^\n]*", "");
    }

    [Theory, InlineData("scripts_v7_toplu.sql"), InlineData("scripts_v8_alici_telefon.sql"), InlineData("scripts_v9_tur3.sql"), InlineData("scripts_v10_yemek.sql")]
    public void Script_Is_Additive_Only(string file)
    {
        var sql = ScriptText(file).ToUpperInvariant();
        foreach (var bad in new[] { "DROP ", "DELETE ", "TRUNCATE", "ALTER COLUMN", "UPDATE ", "MERGE " })
            Assert.DoesNotContain(bad, sql);
        // ALTER TABLE ... ADD <sütun> satırlarının hepsi NULL olmalı (NOT NULL yeni sütun mevcut satırları etkiler).
        foreach (Match m in Regex.Matches(sql, @"ALTER TABLE [^\n]+ ADD ([^\n]+)"))
            Assert.True(m.Groups[1].Value.Contains(" NULL") && !m.Groups[1].Value.Contains("NOT NULL"), m.Value);
    }

    [Fact]
    public void Model_Has_New_Entities_And_Columns()
    {
        using var db = TestDb.Create();
        Assert.NotNull(db.Model.FindEntityType(typeof(DeliveryRescheduleRequest)));
        Assert.NotNull(db.Model.FindEntityType(typeof(CargoVehicle)));
        Assert.NotNull(db.Model.FindEntityType(typeof(MerchantCargoHub)));
        Assert.NotNull(typeof(Merchant).GetProperty("Slug"));
        Assert.NotNull(typeof(CargoHub).GetProperty("City"));
        Assert.NotNull(typeof(CargoShipment).GetProperty("CargoVehicleId"));
        Assert.NotNull(typeof(CargoShipment).GetProperty("DestinationHubId"));
        Assert.NotNull(typeof(QuoteRequest).GetProperty("PlanCode"));
        Assert.NotNull(typeof(Order).GetProperty("RecipientPhone"));   // v8
        Assert.NotNull(typeof(TransportUnit).GetProperty("MerchantId"));   // v9
        Assert.NotNull(typeof(TransportUnit).GetProperty("IsHired"));
        Assert.NotNull(typeof(Merchant).GetProperty("FoodModuleEnabled"));   // v10
        foreach (var t in new[] { typeof(FoodDistrict), typeof(FoodNeighborhood), typeof(Restaurant), typeof(MenuItem), typeof(FoodCustomer), typeof(FoodCourier), typeof(FoodOrder), typeof(FoodOrderItem) })
            Assert.NotNull(db.Model.FindEntityType(t));
        Assert.True(db.Model.FindEntityType(typeof(FoodOrder))!.FindProperty(nameof(FoodOrder.Status))!.IsConcurrencyToken);
    }
}
