namespace CredentialVault;

public static class AccountRegistration
{
    public static void AddVaultAccounts(this IServiceCollection services, SmtpSettings smtp, AccountMailSettings links)
    {
        services.AddSingleton(smtp);
        services.AddSingleton(links);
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
