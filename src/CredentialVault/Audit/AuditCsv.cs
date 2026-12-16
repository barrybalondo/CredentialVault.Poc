namespace CredentialVault;

internal static class AuditCsv
{
    public static string Cell(string? field)
    {
        var text = field ?? "";
        var start = text.TrimStart();

        if (start.Length > 0 && "=+-@".Contains(start[0]))
        {
            text = "'" + text;
        }

        return "\"" + text.Replace("\"", "\"\"") + "\"";
    }
}
