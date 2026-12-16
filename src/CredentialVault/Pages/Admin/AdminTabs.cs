namespace CredentialVault.Pages.Admin;

public sealed record AdminTabs(int TeamCount, int UserCount)
{
    public static string Initials(string name)
        => string.Concat(name.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Take(2).Select(part => char.ToUpperInvariant(part[0])));

    public static string Badge(string status) => status switch
    {
        "Active" => "bg-success-subtle text-success-emphasis",
        "Locked out" => "bg-danger-subtle text-danger-emphasis",
        "Pending" => "bg-warning-subtle text-warning-emphasis",
        _ => "bg-secondary-subtle text-secondary-emphasis"
    };
}
