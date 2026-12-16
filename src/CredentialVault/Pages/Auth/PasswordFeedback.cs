using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CredentialVault.Pages.Auth;

internal static class PasswordFeedback
{
    public static void Validate(ModelStateDictionary modelState, string? newPassword, string? confirmPassword)
    {
        if (string.IsNullOrEmpty(newPassword))
        {
            modelState.AddModelError(nameof(newPassword), "Enter a new password.");
        }

        if (string.IsNullOrEmpty(confirmPassword))
        {
            modelState.AddModelError(nameof(confirmPassword), "Confirm your new password.");
        }
        else if (!string.IsNullOrEmpty(newPassword) && newPassword != confirmPassword)
        {
            modelState.AddModelError(nameof(confirmPassword), "Both passwords must match.");
        }
    }

    public static void AddErrors(ModelStateDictionary modelState, IdentityResult result)
    {
        foreach (var error in result.Errors)
        {
            var field = error.Code switch
            {
                nameof(IdentityErrorDescriber.PasswordMismatch) => "currentPassword",
                nameof(IdentityErrorDescriber.PasswordTooShort)
                    or nameof(IdentityErrorDescriber.PasswordRequiresDigit)
                    or nameof(IdentityErrorDescriber.PasswordRequiresUpper)
                    or nameof(IdentityErrorDescriber.PasswordRequiresLower)
                    or nameof(IdentityErrorDescriber.PasswordRequiresNonAlphanumeric)
                    or nameof(IdentityErrorDescriber.PasswordRequiresUniqueChars) => "newPassword",
                _ => ""
            };

            modelState.AddModelError(field, error.Description);
        }
    }
}
