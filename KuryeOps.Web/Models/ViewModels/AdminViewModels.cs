using KuryeOps.Web.Services.Admin;

namespace KuryeOps.Web.Models.ViewModels;

public sealed record AdminListViewModel(IAdminResource Resource, AdminListPage Page);

/// <summary>Ortak form sayfası: kaynağın ViewModel'i (Form) ve açılır liste seçenekleri.</summary>
public sealed record AdminFormViewModel(IAdminResource Resource, string? Id, object Form, AdminOptions Options)
{
    public bool IsNew => Id is null;
}

public sealed record AdminDetailViewModel(IAdminResource Resource, string Id, AdminDetail Detail);
