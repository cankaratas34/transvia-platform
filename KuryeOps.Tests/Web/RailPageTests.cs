using System.Net;
using KuryeOps.Tests.Freight;
using KuryeOps.Web.Constants;
using KuryeOps.Web.Services.Freight;
using Microsoft.EntityFrameworkCore;

namespace KuryeOps.Tests.Screens;

public class RailPageTests
{
    private static async Task<(FreightWebHost Host, string Ref, int Id)> WithTrain(params string[] done)
    {
        var host = await FreightWebHost.StartAsync();
        var svc = FreightTestDb.Service(host.Db);
        var created = await svc.CreateAsync(FreightTestDb.RailRequest(), 1);
        foreach (var c in done) await svc.RecordMilestoneAsync(created.ShipmentId, c, MilestoneSource.Manual, Roles.Dispatcher, "u", null, null);
        return (host, created.ReferenceNo, created.ShipmentId);
    }

    private static string Page(string r) => $"/Demiryolu?ref={Uri.EscapeDataString(r)}";
    private static string Mark(string r) => $"/yuk/rail/{Uri.EscapeDataString(r)}/tas";

    [Fact]
    public async Task Reconsignment_changes_document_kind_from_CIM_to_SMGS()
    {
        var (host, r, id) = await WithTrain("CNT", "WGN", "DEP", "BRD");
        var (_, before, _) = await host.GetAsync(Page(r), Roles.RailOperator);
        Assert.Contains("data-mark=\"RCN\"", before);
        Assert.Contains($"CIM {r}-01", before);

        var (status, html, _) = await host.PostFormAsync(Page(r), Mark(r), Roles.RailOperator, null, new() { ["Code"] = "RCN" });
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains($"SMGS {r}-01", html);
        Assert.Contains("data-regime=\"SMGS\"", html);

        var docs = await host.Db.ShipmentDocuments.AsNoTracking().Where(d => d.ShipmentId == id).ToListAsync();
        Assert.Equal(3, docs.Count(d => d.Kind == "CIM" && d.SupersededAt != null));   // tarihçede kalır
        Assert.Equal(3, docs.Count(d => d.Kind == "SMGS" && d.SupersededAt == null));
    }

    [Fact]
    public async Task Customs_release_before_reconsignment_is_rejected()
    {
        var (host, r, id) = await WithTrain("CNT", "WGN", "DEP", "BRD");
        var (status, html, _) = await host.PostFormAsync(Page(r), Mark(r), Roles.RailOperator, null, new() { ["Code"] = "CUS" });
        Assert.Equal(HttpStatusCode.Conflict, status);
        Assert.Contains("önce sıradaki", html);
        var cus = await host.Db.ShipmentMilestones.AsNoTracking().SingleAsync(m => m.ShipmentId == id && m.MilestoneTemplate.Code == "CUS");
        Assert.Equal("Planned", cus.Status);
    }

    [Fact]
    public async Task Wagon_table_lists_one_consignment_note_per_wagon()
    {
        var (host, r, _) = await WithTrain("CNT");
        var (status, html, _) = await host.GetAsync(Page(r), Roles.MerchantStaff, 1);
        Assert.Equal(HttpStatusCode.OK, status);
        var wagons = new[] { "33 80 4572 118-4", "33 80 4572 119-2", "33 80 4572 120-0" };
        for (var i = 0; i < wagons.Length; i++)
        {
            var row = System.Text.RegularExpressions.Regex.Match(html, $"<tr data-wagon=\"{System.Text.RegularExpressions.Regex.Escape(wagons[i])}\">(.*?)</tr>",
                System.Text.RegularExpressions.RegexOptions.Singleline);
            Assert.True(row.Success, wagons[i]);
            Assert.Contains($"CIM {r}-{i + 1:00}", row.Groups[1].Value);
        }
        Assert.Contains("Ahılkelek", html);                                // hat şemasında sınır düğümü
        Assert.Contains("data-border", html);
        Assert.Contains("data-mark=", html);                                // TUR3 madde 8: firma kullanıcısı ilerletir
    }
}
