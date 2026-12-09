namespace KuryeOps.Web.Services.Orders;

/// <summary>Siparişe uygun kuryeyi seçip teslimata yazar. Aday yoksa null döner.</summary>
public interface ICourierAssignmentService
{
    Task<int?> AssignAsync(int orderId, CancellationToken ct = default);
}
