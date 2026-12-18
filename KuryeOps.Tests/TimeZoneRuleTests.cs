namespace KuryeOps.Tests;

/// <summary>TZ öykünmesinin çalıştığını sabitler: TZ=UTC ile koşulduğunda makine saat dilimi gerçekten UTC olmalı.</summary>
public class TimeZoneRuleTests
{
    [Fact]
    public void Tz_environment_variable_is_honoured()
    {
        var tz = Environment.GetEnvironmentVariable("TZ");
        if (tz is "UTC" or "Etc/UTC") Assert.Equal(TimeSpan.Zero, TimeZoneInfo.Local.BaseUtcOffset);
    }
}
