using Microsoft.Data.SqlClient;

namespace CredentialVault;

public static class VaultConnection
{
    public static string Configure(string? connection, bool development)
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
        string[] localServers = ["host.docker.internal,1433", "localhost,1433", "127.0.0.1,1433", "localhost"];
        var allowLocalCertificate = development
            && localServers.Contains(sql.DataSource, StringComparer.OrdinalIgnoreCase);

        if (string.IsNullOrWhiteSpace(sql.DataSource)
            || string.IsNullOrWhiteSpace(sql.InitialCatalog)
            || systemDatabases.Contains(sql.InitialCatalog.Trim(), StringComparer.OrdinalIgnoreCase)
            || (sql.TrustServerCertificate && !allowLocalCertificate))
        {
            throw new InvalidOperationException("Check the SQL server, dedicated database and certificate trust settings.");
        }

        if (sql.Encrypt == SqlConnectionEncryptOption.Optional)
        {
            sql.Encrypt = SqlConnectionEncryptOption.Mandatory;
        }

        return sql.ConnectionString;
    }
}
