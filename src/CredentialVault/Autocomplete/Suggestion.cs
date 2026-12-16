using System.Text.Json.Serialization;

namespace CredentialVault;

public sealed record Suggestion(string Value, string Label, string? Detail, string? Badge)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool ShowAdminReminder { get; init; }
}
