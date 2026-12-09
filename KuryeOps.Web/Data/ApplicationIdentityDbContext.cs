using KuryeOps.Web.Models.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace KuryeOps.Web.Data;

/// <summary>
/// Identity tabloları (code-first, migration ile). Alan şemasıyla aynı veritabanında,
/// ama ayrı "auth" şemasında durur; böylece "--schema dbo" ile yapılan
/// Scaffold-DbContext AspNet* tablolarını alan modeline katmaz.
/// ("identity" adı T-SQL'de ayrılmış kelime olduğu için kullanılmadı.)
/// </summary>
public class ApplicationIdentityDbContext(DbContextOptions<ApplicationIdentityDbContext> options)
    : IdentityDbContext<ApplicationUser>(options)
{
    public const string Schema = "auth";

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.HasDefaultSchema(Schema);

        builder.Entity<ApplicationUser>(b =>
        {
            b.Property(u => u.FullName).HasMaxLength(120).IsRequired();
            b.Property(u => u.CreatedAt).HasDefaultValueSql("SYSUTCDATETIME()");
            // IsActive'e bilinçli olarak DB varsayılanı verilmedi: bool + HasDefaultValue(true)
            // olduğunda EF "false" değerini gönderemez ve kayıt sessizce aktif olur.
        });
    }
}
