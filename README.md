# Credential Vault POC

Disposable IIS demo for **synthetic credentials only**. Keep the site and test inbox private.

**Upgrading an existing POC?** Keep the current PFX, password, wrapped key and XML directories. Skip database setup and `New`. Move `Mail:BaseUrl` to `Application:BaseUrl`. Merge any private settings you still need into the deployed `appsettings.json` and move the old `appsettings.Production.json` out of the site.

## 1. Publish and prepare IIS

On the build machine with the .NET 10 SDK, run

```powershell
dotnet publish .\src\CredentialVault\CredentialVault.csproj -c Release -o .\publish
```

Install IIS, then the .NET 10 Hosting Bundle. Copy the published files to a private site folder and `tools` to a separate staging folder. Create an IIS pool named `CredentialVault.Poc` with **No Managed Code**, one worker and `ApplicationPoolIdentity`. Grant it read and execute on the site. Bind HTTPS using a certificate trusted by test browsers, matching the site hostname. Leave the site stopped during setup.

## 2. Prepare SQL Server

Create an empty `CredentialVaultPoc` database. In SSMS run the six [001 scripts](database/001_Initialization/Deploy), then the three [002 scripts](database/002_CredentialEnvironments/Deploy) in filename order. In a private copy of `005_InsertInitialUsers.sql`, supply two distinct test admin emails. Assign the application database user to `VaultRuntime`.

## 3. Generate the vault keys once

From the staging folder on the IIS server, run in elevated PowerShell 7 or Windows PowerShell 5.1 with .NET Framework 4.8

```powershell
.\tools\VaultKeys.ps1 -Action New -AppPool CredentialVault.Poc
```

Accept the suggested data directory or specify a fresh folder with `-Path D:\VaultData`. Enter your own PFX password or press Enter and type `COPY` to generate one. Only use COPY with clipboard history and sync off. Save the password securely and clear the clipboard. The script verifies the keys and applies pool permissions. It leaves appsettings alone. This PFX is separate from IIS HTTPS.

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

Back up the database, XML ring, current PFX, password and `masterkey.json`. Use the **active pair's folder** for `-CurrentPath`. Adjust both paths for your installation.

```powershell
.\tools\VaultKeys.ps1 -Action Rewrap -Path C:\ProgramData\CredentialVault.Poc -CurrentPath C:\ProgramData\CredentialVault.Poc\Protection -AppPool CredentialVault.Poc
```

Enter the old and new PFX passwords when prompted. You need the current PFX and its matching wrapped key file. The script unwraps the key in memory and verifies the **same master key** under a new certificate in a separate folder. Stop the site, update only `Protection:Certificate`, `MasterKey` and `Password`, then restart and open an existing test credential. Leave `Directory` and `Backup` unchanged. If verification fails, stop the site and restore the three previous settings together. Never run `New` to renew.
