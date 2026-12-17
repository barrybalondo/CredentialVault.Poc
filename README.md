# Credential Vault POC

Disposable IIS demo for **synthetic credentials only**. Keep the site and test inbox private.

**Upgrading an existing POC?** Keep the current PFX, password, wrapped key and XML directories. Skip initialization and `New`. Apply only new numbered database changes. Move `Mail:BaseUrl` to `Application:BaseUrl`. Merge any private settings you still need into the deployed `appsettings.json` and move the old `appsettings.Production.json` out of the site.

## 1. Publish and prepare IIS

On the build machine with the .NET 10 SDK, run

```powershell
dotnet publish .\src\CredentialVault\CredentialVault.csproj -c Release -o .\publish
```

Install IIS, then the .NET 10 Hosting Bundle. Copy the published files to a private site folder and `tools` to a separate staging folder. Create an IIS pool named `CredentialVault.Poc` with **No Managed Code**, one worker and `ApplicationPoolIdentity`. Grant it read and execute on the site. Bind HTTPS using a certificate trusted by test browsers, matching the site hostname. Leave the site stopped during setup.

## 2. Prepare SQL Server

1. Select an empty `CredentialVaultPoc` database in SSMS. Run the [four installation files in order](database/README.md#first-installation). Supply two test admin addresses in the third file.
2. [Choose the application account](database/README.md#configure-application-access). Use Integrated Security with the IIS identity or a dedicated SQL login. Map its user to `VaultRuntime` and verify access.
3. Copy the matching [connection string](database/README.md#connection-string) into the private settings and use `Database=CredentialVaultPoc`. On later releases apply only new numbered changes.

## 3. Generate the vault keys once

From the staging folder on the IIS server, run in elevated PowerShell 7 or Windows PowerShell 5.1 with .NET Framework 4.8

```powershell
$newPassword = .\tools\VaultKeys.ps1 -Action New -Path C:\ProgramData\CredentialVault.Poc -ValidityDays 365 -GeneratePassword -AppPool CredentialVault.Poc
```

Use a fresh data root. Adjust the path and certificate lifetime directly in the command. Save the returned `$newPassword` SecureString before closing PowerShell. See [how to use the password](tools/README.md#password-arguments). This PFX is separate from IIS HTTPS.

`-AppPool` is optional and has no default. Use your existing pool name or [grant permissions manually](tools/README.md#choose-who-gets-access) on setup and each renewal.

## 4. Edit the deployed appsettings.json and start

| Setting | Value |
| --- | --- |
| `AllowedHosts` | Defaults to `*`. Use an explicit hostname if IIS accepts arbitrary hosts. |
| `Application:BaseUrl` | Exact browser URL including HTTPS and any custom port, e.g. `https://vault.example.test:8443`. |
| `ConnectionStrings:Vault` | Set server, database and identity. Encryption stays on. Prefer a trusted SQL certificate. `TrustServerCertificate=True` skips server verification for an isolated demo. |
| `Mail` | Defaults to local Mailpit on port 1025. The relay must support SMTP without authentication or TLS. |
| `Protection` | Copy the fields printed by the script. Replace the password placeholder privately. |
| `Logging:FilePath` | Use the writable Logs directory, e.g. `C:/ProgramData/CredentialVault.Poc/Logs/vault-.log`. |

Use forward slashes in JSON paths. Leave **Load User Profile** at its default. Start the site. Open an admin invitation in your test inbox (local Mailpit at `http://localhost:8025`), set a password and sign in with the emailed code. If startup fails, check the newest vault log. For invalid JSON, check IIS startup output. Keep private settings and all key files out of Git.

## Renew the vault certificate

Back up the database, XML ring, active PFX, password and wrapped key. Use the two active file paths on every renewal. If the password is in your private deployed settings, adjust the file path below. Otherwise, load `$currentPassword` as a SecureString from your secret store and skip the first two lines. See [renewal and recovery](tools/README.md#renew-and-roll-back).

```powershell
$currentPassword = (Get-Content -Raw -LiteralPath 'C:\Sites\CredentialVault.Poc\appsettings.json' | ConvertFrom-Json).Protection.Password |
    ConvertTo-SecureString -AsPlainText -Force
$newPassword = .\tools\VaultKeys.ps1 -Action Rewrap -Path C:\ProgramData\CredentialVault.Poc `
    -CurrentPfx 'C:\ProgramData\CredentialVault.Poc\Protection\vault.pfx' `
    -CurrentMasterKey 'C:\ProgramData\CredentialVault.Poc\Protection\masterkey.json' `
    -CurrentPassword $currentPassword -ValidityDays 730 -GeneratePassword -AppPool CredentialVault.Poc
```

Save the new password separately. The script verifies the same master key in a new folder. Stop the site, update `Certificate`, `MasterKey` and `Password` together under `Protection`, then restart and open an existing test credential. Leave `Directory` and `Backup` unchanged. If the check fails, restore the previous three settings together. Never run `New` to renew.
