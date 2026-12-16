using System.Net;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace CredentialVault;

public sealed class SafeResponse(RequestDelegate next, ILogger<SafeResponse> log)
{
    public async Task InvokeAsync(HttpContext context)
    {
        var response = context.Response;

        if (!context.Request.IsHttps)
        {
            response.StatusCode = 400;

            return;
        }

        response.OnStarting(() =>
        {
            response.Headers.CacheControl = "no-store";
            response.Headers["Referrer-Policy"] = "no-referrer";
            response.Headers.XContentTypeOptions = "nosniff";
            response.Headers.ContentSecurityPolicy = "default-src 'self'; style-src 'self' 'unsafe-inline'; "
                + "img-src 'self' data:; frame-ancestors 'none'; base-uri 'none'; form-action 'self'";

            return Task.CompletedTask;
        });

        string? reference = null;

        try
        {
            await next(context);
        }
        catch (Exception exception) when (!response.HasStarted)
        {
            response.Clear();
            response.StatusCode = 500;

            reference = NewReference();
            var page = context.GetEndpoint()?.Metadata.GetMetadata<PageActionDescriptor>()?.ViewEnginePath;

            log.LogError(
                "Reference {Reference} failed on {Page} ({Reason}).",
                reference,
                page ?? "request",
                VaultLogging.FailureReason(exception));
        }

        if (response.HasStarted
            || response.ContentType != null
            || response.StatusCode is not (403 or 404 or 500))
        {
            return;
        }

        if (response.StatusCode == 500 && reference == null)
        {
            reference = NewReference();

            log.LogError("Reference {Reference} returned HTTP 500.", reference);
        }

        var (icon, color, title, message) = response.StatusCode switch
        {
            403 => ("lock", "warning", "You don't have access to this",
                "It belongs to a vault you're not a member of. Ask the team's owner to add you."),
            404 => ("search", "secondary", "We couldn't find that page",
                "It may have been deleted, or the link is wrong."),
            _ => ("alert", "danger", "Something went wrong",
                "Please try again. If it keeps happening, tell your admin and give them this reference:")
        };
        var referenceLabel = response.StatusCode == 500 ? $" <span class=\"font-monospace\">{reference}</span>" : "";
        response.ContentType = "text/html; charset=utf-8";

        await response.WriteAsync($"""
            <!doctype html>
            <html lang="en">
            <head>
                <meta charset="utf-8">
                <meta name="viewport" content="width=device-width, initial-scale=1">
                <title>{WebUtility.HtmlEncode(title)} – Credential Vault</title>
                <link rel="stylesheet" href="/bootstrap.min.css">
                <link rel="stylesheet" href="/site.css">
            </head>
            <body>
                <main class="auth-page d-flex align-items-center justify-content-center min-vh-100 px-3 py-5">
                    <section class="card shadow-sm border-0 w-100">
                        <div class="card-body p-4 text-center">
                            <div class="status-icon bg-{color}-subtle text-{color}-emphasis">
                                <svg class="ico" aria-hidden="true"><use href="/icons.svg#{icon}"></use></svg>
                            </div>
                            <h1 class="h5 mb-2">{WebUtility.HtmlEncode(title)}</h1>
                            <p class="text-body-secondary mb-4">{WebUtility.HtmlEncode(message)}{referenceLabel}</p>
                            <a class="btn btn-primary" href="/">Back to credentials</a>
                        </div>
                    </section>
                </main>
            </body>
            </html>
            """);
    }

    private static string NewReference() => Guid.NewGuid().ToString("N")[..10].ToUpperInvariant();
}
