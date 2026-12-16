using Microsoft.Data.SqlClient;
using Serilog;
using Serilog.Core;
using Serilog.Extensions.Logging;

namespace CredentialVault;

internal static class VaultLogging
{
    private const string OutputTemplate =
        "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {SourceContext} {Message:lj}{NewLine}";

    public static Logger? AddVaultLogging(this WebApplicationBuilder builder)
    {
        var section = builder.Configuration.GetSection("Logging");
        LoggingSettings settings;

        try
        {
            settings = new LoggingSettings(
                minimumLevel: section["MinimumLevel"],
                filePath: section["FilePath"],
                retainedFileCount: section["RetainedFileCount"],
                fileSizeLimitMB: section["FileSizeLimitMB"],
                contentRoot: builder.Environment.ContentRootPath);
        }
        catch (InvalidOperationException exception)
        {
            // LoggingSettings emits only fixed validation messages. Neither sink is available yet.
            Console.Error.WriteLine(exception.Message);

            return null;
        }

        var logger = CreateLogger(settings);
        builder.Logging.ClearProviders();
        builder.Logging.SetMinimumLevel(LogLevel.Trace);

        // Framework diagnostics can include token-bearing URLs, SQL parameters and request values.
        builder.Logging.AddFilter<SerilogLoggerProvider>((category, level) => category == "CredentialVault"
            || category?.StartsWith("CredentialVault.", StringComparison.Ordinal) == true);
        builder.Logging.AddProvider(new SerilogLoggerProvider(logger));

        return logger;
    }

    public static string FailureReason(Exception exception)
    {
        // EF may wrap SQL failures. Provider messages can expose connection or credential values.
        for (var error = exception; error != null; error = error.InnerException)
        {
            if (error is SqlException sql)
            {
                return $"SQL {sql.Number}";
            }
        }

        return exception.GetBaseException().GetType().Name;
    }

    internal static Logger CreateLogger(LoggingSettings settings)
    {
        return new LoggerConfiguration()
            .MinimumLevel.Is(settings.MinimumLevel)
            .WriteTo.Console(outputTemplate: OutputTemplate)
            .WriteTo.File(
                path: settings.FilePath,
                outputTemplate: OutputTemplate,
                fileSizeLimitBytes: settings.FileSizeLimitBytes,
                rollingInterval: RollingInterval.Day,
                rollOnFileSizeLimit: true,
                retainedFileCountLimit: settings.RetainedFileCount)
            .CreateLogger();
    }
}
