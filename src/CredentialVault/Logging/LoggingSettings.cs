using Serilog.Events;

namespace CredentialVault;

internal sealed class LoggingSettings
{
    public LogEventLevel MinimumLevel { get; }

    public string FilePath { get; }

    public int RetainedFileCount { get; }

    public long FileSizeLimitBytes { get; }

    public LoggingSettings(
        string? minimumLevel,
        string? filePath,
        string? retainedFileCount,
        string? fileSizeLimitMB,
        string contentRoot)
    {
        if (!Enum.TryParse<LogEventLevel>(minimumLevel, ignoreCase: true, out var level)
            || !level.ToString().Equals(minimumLevel, StringComparison.OrdinalIgnoreCase)
            || level > LogEventLevel.Error || level < LogEventLevel.Verbose)
        {
            throw new InvalidOperationException("Configure Logging:MinimumLevel between Verbose and Error.");
        }

        if (string.IsNullOrWhiteSpace(filePath) || string.IsNullOrWhiteSpace(Path.GetFileName(filePath)))
        {
            throw new InvalidOperationException("Configure Logging:FilePath with a log file name.");
        }

        string path;

        try
        {
            path = Path.GetFullPath(filePath, contentRoot);
        }
        catch (Exception error) when (error is ArgumentException or NotSupportedException or PathTooLongException)
        {
            throw new InvalidOperationException("Configure Logging:FilePath with a valid file path.");
        }

        var webRoot = Path.Combine(contentRoot, "wwwroot") + Path.DirectorySeparatorChar;

        if (path.StartsWith(webRoot, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Keep Logging:FilePath outside wwwroot.");
        }

        if (!int.TryParse(retainedFileCount, out var count) || count < 1)
        {
            throw new InvalidOperationException("Configure Logging:RetainedFileCount with a positive file count.");
        }

        if (!int.TryParse(fileSizeLimitMB, out var size) || size < 1)
        {
            throw new InvalidOperationException("Configure Logging:FileSizeLimitMB with a positive size.");
        }

        MinimumLevel = level;
        FilePath = path;
        RetainedFileCount = count;
        FileSizeLimitBytes = size * 1024L * 1024;
    }
}
