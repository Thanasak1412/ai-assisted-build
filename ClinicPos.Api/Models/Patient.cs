namespace ClinicPos.Api.Models;

public sealed class Patient
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid? PrimaryBranchId { get; set; }
    public string FirstName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public string PhoneNumber { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
}