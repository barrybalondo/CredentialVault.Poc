using System.Diagnostics;
using System.Security.Cryptography;
using Microsoft.Data.SqlClient;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using Serilog.Extensions.Logging;

namespace CredentialVault;

internal static class VaultLogging
{
    private const string OutputTemplate =
        "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {SourceContext}{SourceSeparator}{Message:lj}{NewLine}";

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

        // Keep startup and shutdown messages without logging requests or SQL parameters.
        builder.Logging.AddFilter<SerilogLoggerProvider>((category, level) => category == "CredentialVault"
            || category == "Microsoft.Hosting.Lifetime"
            || category?.StartsWith("CredentialVault.", StringComparison.Ordinal) == true);
        builder.Logging.AddProvider(new SerilogLoggerProvider(logger));

        return logger;
    }

    public static string FailureReason(Exception exception)
    {
        // Report only operator messages that we control. Provider messages can contain secrets.
        if (exception is SettingsException)
        {
            return exception.Message;
        }

        var detail = exception is ProtectionException ? exception.Message : null;
        var cause = exception.GetBaseException();
        for (var error = exception; error != null; error = error.InnerException)
        {
            if (error is SqlException sql)
            {
                cause = sql;
                detail = $"SQL {sql.Number}. " + SqlHint(sql.Number);
                break;
            }
        }

        detail ??= cause switch
        {
            UnauthorizedAccessException => "Access denied. Check permissions for the application identity.",
            FileNotFoundException or DirectoryNotFoundException => "A required file or directory is missing.",
            CryptographicException => "Check the certificate, wrapped key and XML key ring belong together.",
            _ => null
        };

        var reason = cause.GetType().Name + (detail == null ? "" : ": " + detail);
        // Limit the trace to application methods without arguments, source paths or exception text.
        var frames = new StackTrace(exception, false).ToString()
            .Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries)
            .Where(line => line.StartsWith("   at CredentialVault.", StringComparison.Ordinal)
                || line.StartsWith("   at Program.", StringComparison.Ordinal))
            .Select(line => line.Split('(')[0] + "()")
            .Distinct()
            .Take(4);
        return string.Join(Environment.NewLine, frames.Prepend(reason));
    }

    internal static string SqlHint(int number) => number switch
    {
        18456 => "Login failed. Check the SQL login or the application pool identity.",
        4060 => "Cannot open the database. Check its name and the login's access.",
        229 => "Permission denied. Check the VaultRuntime role.",
        208 => "Missing database object. Check the database and deployment scripts.",
        -2 => "SQL operation timed out. Check connectivity and server availability.",
        -2146893019 or -2146762487 => "SQL certificate chain is untrusted. Check the issuing CA.",
        -2146893022 => "SQL certificate name mismatch. Check the server hostname.",
        _ => "Check SQL connectivity, database access and the server log."
    };

    internal static Logger CreateLogger(LoggingSettings settings)
    {
        return new LoggerConfiguration()
            .MinimumLevel.Is(settings.MinimumLevel)
            .Enrich.When(
                entry => entry.Properties.TryGetValue(Constants.SourceContextPropertyName, out var source)
                    && source is ScalarValue { Value: string { Length: > 0 } },
                enrich => enrich.WithProperty("SourceSeparator", " "))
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
