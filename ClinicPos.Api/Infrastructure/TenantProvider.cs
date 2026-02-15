namespace ClinicPos.Api.Infrastructure;

public interface ITenantProvider
{
    Guid TenantId { get; }
}

public sealed class TenantProvider : ITenantProvider
{
    private Guid _tenantId;

    public Guid TenantId => _tenantId;

    public void SetTenant(Guid tenantId)
    {
        _tenantId = tenantId;
    }
}