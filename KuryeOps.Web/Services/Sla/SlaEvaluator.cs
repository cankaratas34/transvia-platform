namespace KuryeOps.Web.Services.Sla;

public enum SlaLevel { OnTime, Risk, Late }

/// <summary>
/// SLA seviyesinin tek kaynağı (harita, panel, kurye ekranı, izleme servisi). Tüm karşılaştırmalar tam tarih-saatle
/// yapılır; gece yarısını geçen sözler doğru değerlendirilir.
/// </summary>
public static class SlaEvaluator
{
    /// <param name="etaAt">Tahmini varış; bilinmiyorsa null (o zaman şu ana kadar geçen süreye bakılır).</param>
    /// <param name="deliveredAt">Teslim edildiyse canlı seviye her zaman OnTime'dır; sözün tutulup tutulmadığı <see cref="MetPromise"/> ile ölçülür.</param>
    public static SlaLevel Evaluate(DateTime now, DateTime createdAt, DateTime promisedAt, DateTime? etaAt, int warnMinutes, DateTime? deliveredAt = null)
    {
        if (deliveredAt is not null) return SlaLevel.OnTime;
        if (IsOverdue(now, promisedAt)) return SlaLevel.Late;
        var arrival = etaAt ?? now;
        if (arrival > promisedAt) return SlaLevel.Late;
        return (arrival - createdAt).TotalMinutes > warnMinutes ? SlaLevel.Risk : SlaLevel.OnTime;
    }

    /// <summary>Söz verilen zaman geçti mi (ETA bilinmeyen listelerde "Gecikti" etiketi). Evaluate'in Late kuralının ilk adımı.</summary>
    public static bool IsOverdue(DateTime now, DateTime promisedAt) => now > promisedAt;

    /// <summary>Teslim söz verilen zamanda ya da önce mi (raporlardaki SLA uyumu).</summary>
    public static bool MetPromise(DateTime deliveredAt, DateTime promisedAt) => deliveredAt <= promisedAt;

    public static string ToState(SlaLevel level) => level switch
    {
        SlaLevel.Late => Constants.SlaStates.Late,
        SlaLevel.Risk => Constants.SlaStates.Risk,
        _ => Constants.SlaStates.OnTime
    };
}
