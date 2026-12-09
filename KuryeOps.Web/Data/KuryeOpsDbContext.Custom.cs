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
    }
}
