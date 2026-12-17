using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace CredentialVault;

public sealed class VaultDb(DbContextOptions<VaultDb> options)
    : IdentityDbContext<AppUser, IdentityRole<Guid>, Guid>(options)
{
    public DbSet<Vault> Vaults => Set<Vault>();

    public DbSet<VaultMember> Members => Set<VaultMember>();

    public DbSet<Credential> Credentials => Set<Credential>();

    public DbSet<CredentialEnvironment> CredentialEnvironments => Set<CredentialEnvironment>();

    public DbSet<AuditEvent> Events => Set<AuditEvent>();

    internal IQueryable<Guid> AdminIds => UserRoles
        .Where(userRole => Roles.Any(role => role.Id == userRole.RoleId && role.Name == "Admin"))
        .Select(userRole => userRole.UserId);

    // Serialize changes to the same minimum-admin and last-owner invariants before
    // either transaction reads counts and then tries to upgrade shared locks.
    public Task LockRoleChangesAsync()
    {
        return Database.ExecuteSqlRawAsync("""
            DECLARE @Result INT
            EXEC @Result = sys.sp_getapplock
                @Resource = N'CredentialVault.RoleChanges',
                @LockMode = 'Exclusive',
                @LockOwner = 'Transaction',
                @LockTimeout = 15000;
            IF @Result < 0
                THROW 50001, 'Role change lock unavailable.', 1;
            """);
    }

    protected override void OnModelCreating(ModelBuilder model)
    {
        base.OnModelCreating(model);

        var userBuilder = model.Entity<AppUser>();
        userBuilder.Property(user => user.DisplayName).HasMaxLength(256);
        userBuilder.Property(user => user.PendingEmail).HasMaxLength(256);
        userBuilder.HasIndex(user => user.NormalizedEmail).IsUnique();

        // Keep both composite Identity primary keys within SQL Server's 900-byte clustered key limit.
        var loginBuilder = model.Entity<IdentityUserLogin<Guid>>();
        loginBuilder.Property(login => login.LoginProvider).HasMaxLength(128);
        loginBuilder.Property(login => login.ProviderKey).HasMaxLength(128);

        var tokenBuilder = model.Entity<IdentityUserToken<Guid>>();
        tokenBuilder.Property(token => token.LoginProvider).HasMaxLength(128);
        tokenBuilder.Property(token => token.Name).HasMaxLength(128);

        var vaultBuilder = model.Entity<Vault>();
        vaultBuilder.ToTable("Vault");
        vaultBuilder.Property(vault => vault.Name).HasMaxLength(200);
        vaultBuilder.Property(vault => vault.Description).HasMaxLength(500);
        vaultBuilder.HasIndex(vault => vault.OwnerUserId).IsUnique();
        vaultBuilder.HasOne<AppUser>()
            .WithMany()
            .HasForeignKey(vault => vault.OwnerUserId)
            .OnDelete(DeleteBehavior.Restrict);

        var memberBuilder = model.Entity<VaultMember>();
        memberBuilder.ToTable(
            "VaultMember",
            table => table.HasCheckConstraint("CK_MemberRole", "[Role] IN ('Owner', 'Editor', 'Viewer')"));
        memberBuilder.HasKey(member => new { member.VaultId, member.UserId });
        memberBuilder.Property(member => member.Role).HasMaxLength(20);
        memberBuilder.HasOne(member => member.User)
            .WithMany()
            .HasForeignKey(member => member.UserId)
            .OnDelete(DeleteBehavior.Restrict);

        var environmentBuilder = model.Entity<CredentialEnvironment>();
        environmentBuilder.ToTable("CredentialEnvironment", "dbo");
        environmentBuilder.HasKey(environment => environment.Name);
        environmentBuilder.Property(environment => environment.Name).HasMaxLength(20);
        environmentBuilder.Property(environment => environment.BadgeColor)
            .HasMaxLength(9)
            .IsUnicode(false)
            .HasDefaultValue("secondary");

        var credentialBuilder = model.Entity<Credential>();
        credentialBuilder.ToTable("Credential");
        credentialBuilder.HasIndex(credential => new { credential.VaultId, credential.DeletedDate, credential.Name });
        credentialBuilder.Property(credential => credential.Name).HasMaxLength(200);
        credentialBuilder.Property(credential => credential.Type).HasMaxLength(20);
        credentialBuilder.Property(credential => credential.Username).HasMaxLength(256);
        credentialBuilder.Property(credential => credential.Url).HasMaxLength(500);
        credentialBuilder.Property(credential => credential.Host).HasMaxLength(255);
        credentialBuilder.Property(credential => credential.DatabaseName).HasMaxLength(128);
        credentialBuilder.Property(credential => credential.TenantId).HasMaxLength(64);
        credentialBuilder.Property(credential => credential.Owner).HasMaxLength(200);
        credentialBuilder.Property(credential => credential.Environment).HasMaxLength(20);
        credentialBuilder.HasOne<CredentialEnvironment>()
            .WithMany()
            .HasForeignKey(credential => credential.Environment)
            .OnDelete(DeleteBehavior.Restrict);
        credentialBuilder.HasOne(credential => credential.Vault)
            .WithMany()
            .HasForeignKey(credential => credential.VaultId)
            .OnDelete(DeleteBehavior.Restrict);

        // Snapshots deliberately survive deletion of their original subjects.
        var auditEventBuilder = model.Entity<AuditEvent>();
        auditEventBuilder.ToTable("AuditEvent");

        // EF needs explicit mappings for get-only properties on the immutable event.
        auditEventBuilder.HasKey(auditEvent => auditEvent.Id);
        auditEventBuilder.Property(auditEvent => auditEvent.Succeeded);
        auditEventBuilder.Property(auditEvent => auditEvent.VaultId);
        auditEventBuilder.Property(auditEvent => auditEvent.Personal);
        auditEventBuilder.Property(auditEvent => auditEvent.Details);
        auditEventBuilder.HasIndex(auditEvent => auditEvent.EventDate);
        auditEventBuilder.HasIndex(auditEvent => new { auditEvent.ActorUserId, auditEvent.EventDate });
        auditEventBuilder.HasIndex(auditEvent => new { auditEvent.TargetId, auditEvent.EventDate });
        auditEventBuilder.HasIndex(auditEvent => new { auditEvent.VaultId, auditEvent.EventDate });
        auditEventBuilder.Property(auditEvent => auditEvent.ActorName).HasMaxLength(256);
        auditEventBuilder.Property(auditEvent => auditEvent.ActorEmail).HasMaxLength(256);
        auditEventBuilder.Property(auditEvent => auditEvent.ActorRole).HasMaxLength(20);
        auditEventBuilder.Property(auditEvent => auditEvent.Category).HasMaxLength(20);
        auditEventBuilder.Property(auditEvent => auditEvent.EventType).HasMaxLength(100);
        auditEventBuilder.Property(auditEvent => auditEvent.FailureReason).HasMaxLength(200);
        auditEventBuilder.Property(auditEvent => auditEvent.TargetType).HasMaxLength(20);
        auditEventBuilder.Property(auditEvent => auditEvent.TargetName).HasMaxLength(256);
        auditEventBuilder.Property(auditEvent => auditEvent.IpAddress).HasMaxLength(45);
        auditEventBuilder.Property(auditEvent => auditEvent.UserAgent).HasMaxLength(400);

        var utcConverter = new ValueConverter<DateTime, DateTime>(
            value => value,
            value => DateTime.SpecifyKind(value, DateTimeKind.Utc));

        foreach (var field in model.Model.GetEntityTypes().SelectMany(entityType => entityType.GetProperties()))
        {
            if (field.ClrType == typeof(DateTime) || field.ClrType == typeof(DateTime?))
            {
                field.SetValueConverter(utcConverter);
            }
        }
    }
}
