using KuryeOps.Web.Constants;

namespace KuryeOps.Tests;

public class RoleRoutesTests
{
    [Theory]
    [InlineData(new[] { "MerchantStaff" }, "/Orders")]
    [InlineData(new[] { "Dispatcher" }, "/Dashboard")]
    [InlineData(new[] { "Admin", "MerchantStaff" }, "/Dashboard")]
    [InlineData(new[] { "Courier" }, "/Courier")]
    [InlineData(new[] { "Customer" }, "/Portal")]
    [InlineData(new string[0], "/Account/AccessDenied")]
    public void Home_Page_By_Role(string[] roles, string expected) => Assert.Equal(expected, RoleRoutes.HomeFor(roles));
}
