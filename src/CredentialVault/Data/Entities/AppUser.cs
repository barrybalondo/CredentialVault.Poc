using Microsoft.AspNetCore.Identity;

namespace CredentialVault;

public sealed class AppUser : IdentityUser<Guid>
{
    public string DisplayName { get; set; } = "";

    public bool IsDisabled { get; set; }

    public DateTime? InvitedDate { get; set; }

    public DateTime? DeletedDate { get; set; }

    public DateTime? PasswordChanged { get; set; }

    public DateTime? LastSignIn { get; set; }

    public string? PendingEmail { get; set; }

    public AppUser()
    {
        Id = Guid.NewGuid();
        SecurityStamp = Guid.NewGuid().ToString();
    }
}
