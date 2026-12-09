using System.Text;

namespace KuryeOps.Web.Infrastructure;

/// <summary>Ekranda ve günlükte gösterilen kişisel veriyi (telefon, e-posta) maskeler. Veritabanındaki değer değişmez.</summary>
public static class PersonalDataMask
{
    public static string Recipient(string? value)
    {
        if (string.IsNullOrEmpty(value) || value.Contains("://")) return value ?? "";

        var at = value.IndexOf('@');
        if (at > 0) return value[0] + "***" + value[at..];

        var digits = value.Count(char.IsDigit);
        if (digits < 7) return value;

        // Ülke kodu (+90) ve operatörün ilk hanesi ile son iki hane görünür kalır.
        var keepStart = value.TrimStart().StartsWith('+') ? 3 : 2;
        var sb = new StringBuilder(value.Length);
        var seen = 0;
        foreach (var ch in value)
        {
            if (!char.IsDigit(ch)) { sb.Append(ch); continue; }
            seen++;
            sb.Append(seen <= keepStart || seen > digits - 2 ? ch : '*');
        }
        return sb.ToString();
    }
}
