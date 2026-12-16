using System.Text.Json;

namespace CredentialVault;

public sealed class AuditLog(
    VaultDb db,
    IHttpContextAccessor httpContextAccessor,
    TimeProvider clock)
{
    public async Task RecordSessionAsync(string action)
    {
        Add("SignIn", action);

        await db.SaveChangesAsync();
    }

    public void Add(
        string category,
        string action,
        string? targetType = null,
        Guid? targetId = null,
        string? targetName = null,
        Guid? vaultId = null,
        bool personal = false,
        string? failure = null,
        string[]? fields = null,
        AppUser? actor = null)
    {
        var context = httpContextAccessor.HttpContext;
        actor ??= context?.Items[typeof(AppUser)] as AppUser;
        var system = context == null;
        var actorRole = system ? "System" : "Anonymous";

        if (actor != null)
        {
            var admin = db.UserRoles.Any(userRole => userRole.UserId == actor.Id
                && db.Roles.Any(role => role.Id == userRole.RoleId && role.Name == "Admin"));
            actorRole = admin ? "Admin" : "User";

            if (vaultId.HasValue && !personal && actorRole != "Admin")
            {
                actorRole = db.Members.Where(member => member.UserId == actor.Id && member.VaultId == vaultId)
                    .Select(member => member.Role).FirstOrDefault() ?? actorRole;
            }
        }

        db.Events.Add(new AuditEvent(
            id: Guid.NewGuid(),
            eventDate: clock.GetUtcNow().UtcDateTime,
            actorUserId: actor?.Id,
            actorName: actor?.DisplayName ?? (system ? "Credential Vault" : "Unknown"),
            actorEmail: actor?.Email ?? "",
            actorRole: actorRole,
            category: category,
            eventType: action,
            succeeded: failure == null,
            failureReason: failure,
            targetType: targetType,
            targetId: targetId,
            targetName: targetName,
            vaultId: vaultId,
            personal: personal,
            details: fields == null ? null : JsonSerializer.Serialize(new { fields }),
            ipAddress: context?.Connection.RemoteIpAddress?.ToString() ?? "",
            userAgent: Device(context?.Request.Headers.UserAgent.ToString() ?? "")));
    }

    public static string Device(string agent)
    {
        if (agent.Length == 0)
        {
            return "";
        }

        var browser = agent switch
        {
            _ when agent.Contains("Edg/") => "Edge",
            _ when agent.Contains("Firefox/") => "Firefox",
            _ when agent.Contains("Chrome/") => "Chrome",
            _ when agent.Contains("Safari/") => "Safari",
            _ => "Other"
        };

        var os = agent switch
        {
            _ when agent.Contains("Windows") => "Windows",
            _ when agent.Contains("Android") => "Android",
            _ when agent.Contains("iPhone") || agent.Contains("iPad") => "iOS",
            _ when agent.Contains("Mac") => "macOS",
            _ when agent.Contains("Linux") => "Linux",
            _ => "unknown OS"
        };

        return $"{browser} on {os}";
    }
}
