# Credential Vault POC

Disposable IIS demo for **synthetic credentials only**. Keep the running site and test inbox private. Each installation generates its own keys.

## 1. Publish

Use the .NET 10 SDK on the build machine. From this folder, run

```powershell
dotnet publish .\src\CredentialVault\CredentialVault.csproj -c Release -o .\publish
```

On the Windows server, install IIS followed by the .NET 10 Hosting Bundle. Copy the contents of `publish` to `C:\inetpub\CredentialVault.Poc` and copy `tools` to a separate staging folder.

## 2. Set up SQL Server

Create an empty `CredentialVaultPoc` database. In SSMS, run the six scripts in [001](database/001_Initialization/Deploy) followed by the three in [002](database/002_CredentialEnvironments/Deploy), in filename order. In a private copy of `005_InsertInitialUsers.sql`, replace both admin email nulls with distinct test addresses.

Give the application's SQL user the `VaultRuntime` database role. Use a trusted SQL Server certificate.

## 3. Configure IIS and appsettings

Create a stopped HTTPS site and an application pool named `CredentialVault.Poc` with **No Managed Code**, one worker process and `ApplicationPoolIdentity`. Use a trusted IIS certificate. Limit site folder access to administrators, SYSTEM and the pool identity (read and execute).

Edit the **deployed** `appsettings.json` only.

| Setting | Value |
| --- | --- |
| `AllowedHosts` | IIS hostname without the scheme or port |
| `ConnectionStrings:Vault` | SQL host and database. The sample uses Windows authentication. |
| `Mail:BaseUrl` | Full HTTPS site URL for email links |
| `Mail:Host`, `Mail:Port`, `Mail:From` | Defaults target local Mailpit on port 1025. Use a private SMTP relay without authentication or TLS. |

## 4. Generate keys and start

From the staging folder on the IIS server, run once in elevated PowerShell (Windows PowerShell 5.1 with .NET Framework 4.8 or PowerShell 7).

```powershell
.\tools\Generate-PocKeys.ps1
$root = "$env:ProgramData\CredentialVault.Poc"
$pool = 'IIS AppPool\CredentialVault.Poc'
icacls.exe $root /grant "${pool}:(OI)(CI)RX"
foreach ($name in 'Keys','Backup','Logs') {
    icacls.exe "$root\$name" /grant "${pool}:(OI)(CI)M"
}
Copy-Item "$root\appsettings.Production.json" 'C:\inetpub\CredentialVault.Poc\'
```

The script creates a 180-day PFX and wrapped master key under `Protection`. The private Production override supplies their paths, the PFX password and log location. **Keep these files out of Git.** Reuse them on redeploy. The PFX is separate from the IIS certificate.

Start the site in the default **Production** environment. Open the admin invitation in Mailpit (`http://localhost:8025`) or your test inbox, set a password and sign in with the emailed code.
