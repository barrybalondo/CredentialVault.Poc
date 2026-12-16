namespace CredentialVault;

public sealed class LoginResult(
    string? error = null,
    DateTimeOffset? lockedUntil = null,
    bool needsVerification = false,
    bool invalidCode = false)
{
    public string? Error { get; } = error;

    public DateTimeOffset? LockedUntil { get; } = lockedUntil;

    public bool NeedsVerification { get; } = needsVerification;

    public bool InvalidCode { get; } = invalidCode;
}
