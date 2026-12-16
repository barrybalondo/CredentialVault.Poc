using System.Collections.Immutable;

namespace CredentialVault;

internal sealed record SignInChallenge(
    Guid UserId,
    string? Stamp,
    bool RememberEmail,
    DateTimeOffset Issued,
    ImmutableArray<byte> Digest);
