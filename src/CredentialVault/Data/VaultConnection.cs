using Microsoft.Data.SqlClient;

namespace CredentialVault;

public static class VaultConnection
{
    public static string Configure(string? connection)
    {
        if (string.IsNullOrWhiteSpace(connection))
        {
            throw new InvalidOperationException("Configure ConnectionStrings:Vault.");
        }

        SqlConnectionStringBuilder sql;

        try
        {
            sql = new SqlConnectionStringBuilder(connection);
        }
        catch (Exception exception) when (exception is ArgumentException or FormatException or OverflowException)
        {
            // Parser errors can echo parts of the supplied connection string.
            throw new InvalidOperationException("Invalid ConnectionStrings:Vault format.");
        }

        string[] systemDatabases = ["master", "model", "msdb", "tempdb"];
        if (string.IsNullOrWhiteSpace(sql.DataSource)
            || string.IsNullOrWhiteSpace(sql.InitialCatalog)
            || systemDatabases.Contains(sql.InitialCatalog.Trim(), StringComparer.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("ConnectionStrings:Vault requires a server and a dedicated, non-system database.");
        }

        if (sql.Encrypt == SqlConnectionEncryptOption.Optional)
        {
            sql.Encrypt = SqlConnectionEncryptOption.Mandatory;
        }

        return sql.ConnectionString;
    }
}
