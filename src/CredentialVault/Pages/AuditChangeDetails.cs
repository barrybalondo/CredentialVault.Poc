using System.Text.Json.Serialization;

namespace CredentialVault.Pages;

internal sealed record AuditChangeDetails([property: JsonPropertyName("fields")] IReadOnlyList<string>? Fields);
