using System.Globalization;

namespace KuryeOps.Web.Services;

/// <summary>
/// Sektöre göre değişen terimler (kurye/sürücü/gemi, sipariş/kargo/sevkiyat).
/// View'lar bu kelimeleri sabit yazmaz, buradan alır.
/// </summary>
public interface ITermService
{
    /// <summary>Taşıyıcı birim, ör. "Kurye", "Sürücü", "Gemi".</summary>
    string Unit { get; }

    /// <summary>Çoğul, ör. "Kuryeler".</summary>
    string Units { get; }

    /// <summary>Taşınan iş, ör. "Sipariş", "Kargo", "Sevkiyat".</summary>
    string Item { get; }

    /// <summary>Çoğul, ör. "Siparişler".</summary>
    string Items { get; }

    /// <summary>Cümle içi küçük harfli biçim (Türkçe kurallarıyla), ör. "kurye".</summary>
    string Lower(string term);
}

public sealed class TermService(ISectorContext sector) : ITermService
{
    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

    public string Unit => sector.Current.UnitTerm;
    public string Units => Plural(Unit);
    public string Item => sector.Current.ItemTerm;
    public string Items => Plural(Item);

    public string Lower(string term) => term.ToLower(Tr);

    /// <summary>Türkçe çoğul eki: son ünlü kalın (a, ı, o, u) ise "-lar", ince ise "-ler".</summary>
    public static string Plural(string word)
    {
        for (var i = word.Length - 1; i >= 0; i--)
        {
            switch (char.ToLower(word[i], Tr))
            {
                case 'a' or 'ı' or 'o' or 'u': return word + "lar";
                case 'e' or 'i' or 'ö' or 'ü': return word + "ler";
            }
        }
        return word + "ler";
    }
}
