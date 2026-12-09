using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http;

namespace KuryeOps.Web.Services.Admin;

/// <summary>
/// Kurye belgelerinin dosyaları: wwwroot dışında, rastgele adla (32 onaltılık + uzantı) saklanır;
/// yalnızca yetkili indirme uç noktası okur. Kullanıcının verdiği dosya adı yalnızca veritabanında tutulur.
/// </summary>
public interface IDocumentStore
{
    Task<string> SaveAsync(IFormFile file, CancellationToken ct);
    /// <summary>Saklanan adın tam yolu; ad biçime uymuyorsa ya da dosya yoksa null (dizin dışına çıkılamaz).</summary>
    string? PathOf(string storedName);
    void Delete(string? storedName);
}

public sealed partial class DocumentStore(string root) : IDocumentStore
{
    private readonly string root = Path.GetFullPath(root);

    public async Task<string> SaveAsync(IFormFile file, CancellationToken ct)
    {
        Directory.CreateDirectory(root);
        var name = Guid.NewGuid().ToString("N") + DocumentRules.ExtensionOf(file.FileName);
        await using var target = new FileStream(Path.Combine(root, name), FileMode.CreateNew, FileAccess.Write);
        await file.CopyToAsync(target, ct);
        return name;
    }

    public string? PathOf(string storedName)
    {
        if (!StoredName().IsMatch(storedName)) return null;
        var path = Path.GetFullPath(Path.Combine(root, storedName));
        return path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) && File.Exists(path) ? path : null;
    }

    public void Delete(string? storedName)
    {
        if (storedName is not null && PathOf(storedName) is { } path) File.Delete(path);
    }

    [GeneratedRegex("^[0-9a-f]{32}\\.(pdf|jpg|png)$")]
    private static partial Regex StoredName();
}

/// <summary>Yükleme kuralları: yalnızca pdf/jpg/png, en fazla 5 MB, içerik imzası uzantıyla uyuşmalı.</summary>
public static class DocumentRules
{
    public const long MaxBytes = 5 * 1024 * 1024;

    public static readonly IReadOnlyDictionary<string, string> ContentTypes = new Dictionary<string, string>
    {
        [".pdf"] = "application/pdf", [".jpg"] = "image/jpeg", [".png"] = "image/png"
    };

    public static string ExtensionOf(string fileName)
    {
        var ext = Path.GetExtension(fileName).ToLowerInvariant();
        return ext == ".jpeg" ? ".jpg" : ext;
    }

    public static string? Check(IFormFile file)
    {
        var ext = ExtensionOf(file.FileName);
        if (!ContentTypes.ContainsKey(ext)) return "Yalnızca pdf, jpg ya da png dosyası yüklenebilir.";
        if (file.Length == 0) return "Dosya boş.";
        if (file.Length > MaxBytes) return "Dosya en fazla 5 MB olabilir.";
        Span<byte> head = stackalloc byte[8];
        using var stream = file.OpenReadStream();
        var read = stream.Read(head);
        var ok = ext switch
        {
            ".pdf" => read >= 4 && head[..4].SequenceEqual("%PDF"u8),
            ".jpg" => read >= 3 && head[0] == 0xFF && head[1] == 0xD8 && head[2] == 0xFF,
            ".png" => read >= 8 && head.SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }),
            _ => false
        };
        return ok ? null : "Dosyanın içeriği uzantısıyla uyuşmuyor (gerçek bir pdf/jpg/png değil).";
    }
}
