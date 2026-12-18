namespace KuryeOps.Web.Models.ViewModels;

/// <summary>Deniz / Hava / Demiryolu ekranının ortak modeli. Ekran verisi (sevkiyatlar) sayfa açılınca yetkili uç noktalardan çekilir.</summary>
public sealed record FreightScreenViewModel(string Mode, string Label, string Badge, string? Degraded, bool CanMark, string? UpgradeMessage = null,
    KuryeOps.Web.Services.Billing.PlanDenial? Denial = null);

/// <summary>Mod ekranı: liste + seçili sevkiyat çekmecesi (sunucuda çizilir; JS canlı yeniler).</summary>
public sealed class FreightIndexViewModel
{
    public required FreightScreenViewModel Screen { get; init; }
    public required IReadOnlyList<KuryeOps.Web.Services.Freight.ShipmentListItem> Shipments { get; init; }
    public KuryeOps.Web.Services.Freight.FreightPanel? Selected { get; init; }
    public string? Search { get; init; }
    public bool ShowMerchant { get; init; }
    public bool CanBook { get; init; }
}

/// <summary>Booking formu (deniz: konşimento/konteyner; hava: AWB/ULD; demiryolu: vagonlar). Entity'ye bağlanmaz.</summary>
public sealed class FreightBookingInput
{
    /// <summary>Yalnızca operasyon (Admin/Dispatcher) firmayı seçer; mağaza personelinde yok sayılır.</summary>
    public int? MerchantId { get; set; }

    [System.ComponentModel.DataAnnotations.Required(ErrorMessage = "Gönderici zorunludur.")]
    [System.ComponentModel.DataAnnotations.StringLength(200, ErrorMessage = "Gönderici en çok 200 karakter olabilir.")]
    public string? Shipper { get; set; }

    [System.ComponentModel.DataAnnotations.Required(ErrorMessage = "Alıcı zorunludur.")]
    [System.ComponentModel.DataAnnotations.StringLength(200, ErrorMessage = "Alıcı en çok 200 karakter olabilir.")]
    public string? Consignee { get; set; }

    [System.ComponentModel.DataAnnotations.Required(ErrorMessage = "Yük tanımı zorunludur.")]
    [System.ComponentModel.DataAnnotations.StringLength(300, ErrorMessage = "Yük tanımı en çok 300 karakter olabilir.")]
    public string? Cargo { get; set; }

    [System.ComponentModel.DataAnnotations.Range(1, 100000, ErrorMessage = "Parça sayısı 1 ile 100.000 arasında olmalıdır.")]
    public int Pieces { get; set; } = 1;

    [System.ComponentModel.DataAnnotations.Range(0.001, 10000000, ErrorMessage = "Ağırlık 0'dan büyük olmalıdır.")]
    public decimal WeightKg { get; set; }

    [System.ComponentModel.DataAnnotations.Required(ErrorMessage = "Çıkış noktası zorunludur.")]
    public string? Origin { get; set; }

    [System.ComponentModel.DataAnnotations.Required(ErrorMessage = "Varış noktası zorunludur.")]
    public string? Destination { get; set; }

    /// <summary>Ara duraklar (kod, virgülle).</summary>
    public string? Via { get; set; }

    public string? EquipmentKind { get; set; }

    [System.ComponentModel.DataAnnotations.StringLength(40, ErrorMessage = "Ekipman numarası en çok 40 karakter olabilir.")]
    public string? EquipmentNumber { get; set; }

    [System.ComponentModel.DataAnnotations.StringLength(40, ErrorMessage = "Belge numarası en çok 40 karakter olabilir.")]
    public string? DocumentNumber { get; set; }

    public string? TransportRef { get; set; }

    [System.ComponentModel.DataAnnotations.Range(0, 60, ErrorMessage = "Serbest gün 0 ile 60 arasında olmalıdır.")]
    public int FreeDays { get; set; } = 7;

    public DateTime? PlannedDeparture { get; set; }

    /// <summary>Demiryolu: her satıra bir vagon numarası.</summary>
    public string? Wagons { get; set; }

    [System.ComponentModel.DataAnnotations.StringLength(500, ErrorMessage = "İç not en çok 500 karakter olabilir.")]
    public string? InternalNote { get; set; }

    /// <summary>Çıkış ve varış aynıysa moda göre Türkçe hata; değilse null. (Alan hatalarından bağımsız denetlenir.)</summary>
    public string? RouteError() =>
        !string.IsNullOrEmpty(Origin) && Origin == Destination
            ? Mode switch
            {
                "air" => "Kalkış ve varış havalimanı farklı olmalıdır.",
                "rail" => "Çıkış ve varış istasyonu farklı olmalıdır.",
                _ => "Yükleme ve boşaltma limanı farklı olmalıdır."
            }
            : null;

    /// <summary>Doğrulama mesajı için; controller doldurur.</summary>
    [Microsoft.AspNetCore.Mvc.ModelBinding.BindNever]
    public string Mode { get; set; } = "sea";

    public string[] ViaCodes() => (Via ?? "").Split([',', ' ', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Select(x => x.ToUpperInvariant()).Distinct().ToArray();

    public string[] WagonList() => (Wagons ?? "").Split(['\n', '\r', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Distinct().ToArray();
}

public sealed class FreightBookingViewModel
{
    public required string Mode { get; init; }
    public required string Label { get; init; }
    public required FreightBookingInput Input { get; init; }
    public required IReadOnlyList<KuryeOps.Web.Services.Freight.LocationOption> Locations { get; init; }
    public required IReadOnlyList<KuryeOps.Web.Services.Freight.UnitOption> Units { get; init; }
    public IReadOnlyList<KuryeOps.Web.Services.Freight.UnitOption> Merchants { get; init; } = [];
    /// <summary>Admin formunda paketinde bu mod olmayan firmalar (seçilemez, nedeni yazılır).</summary>
    public IReadOnlyDictionary<int, KuryeOps.Web.Services.Billing.PlanDenial> DeniedMerchants { get; init; } = new Dictionary<int, KuryeOps.Web.Services.Billing.PlanDenial>();
    public string? Error { get; init; }
    /// <summary>Gönderim paket nedeniyle reddedildiyse açıklama ve bağlantı.</summary>
    public KuryeOps.Web.Services.Billing.PlanDenial? Denial { get; init; }
}
