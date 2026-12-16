using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.TagHelpers;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Razor.TagHelpers;

namespace CredentialVault.Pages.Shared;

[HtmlTargetElement("input", Attributes = "field-error")]
[HtmlTargetElement("select", Attributes = "field-error")]
[HtmlTargetElement("textarea", Attributes = "field-error")]
public sealed class FieldErrorTagHelper : TagHelper
{
    [HtmlAttributeNotBound, ViewContext]
    public ViewContext ViewContext { get; set; } = null!;

    public string FieldError { get; set; } = "";

    public override int Order => 100;

    public override void Process(TagHelperContext context, TagHelperOutput output)
    {
        var errors = ViewContext.ModelState[FieldError]?.Errors;

        if (errors == null || errors.Count == 0)
        {
            return;
        }

        var id = TagBuilder.CreateSanitizedId(FieldError, "_") + "-error";
        var describedBy = output.Attributes["aria-describedby"]?.Value;
        output.AddClass("is-invalid", HtmlEncoder.Default);
        output.Attributes.SetAttribute("aria-invalid", "true");
        output.Attributes.SetAttribute("aria-describedby", describedBy == null ? id : $"{describedBy} {id}");
        output.Attributes.SetAttribute("data-feedback", id);

        var feedback = new TagBuilder("div");
        feedback.Attributes["id"] = id;
        feedback.AddCssClass("invalid-feedback");
        var message = errors[0].ErrorMessage;
        feedback.InnerHtml.Append(string.IsNullOrEmpty(message) ? "Check this value." : message);
        output.PostElement.AppendHtml(feedback);
    }
}
