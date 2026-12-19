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

    [Theory]
    [InlineData(new[] { "Courier" }, "/Courier")]              // saha: doğrudan kendi ekranı (telefonda bir dokunuş az)
    [InlineData(new[] { "CargoCourier" }, "/Kargo/Kargocu")]
    [InlineData(new[] { "Admin" }, "/Panel")]
    [InlineData(new[] { "MerchantStaff" }, "/Panel")]
    [InlineData(new[] { "SeaOperator" }, "/Panel")]
    [InlineData(new[] { "CargoOperator" }, "/Panel")]
    public void After_Login_Goes_To_Panel_Home_Except_Field_Couriers(string[] roles, string expected) => Assert.Equal(expected, RoleRoutes.AfterLogin(roles));
}
