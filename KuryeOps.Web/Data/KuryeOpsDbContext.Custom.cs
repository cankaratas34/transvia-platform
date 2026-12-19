using KuryeOps.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace KuryeOps.Web.Data;

/// <summary>Scaffold çıktısına dokunmadan yapılan model ayarları (yeniden scaffold'da korunur).</summary>
public partial class KuryeOpsDbContext
{
    partial void OnModelCreatingPartial(ModelBuilder modelBuilder)
    {
        // Durum güncellemesi "WHERE OrderStatusId = <okunan değer>" ile yapılır: aynı anda iki kişi
        // aynı geçişi denerse ikincisinin güncellemesi 0 satır etkiler ve DbUpdateConcurrencyException alır.
        // (RowVersion da belirteçtir; bu ek koşul bellek içi test sağlayıcısında da aynı davranışı verir.)
        modelBuilder.Entity<Order>().Property(o => o.OrderStatusId).IsConcurrencyToken();

        // Kilometre taşı yazımı: iki sekme aynı taşı aynı anda işaretlerse biri kazanır, diğeri DbUpdateConcurrencyException (409).
        modelBuilder.Entity<Shipment>().Property(s => s.CurrentMilestoneSeq).IsConcurrencyToken();
        modelBuilder.Entity<ShipmentMilestone>().Property(m => m.Status).IsConcurrencyToken();

        // Kargo durumu: iki kişi aynı kargoyu aynı anda ilerletirse biri kazanır, diğeri 409.
        modelBuilder.Entity<CargoShipment>().Property(s => s.Status).IsConcurrencyToken();

        // Yemek siparişi: restoranın kabul/ret kararı ve kurye ataması yarışırsa biri kazanır, diğeri 409.
        modelBuilder.Entity<FoodOrder>().Property(f => f.Status).IsConcurrencyToken();

        // Abonelik geçmişi: mağaza başına çok satır, yalnızca biri "Active" (veritabanında filtreli tekil indeks).
        // Scaffold bunu bire-bir kurduğu için yeniden bire-çok tanımlanır (Merchant.Custom.cs).
        modelBuilder.Entity<Merchant>().Ignore(m => m.Subscription);
        modelBuilder.Entity<Subscription>()
            .HasOne(s => s.Merchant).WithMany(m => m.Subscriptions)
            .HasForeignKey(s => s.MerchantId)
            .OnDelete(DeleteBehavior.ClientSetNull)
            .HasConstraintName("FK_Subscriptions_Merchants");

        // Yeniden planlama talepleri: siparişte çok talep, yalnızca biri "Pending" (filtreli tekil indeks). Order.Custom.cs.
        modelBuilder.Entity<Order>().Ignore(o => o.DeliveryRescheduleRequest);
        modelBuilder.Entity<DeliveryRescheduleRequest>()
            .HasOne(r => r.Order).WithMany(o => o.DeliveryRescheduleRequests)
            .HasForeignKey(r => r.OrderId)
            .OnDelete(DeleteBehavior.ClientSetNull)
            .HasConstraintName("FK_DeliveryRescheduleRequests_Orders");
    }
}
