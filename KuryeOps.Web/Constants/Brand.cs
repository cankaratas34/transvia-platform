namespace KuryeOps.Web.Constants;

/// <summary>Arayüzde görünen marka. Kod, ad alanları ve protokol başlıkları (X-KuryeOps-*) değişmez.</summary>
public static class Brand
{
    public const string Name = "Transvia";
    public const string ApiTitle = "Transvia Mağaza API'si";
    public const string Icon = "/img/transvia-uygulama-ikonu.svg";
    /// <summary>Panelin tek vurgu rengi. Mod renkleri yalnızca kartlarda ve çiplerde (tokens.css --mode-*).</summary>
    public const string Accent = "#ff7a1a";
}
