using System.Text.Json;

namespace CredentialVault;

public sealed class ReminderHistory(string directory, TimeProvider clock)
{
    internal const string FileName = "certificate-reminders.json";

    private readonly string path = Path.Combine(directory, FileName);

    internal CertificateActivity? ActivityFor(string fingerprint)
    {
        try
        {
            return Read().ActivityFor(fingerprint);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            // Only the monitor writes history and reports failures. Keep certificate details available.
            return null;
        }
    }

    internal void RecordCheck(string fingerprint)
    {
        var state = Read();
        RecordCheck(state, fingerprint);
    }

    internal async Task SendPendingAsync(
        string fingerprint,
        int stage,
        IEnumerable<CertificateRecipient> recipients,
        Func<CertificateRecipient, Task<bool>> send,
        CancellationToken cancellationToken)
    {
        var state = Read();
        var prefix = $"{fingerprint}/{stage}/";
        var succeeded = true;

        foreach (var user in recipients)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var id = prefix + user.Id.ToString("N");

            if (state.Sent.Contains(id))
            {
                continue;
            }

            if (!await send(user))
            {
                succeeded = false;

                continue;
            }

            state.Sent.Add(id);
            state.Certificates[fingerprint] = state.ActivityFor(fingerprint) with { LastReminderSent = clock.GetUtcNow() };
            Save(state);
        }

        if (succeeded)
        {
            RecordCheck(state, fingerprint);
        }
    }

    private void RecordCheck(ReminderState state, string fingerprint)
    {
        state.Certificates[fingerprint] = state.ActivityFor(fingerprint) with { LastSuccessfulCheck = clock.GetUtcNow() };
        Save(state);
    }

    private ReminderState Read()
    {
        try
        {
            using var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            using var document = JsonDocument.Parse(stream);
            var root = document.RootElement;

            // Earlier versions saved only the delivery IDs. Keep them without guessing when mail was sent.
            if (root.ValueKind == JsonValueKind.Array)
            {
                return new ReminderState(root.Deserialize<HashSet<string>>()!, []);
            }

            return root.Deserialize<ReminderState>() is { Sent: not null, Certificates: not null } state
                ? state
                : throw new JsonException();
        }
        catch (FileNotFoundException)
        {
            return new ReminderState([], []);
        }
    }

    private void Save(ReminderState state)
    {
        var temporary = path + "." + Guid.NewGuid().ToString("N");

        try
        {
            using (var stream = File.Open(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, state);
                stream.Flush(flushToDisk: true);
            }

            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }
}
