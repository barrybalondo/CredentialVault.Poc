# VaultKeys.ps1

Disposable POC for synthetic credentials only.

Use `New` once per installation. Use `Rewrap` to renew the vault encryption certificate while keeping the same master key. The IIS HTTPS certificate is managed separately.

On the IIS server, open elevated PowerShell 7 or Windows PowerShell 5.1 with .NET Framework 4.8. Run these examples from the private staging folder containing `tools`. Keep the script and data outside the website.

## Choose who gets access

**`-AppPool` is optional and has no default.** In **IIS Manager → Sites → your site → Basic Settings**, find the assigned pool. Under **Application Pools → that pool → Advanced Settings → Identity**, check which account runs it.

- For **ApplicationPoolIdentity**, pass the existing pool name, such as `-AppPool CredentialVault.Poc`. The script uses Windows `icacls.exe` to grant access to `IIS AppPool\CredentialVault.Poc`. It never creates a pool.
- For a **custom service account** or manual permissions, omit `-AppPool`. The script removes inherited permissions on each new folder and gives full control only to the operator, local Administrators and SYSTEM. Grant the app identity access before starting the site.

| Folder | Application permission |
| --- | --- |
| Data root | Read & execute |
| `Protection` or the active `Protection-*` folder | Read & execute |
| `Keys`, `Backup` and `Logs` | Modify |

**Manual setup in File Explorer**

1. Right-click each folder → **Properties → Security → Edit → Add**. Each new folder has its own permissions, so granting access on the root alone is insufficient.
2. For a pool identity, choose the local server under **Locations** and enter `IIS AppPool\CredentialVault.Poc`, replacing the example pool name. For a custom identity, select the actual service account.
3. Select **Check Names → OK**. Allow the permission in the table and apply it to the folder and its contents. The app needs no Full control.

## First installation

Choose a data root that does not exist. Adjust the example root, lifetime and pool name. Run the command in PowerShell so the generated password stays available in your session.

```powershell
$newPassword = .\tools\VaultKeys.ps1 -Action New -Path C:\ProgramData\CredentialVault.Poc -ValidityDays 365 -GeneratePassword -AppPool CredentialVault.Poc
```

Save `$newPassword` securely before closing PowerShell. Copy the printed fields into the deployed `Protection` section, replace the password placeholder privately and point `Logging:FilePath` inside `Logs`. The script never edits configuration, prints a password or changes the clipboard.

## Password arguments

Both actions require **one** of these options.

- `-GeneratePassword` returns a SecureString. Capture it as shown above and store it in your secret store. The variable disappears when the session ends.
- `-Password $newPassword` takes a SecureString from your secret store. When supplying it, run the command without the leading `$newPassword =` assignment.

For a manual deployment, if clipboard use is permitted, disable clipboard history and sync. To copy a generated password privately, run `Set-Clipboard -Value ([Net.NetworkCredential]::new('', $newPassword).Password)`. Save it securely, paste into the protected deployment settings and clear the clipboard. Keep passwords out of command text, logs and source control.

## Renew and roll back

1. Back up the database, both XML directories, active PFX, password and matching wrapped key. **Never use New to renew.**
2. Load the active PFX password into `$currentPassword` as a SecureString from your secret store. For example, with a configured PowerShell SecretManagement vault holding a SecureString, use `$currentPassword = Get-Secret -Name VaultPfxPassword`.
3. Use the actual files from `Protection:Certificate` and `Protection:MasterKey` on every renewal. Replace the example paths and choose an existing output root.

```powershell
$newPassword = .\tools\VaultKeys.ps1 -Action Rewrap -Path C:\ProgramData\CredentialVault.Poc `
    -CurrentPfx 'C:\ProgramData\CredentialVault.Poc\Protection\vault.pfx' `
    -CurrentMasterKey 'C:\ProgramData\CredentialVault.Poc\Protection\masterkey.json' `
    -CurrentPassword $currentPassword -ValidityDays 730 -GeneratePassword -AppPool CredentialVault.Poc
```

4. Save the new password separately from the old one. The script verifies the **same master key** under the replacement certificate in a timestamped `Protection-*` folder. Only that new folder gets permissions. Pass `-AppPool` again or grant Read & execute manually.
5. Stop the site. Update `Certificate`, `MasterKey` and `Password` together under `Protection`. Leave `Directory` and `Backup` unchanged. Restart and open an existing credential.
6. If verification fails after the switch, stop the site, restore those three previous settings together and restart. Retain earlier recovery sets while backups rely on them.

### If the files moved

The two source files can have different names and live on separate drives. The script never guesses which pair is active. This example supplies both SecureString variables and uses manual folder permissions.

```powershell
.\tools\VaultKeys.ps1 -Action Rewrap -Path D:\VaultData -ValidityDays 365 `
    -CurrentPfx 'E:\Migrated Vault\active.pfx' -CurrentMasterKey 'F:\Keys\wrapped.json' `
    -CurrentPassword $currentPassword -Password $newPassword
```

## Parameters

The script runs without prompts. Missing required inputs are listed together before any files are created. The certificate lifetime is required for each run. The master key has no expiry.

| Parameter | Required | Meaning |
| --- | --- | --- |
| `-Action` | Yes | `New` or `Rewrap` |
| `-Path` | Yes | Output root. New creates it. Rewrap creates a timestamped folder inside an existing root. |
| `-ValidityDays` | Yes | Certificate lifetime from 1 to 3650 days. |
| `-Password` | Unless generating | New PFX password as a SecureString. |
| `-GeneratePassword` | Unless supplying a password | Return a generated SecureString. |
| `-CurrentPfx` | Every Rewrap | Path to the active PFX file. |
| `-CurrentMasterKey` | Every Rewrap | Path to the matching wrapped key file. |
| `-CurrentPassword` | Every Rewrap | Current PFX password as a SecureString. |
| `-KeySize` | No | RSA 3072 or 4096 bits. Defaults to 3072. |
| `-AppPool` | No | Existing Windows IIS pool name. No default. |

For help without creating files, run `Get-Help .\tools\VaultKeys.ps1 -Full`.
