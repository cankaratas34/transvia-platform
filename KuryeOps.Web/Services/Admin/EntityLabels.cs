namespace KuryeOps.Web.Services.Admin;

/// <summary>Varlıkların Türkçe çoğul adları (silme engeli mesajı ve denetim ekranı için).</summary>
public static class EntityLabels
{
    private static readonly Dictionary<string, string> Plural = new()
    {
        ["ApiKey"] = "API anahtarları", ["AuditLog"] = "Denetim kayıtları", ["Cart"] = "Sepetler", ["CartItem"] = "Sepet kalemleri",
        ["Compensation"] = "Tazminatlar", ["Coupon"] = "Kuponlar", ["Courier"] = "Kuryeler", ["CourierDocument"] = "Kurye belgeleri",
        ["CourierLocation"] = "Kurye konumları", ["CourierShift"] = "Kurye vardiyaları", ["Customer"] = "Müşteriler",
        ["CustomerAddress"] = "Müşteri adresleri", ["Delivery"] = "Teslimatlar", ["DeliveryEvent"] = "Teslimat olayları",
        ["FailureReason"] = "Teslim edilemedi nedenleri", ["FuelLog"] = "Yakıt kayıtları", ["Hub"] = "Merkezler", ["Incident"] = "Olaylar",
        ["IncidentType"] = "Olay tipleri", ["Invoice"] = "Faturalar", ["Merchant"] = "Mağazalar", ["Notification"] = "Bildirimler",
        ["Order"] = "Siparişler", ["OrderItem"] = "Sipariş kalemleri", ["OrderStatus"] = "Sipariş durumları",
        ["OrderStatusTransition"] = "Durum geçiş kuralları", ["PackageType"] = "Paket tipleri", ["Payment"] = "Ödemeler",
        ["PaymentMethod"] = "Ödeme yöntemleri", ["PricingRule"] = "Tarifeler", ["Product"] = "Ürünler",
        ["ProductCategory"] = "Ürün kategorileri", ["Rating"] = "Puanlar", ["ReturnRequest"] = "İade talepleri",
        ["RoutePlan"] = "Rota planları", ["RouteStop"] = "Rota durakları", ["SectorProfile"] = "Sektör profilleri", ["Shift"] = "Vardiyalar",
        ["SlaPolicy"] = "SLA politikaları", ["TrafficSnapshot"] = "Trafik ölçümleri", ["Vehicle"] = "Araçlar",
        ["VehicleMaintenance"] = "Bakım kayıtları", ["VehicleType"] = "Araç tipleri", ["WebhookDelivery"] = "Webhook gönderimleri",
        ["WebhookEndpoint"] = "Webhook adresleri", ["Zone"] = "Bölgeler",
        ["Plan"] = "Paketler", ["Subscription"] = "Abonelikler", ["MerchantAddOn"] = "Ek paketler", ["UsageCounter"] = "Kullanım sayaçları"
    };

    public static string PluralOf(string clrName) => Plural.GetValueOrDefault(clrName, clrName);
}
