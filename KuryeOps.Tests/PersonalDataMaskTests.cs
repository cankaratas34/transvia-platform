using KuryeOps.Web.Infrastructure;

namespace KuryeOps.Tests;

public class PersonalDataMaskTests
{
    [Theory]
    [InlineData("+90 532 111 22 33", "+90 5** *** ** 33")]
    [InlineData("05321112233", "05*******33")]
    [InlineData("ayse.yilmaz@ornek.com", "a***@ornek.com")]
    [InlineData("a@b.co", "a***@b.co")]
    [InlineData("", "")]
    [InlineData("https://magaza.test/hook", "https://magaza.test/hook")]   // adres kişisel veri değil
    public void Recipient_Is_Masked(string input, string expected) =>
        Assert.Equal(expected, PersonalDataMask.Recipient(input));
}
