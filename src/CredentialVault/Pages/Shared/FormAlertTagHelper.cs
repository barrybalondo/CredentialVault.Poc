using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Razor.TagHelpers;

namespace CredentialVault.Pages.Shared;

public sealed class FormAlertTagHelper : TagHelper
{
    [HtmlAttributeNotBound, ViewContext]
    public ViewContext ViewContext { get; set; } = null!;

    public string? Heading { get; set; }

    public string? Message { get; set; }

    public string Tone { get; set; } = "danger";

    public override void Process(TagHelperContext context, TagHelperOutput output)
    {
        var messages = context.AllAttributes.ContainsName("message")
            ? [Message ?? ""]
            : ViewContext.ModelState[string.Empty]?.Errors.Select(error => error.ErrorMessage).Distinct().ToArray();

        if (messages == null || messages.All(string.IsNullOrWhiteSpace))
        {
            output.SuppressOutput();

            return;
        }

        output.TagName = "div";
        output.TagMode = TagMode.StartTagAndEndTag;
        output.Attributes.SetAttribute("class", $"alert alert-{Tone} d-flex gap-2 small text-break");
        output.Attributes.SetAttribute("role", Tone is "danger" or "warning" ? "alert" : "status");

        if (Tone == "danger")
        {
            output.Attributes.SetAttribute("tabindex", "-1");
        }

        var icon = Tone switch
        {
            "info" => "info",
            "success" => "check",
            _ => "alert"
        };
        output.Content.AppendHtml($"""<svg class="ico mt-1" aria-hidden="true"><use href="/icons.svg#{icon}"></use></svg>""");
        var body = new TagBuilder("div");

        if (!string.IsNullOrWhiteSpace(Heading))
        {
            var title = new TagBuilder("strong");
            title.InnerHtml.Append(Heading);
            body.InnerHtml.AppendHtml(title);
        }

        foreach (var message in messages)
        {
            var line = new TagBuilder("div");
            line.InnerHtml.Append(message);
            body.InnerHtml.AppendHtml(line);
        }

        output.Content.AppendHtml(body);
    }
}
