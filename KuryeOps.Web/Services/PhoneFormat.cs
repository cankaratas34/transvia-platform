namespace KuryeOps.Web.Services;

/// <summary>
/// Türkiye telefon numarasının ekran biçimi (madde 19): "+90 532 000 01 01". Saklanan değer ham kalır; yalnızca gösterilirken
/// biçimlenir. "+905320000101", "905320000101", "05320000101" ve "5320000101" aynı çıktıyı verir. Tanınmayan değer olduğu gibi döner.
/// Herkese açık takipteki maskeleme (PersonalDataMask) bundan bağımsızdır.
/// </summary>
public static class PhoneFormat
{
    public static string? Display(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return raw;
        if (raw.Any(ch => !(char.IsAsciiDigit(ch) || ch is ' ' or '+' or '-' or '(' or ')' or '.'))) return raw;
        var digits = new string(raw.Where(char.IsAsciiDigit).ToArray());
        var national = digits.Length switch
        {
            12 when digits.StartsWith("90", StringComparison.Ordinal) => digits[2..],
            11 when digits.StartsWith('0') => digits[1..],
            10 when digits[0] != '0' => digits,
            _ => null
        };
        return national is null ? raw : $"+90 {national[..3]} {national[3..6]} {national[6..8]} {national[8..]}";
    }
}
