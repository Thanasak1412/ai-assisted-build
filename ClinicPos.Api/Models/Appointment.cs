namespace ClinicPos.Api.Models;

public sealed class Appointment
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid PatientId { get; set; }
    public Guid? BranchId { get; set; }
    public DateTime StartsAt { get; set; }
    public DateTime CreatedAt { get; set; }
}