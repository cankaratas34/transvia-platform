namespace KuryeOps.Web.Models.ViewModels;

/// <summary>Deniz / Hava / Demiryolu ekranının ortak modeli. Ekran verisi (sevkiyatlar) sayfa açılınca yetkili uç noktalardan çekilir.</summary>
public sealed record FreightScreenViewModel(string Mode, string Label, string Badge, string? Degraded, bool CanMark, string? UpgradeMessage = null);
