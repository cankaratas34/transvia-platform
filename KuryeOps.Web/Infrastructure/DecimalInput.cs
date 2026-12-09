using System.Globalization;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.ModelBinding.Binders;

namespace KuryeOps.Web.Infrastructure;

/// <summary>
/// Formdaki ondalık sayılar: hem "1,30" hem "1.30" 1,30 olarak okunur. Türkçe kültürde varsayılan bağlayıcı
/// "1.30"u binlik ayırıcı sayıp 130 yapar; yönetim formlarında bu sessiz hata kabul edilemez.
/// İki ayırıcı birlikte varsa sondaki ondalık, öndeki binlik sayılır ("1.250,75" ve "1,250.75" → 1250,75).
/// </summary>
public static class DecimalInput
{
    public static decimal? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var s = text.Trim();
        var lastComma = s.LastIndexOf(',');
        var lastDot = s.LastIndexOf('.');
        if (lastComma >= 0 && lastDot >= 0)
        {
            var group = lastComma > lastDot ? '.' : ',';
            var dec = lastComma > lastDot ? ',' : '.';
            if (s.IndexOf(dec) != s.LastIndexOf(dec)) return null;
            s = s.Replace(group.ToString(), "").Replace(dec, '.');
        }
        else if (lastComma >= 0 || lastDot >= 0)
        {
            var sep = lastComma >= 0 ? ',' : '.';
            var parts = s.Split(sep);
            if (parts.Length == 2) s = parts[0] + "." + parts[1];
            else if (parts.Skip(1).All(p => p.Length == 3)) s = string.Concat(parts);   // yalnızca binlik ayırıcı
            else return null;
        }
        return decimal.TryParse(s, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value)
            ? value : null;
    }
}

/// <summary>decimal / decimal? için <see cref="DecimalInput"/> kullanan bağlayıcı (JSON gövdeleri etkilenmez).</summary>
public sealed class DecimalInputBinderProvider : IModelBinderProvider
{
    public IModelBinder? GetBinder(ModelBinderProviderContext context) =>
        context.Metadata.UnderlyingOrModelType == typeof(decimal) ? new Binder() : null;

    private sealed class Binder : IModelBinder
    {
        public Task BindModelAsync(ModelBindingContext ctx)
        {
            var result = ctx.ValueProvider.GetValue(ctx.ModelName);
            if (result == ValueProviderResult.None) return Task.CompletedTask;
            ctx.ModelState.SetModelValue(ctx.ModelName, result);
            var text = result.FirstValue;
            if (string.IsNullOrWhiteSpace(text))
            {
                if (!ctx.ModelMetadata.IsReferenceOrNullableType)
                    ctx.ModelState.TryAddModelError(ctx.ModelName, ctx.ModelMetadata.ModelBindingMessageProvider.ValueMustNotBeNullAccessor(ctx.ModelMetadata.GetDisplayName()));
                else ctx.Result = ModelBindingResult.Success(null);
                return Task.CompletedTask;
            }
            if (DecimalInput.Parse(text) is { } value) ctx.Result = ModelBindingResult.Success(value);
            else ctx.ModelState.TryAddModelError(ctx.ModelName, $"{ctx.ModelMetadata.GetDisplayName()} alanı sayı olmalı (ör. 12,5).");
            return Task.CompletedTask;
        }
    }
}
