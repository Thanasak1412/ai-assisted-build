using ClinicPos.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace ClinicPos.Api.Infrastructure;

public sealed class ApplicationDbContext(DbContextOptions<ApplicationDbContext> options) : DbContext(options)
{
    public DbSet<Patient> Patients => Set<Patient>();
    public DbSet<Appointment> Appointments => Set<Appointment>();
    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<Branch> Branches => Set<Branch>();
    public DbSet<AppUser> Users => Set<AppUser>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Tenant>(entity =>
        {
            entity.ToTable("tenants");
            entity.HasKey(t => t.Id);

            entity.Property(t => t.Id)
                .HasColumnType("uuid");

            entity.Property(t => t.Name)
                .IsRequired()
                .HasMaxLength(150)
                .HasColumnType("character varying(150)");

            entity.Property(t => t.CreatedAt)
                .IsRequired()
                .HasColumnType("timestamp with time zone")
                .HasDefaultValueSql("now()")
                .ValueGeneratedOnAdd();

            entity.HasIndex(t => t.Name).IsUnique();
        });

        modelBuilder.Entity<Branch>(entity =>
        {
            entity.ToTable("branches");
            entity.HasKey(b => b.Id);

            entity.Property(b => b.Id)
                .HasColumnType("uuid");

            entity.Property(b => b.TenantId)
                .IsRequired()
                .HasColumnType("uuid");

            entity.Property(b => b.Name)
                .IsRequired()
                .HasMaxLength(120)
                .HasColumnType("character varying(120)");

            entity.Property(b => b.CreatedAt)
                .IsRequired()
                .HasColumnType("timestamp with time zone")
                .HasDefaultValueSql("now()")
                .ValueGeneratedOnAdd();

            entity.HasIndex(b => new { b.TenantId, b.Name }).IsUnique();

            entity.HasOne<Tenant>()
                .WithMany()
                .HasForeignKey(b => b.TenantId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<AppUser>(entity =>
        {
            entity.ToTable("users");
            entity.HasKey(u => u.Id);

            entity.Property(u => u.Id)
                .HasColumnType("uuid");

            entity.Property(u => u.TenantId)
                .IsRequired()
                .HasColumnType("uuid");

            entity.Property(u => u.BranchId)
                .HasColumnType("uuid");

            entity.Property(u => u.UserName)
                .IsRequired()
                .HasMaxLength(120)
                .HasColumnType("character varying(120)");

            entity.Property(u => u.Role)
                .IsRequired()
                .HasMaxLength(30)
                .HasColumnType("character varying(30)");

            entity.Property(u => u.CreatedAt)
                .IsRequired()
                .HasColumnType("timestamp with time zone")
                .HasDefaultValueSql("now()")
                .ValueGeneratedOnAdd();

            entity.HasIndex(u => new { u.TenantId, u.UserName }).IsUnique();

            entity.HasOne<Tenant>()
                .WithMany()
                .HasForeignKey(u => u.TenantId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne<Branch>()
                .WithMany()
                .HasForeignKey(u => u.BranchId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Patient>(entity =>
        {
            entity.ToTable("patients");
            entity.HasKey(p => p.Id);

            entity.Property(p => p.Id)
                .HasColumnType("uuid");

            entity.Property(p => p.TenantId)
                .IsRequired()
                .HasColumnType("uuid");

            entity.Property(p => p.PrimaryBranchId)
                .HasColumnType("uuid");

            entity.Property(p => p.FirstName)
                .IsRequired()
                .HasMaxLength(100)
                .HasColumnType("character varying(100)");

            entity.Property(p => p.LastName)
                .IsRequired()
                .HasMaxLength(100)
                .HasColumnType("character varying(100)");

            entity.Property(p => p.PhoneNumber)
                .IsRequired()
                .HasMaxLength(30)
                .HasColumnType("character varying(30)");

            entity.Property(p => p.CreatedAt)
                .IsRequired()
                .HasColumnType("timestamp with time zone")
                .HasDefaultValueSql("now()")
                .ValueGeneratedOnAdd();

            entity.HasIndex(p => new { p.TenantId, p.PhoneNumber }).IsUnique();

            entity.HasOne<Tenant>()
                .WithMany()
                .HasForeignKey(p => p.TenantId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne<Branch>()
                .WithMany()
                .HasForeignKey(p => p.PrimaryBranchId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Appointment>(entity =>
        {
            entity.ToTable("appointments");
            entity.HasKey(a => a.Id);

            entity.Property(a => a.Id)
                .HasColumnType("uuid");

            entity.Property(a => a.TenantId)
                .IsRequired()
                .HasColumnType("uuid");

            entity.Property(a => a.PatientId)
                .IsRequired()
                .HasColumnType("uuid");

            entity.Property(a => a.BranchId)
                .HasColumnType("uuid");

            entity.Property(a => a.StartsAt)
                .IsRequired()
                .HasColumnType("timestamp with time zone");

            entity.Property(a => a.CreatedAt)
                .IsRequired()
                .HasColumnType("timestamp with time zone")
                .HasDefaultValueSql("now()")
                .ValueGeneratedOnAdd();

            entity.HasIndex(a => new { a.TenantId, a.StartsAt });

            entity.HasOne<Tenant>()
                .WithMany()
                .HasForeignKey(a => a.TenantId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne<Patient>()
                .WithMany()
                .HasForeignKey(a => a.PatientId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne<Branch>()
                .WithMany()
                .HasForeignKey(a => a.BranchId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }
}
