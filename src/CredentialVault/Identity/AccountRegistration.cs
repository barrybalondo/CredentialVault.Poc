namespace CredentialVault;

public static class AccountRegistration
{
    public static void AddVaultAccounts(this WebApplicationBuilder builder)
    {
        var services = builder.Services;
        var mail = builder.Configuration.GetSection("Mail");

        services.AddSingleton(new SmtpSettings(host: mail["Host"], port: mail["Port"], from: mail["From"]));
        services.AddSingleton(new AccountMailSettings(mail["BaseUrl"], builder.Environment.ContentRootPath));
        services.AddSingleton<EmailSender>();
        services.AddSingleton<AccountMail>();

        services.AddMemoryCache();
        services.AddSingleton<MailThrottle>();
        services.AddSingleton<SignInChallenges>();
        services.AddSingleton<RememberedEmail>();
        services.AddSingleton<AccountLinks>();
        services.AddScoped<AccountService>();
        services.AddScoped<LoginService>();
    }
}
