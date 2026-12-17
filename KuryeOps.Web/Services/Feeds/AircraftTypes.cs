namespace KuryeOps.Web.Services.Feeds;

/// <summary>
/// Uçak tipi ve kargo uçuşu tanıma. Canlı ADS-B verisinde tip ve yük türü gelmez: tip, simülasyonda ve bilinmeyen uçuşlarda çağrı adından
/// kararlı biçimde seçilir (ekranda "tahmini" yazılır); kargo, bilinen kargo işletmecisi önekinden ya da kargo uçuş numarası
/// aralığından (6000-8999, IATA kodlu) anlaşılır.
/// </summary>
public static class AircraftTypes
{
    public static readonly string[] Freighters = ["B777F", "B747-8F", "A330-200F", "B767-300F", "A321P2F", "B737-800BCF"];
    public static readonly string[] Passenger = ["A320neo", "A321neo", "B737 MAX 8", "B737-800", "A330-300", "B787-9", "A350-900", "B777-300ER"];

    /// <summary>Yalnızca kargo uçuran işletmecilerin ICAO önekleri.</summary>
    private static readonly string[] CargoOperators = ["FDX", "UPS", "GTI", "CLX", "BCS", "ABW", "CKS", "MPH", "DHK", "BOX", "GEC", "CAO", "ACX", "CKK", "MSX", "TAY", "NCA"];

    public static bool IsCargoCallsign(string? callsign)
    {
        if (string.IsNullOrWhiteSpace(callsign)) return false;
        var c = callsign.Trim().ToUpperInvariant();
        if (CargoOperators.Any(p => c.StartsWith(p, StringComparison.Ordinal))) return true;
        // IATA biçimi: iki karakter havayolu + numara; 6000-8999 kargo uçuşu kabul edilir (TK6xxx, LH8xxx, QR8xxx...).
        if (c.Length >= 5 && char.IsLetterOrDigit(c[0]) && char.IsLetter(c[1]) && c[2..].All(char.IsDigit) && int.TryParse(c[2..], out var n))
            return n is >= 6000 and <= 8999;
        return false;
    }

    /// <summary>Çağrı adına göre kararlı tip (süreçler arası aynı: string.GetHashCode kullanılmaz).</summary>
    public static string For(string key, bool cargo)
    {
        var h = 17u;
        foreach (var ch in key) h = h * 31 + ch;
        var list = cargo ? Freighters : Passenger;
        return list[h % (uint)list.Length];
    }
}
