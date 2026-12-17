<#
.SYNOPSIS
Creates vault keys or renews the vault encryption certificate.
.DESCRIPTION
Run noninteractively from a private staging folder outside the website. On
Windows use elevated PowerShell 7 or Windows PowerShell 5.1 with .NET Framework 4.8.
Specify Action, Path, ValidityDays and either Password or GeneratePassword.
Renewal also requires CurrentPfx, CurrentMasterKey and CurrentPassword.
The script verifies the new files and prints fields to copy into Protection.
It leaves appsettings, the clipboard and the IIS HTTPS certificate unchanged.
.PARAMETER Action
Required. Use New only for a fresh installation. Use Rewrap to preserve the
existing master key when renewing the certificate.
.PARAMETER Path
Required output root outside the website and repository. New creates a fresh
root. Rewrap stages a timestamped Protection-* folder under an existing root.
.PARAMETER AppPool
Optional. No default. Supply an existing local IIS pool name from IIS Manager
when the pool uses ApplicationPoolIdentity. Windows icacls grants the pool
Read & execute on the root and Protection, and Modify on Keys, Backup and Logs.
Rewrap grants Read & execute only on the new Protection-* folder.
If omitted, only the operator, Administrators and SYSTEM get Windows access
on newly created folders. Grant the app identity access manually, including
after each renewal. For a custom service account, omit this option and grant
that account the same permissions. See tools/README.md for File Explorer steps.
.PARAMETER CurrentPfx
Required for every Rewrap. Path to the active PFX file (Protection:Certificate).
.PARAMETER CurrentMasterKey
Required for every Rewrap. Path to the matching wrapped key file
(Protection:MasterKey). It may be in a different directory from the PFX.
.PARAMETER KeySize
RSA key length in bits. Choose 3072 (default) or 4096.
.PARAMETER ValidityDays
Required for both actions. Certificate lifetime in days, from 1 to 3650.
This setting does not expire the master key.
.PARAMETER CurrentPassword
Required for every Rewrap. Active PFX password as a SecureString.
.PARAMETER Password
New PFX password as a SecureString. Required unless GeneratePassword is set.
Use a variable from a secure source. Never pass a plaintext password.
.PARAMETER GeneratePassword
Generate and return the new password as a SecureString. Capture it in a
variable and store it securely before ending the session. Omit Password.
.EXAMPLE
$newPassword = .\tools\VaultKeys.ps1 -Action New -Path D:\VaultData -ValidityDays 365 -GeneratePassword -AppPool CredentialVault.Poc
Create a fresh installation and grant the existing IIS pool access.
.EXAMPLE
.\tools\VaultKeys.ps1 -Action New -Path D:\VaultData -ValidityDays 365 -Password $newPassword
Use an existing SecureString and assign app permissions manually afterward.
.EXAMPLE
$newPassword = .\tools\VaultKeys.ps1 -Action Rewrap -Path D:\VaultData -ValidityDays 730 -CurrentPfx E:\Certs\active.pfx -CurrentMasterKey F:\Keys\wrapped.json -CurrentPassword $currentPassword -GeneratePassword -AppPool CredentialVault.Poc
Use the current PFX password from your secret store. After verification, switch
Certificate, MasterKey and Password together. Keep the original XML directories.
#>
#Requires -Version 5.1
using namespace System.Security.Cryptography
using namespace System.Security.Cryptography.X509Certificates

[CmdletBinding(PositionalBinding = $false)]
param(
    [ValidateSet('New','Rewrap')][string]$Action,
    [string]$Path,
    [string]$CurrentPfx,
    [string]$CurrentMasterKey,
    [string]$AppPool,
    [ValidateSet(3072,4096)][int]$KeySize = 3072,
    [ValidateRange(1,3650)][int]$ValidityDays,
    [SecureString]$CurrentPassword,
    [SecureString]$Password,
    [switch]$GeneratePassword
)

$ErrorActionPreference = 'Stop'
$windowsHost = $PSVersionTable.PSEdition -eq 'Desktop' -or $IsWindows

function Set-VaultPermissions([string]$Folder, [string]$Rights) {
    $owner = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value
    $grants = @("*${owner}:(OI)(CI)F", '*S-1-5-18:(OI)(CI)F', '*S-1-5-32-544:(OI)(CI)F')
    if ($AppPool) { $grants += "IIS AppPool\${AppPool}:(OI)(CI)$Rights" }
    & icacls.exe $Folder /inheritance:r /grant:r @grants | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'Cannot secure the directory. Verify the IIS pool name and permissions.' }
}

function New-VaultDirectory([string]$Folder, [string]$Rights = 'RX') {
    # Never change the permissions or contents of an existing directory.
    $null = New-Item -Path $Folder -ItemType Directory -ErrorAction Stop
    if ($windowsHost) {
        Set-VaultPermissions $Folder $Rights
    } else {
        & chmod 700 -- $Folder
        if ($LASTEXITCODE -ne 0) { throw 'Cannot restrict the output directory.' }
    }
}

function Read-VaultMasterKey([string]$CertificateFile, [string]$KeyFile, [SecureString]$Passphrase) {
    $pfx = $null
    $privateKey = $null
    try {
        $pfx = [X509Certificate2]::new($CertificateFile, $Passphrase, [X509KeyStorageFlags]::EphemeralKeySet)
        $privateKey = [RSACertificateExtensions]::GetRSAPrivateKey($pfx)
        if (!$privateKey) { throw 'The PFX needs an RSA private key.' }
        try {
            $doc = [IO.File]::ReadAllText($KeyFile) | ConvertFrom-Json
        } catch {
            throw 'Cannot read the wrapped master key. Check the file and JSON format.'
        }
        if ($doc.Version -ne 1 -or $doc.Algorithm -cne 'RSA-OAEP-SHA256' -or $doc.CertificateThumbprint -ne $pfx.Thumbprint) {
            throw 'The master key format or certificate thumbprint does not match.'
        }
        $raw = $privateKey.Decrypt([Convert]::FromBase64String($doc.WrappedKey), [RSAEncryptionPadding]::OaepSHA256)
        if ($raw.Length -ne 32) {
            [Array]::Clear($raw, 0, $raw.Length)
            throw 'Expected a 32-byte master key.'
        }
        return ,$raw
    } finally {
        if ($privateKey) { $privateKey.Dispose() }
        if ($pfx) { $pfx.Dispose() }
    }
}

# Mandatory parameters would make PowerShell prompt. Report missing inputs together.
$missing = @(
    if (!$Action) { '-Action' }
    if ([string]::IsNullOrWhiteSpace($Path)) { '-Path' }
    if (!$PSBoundParameters.ContainsKey('ValidityDays')) { '-ValidityDays' }
    if (!$Password -and !$GeneratePassword) { '-Password or -GeneratePassword' }
    if ($Action -eq 'Rewrap') {
        if ([string]::IsNullOrWhiteSpace($CurrentPfx)) { '-CurrentPfx' }
        if ([string]::IsNullOrWhiteSpace($CurrentMasterKey)) { '-CurrentMasterKey' }
        if (!$CurrentPassword -or !$CurrentPassword.Length) { '-CurrentPassword' }
    }
)
if ($missing.Count) { throw "Missing required arguments: $($missing -join ', ')." }
if ($PSBoundParameters.ContainsKey('Password') -and $GeneratePassword) {
    throw 'Choose either -Password or -GeneratePassword.'
}
if ($Password -and [string]::IsNullOrWhiteSpace([Net.NetworkCredential]::new('', $Password).Password)) {
    throw 'An empty PFX password cannot be used.'
}
if ($Action -eq 'New' -and ($PSBoundParameters.ContainsKey('CurrentPfx') -or
    $PSBoundParameters.ContainsKey('CurrentMasterKey') -or $PSBoundParameters.ContainsKey('CurrentPassword'))) {
    throw 'Only Rewrap accepts -CurrentPfx, -CurrentMasterKey and -CurrentPassword.'
}
if ($AppPool -and !$windowsHost) { throw 'AppPool requires Windows.' }

$root = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Path)
$source = (Split-Path $PSScriptRoot -Parent) + [IO.Path]::DirectorySeparatorChar
if ((Test-Path -LiteralPath (Join-Path $source 'src')) -and
    ($root + [IO.Path]::DirectorySeparatorChar).StartsWith($source, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Choose a private data directory outside the repository and web root.'
}

$target = Join-Path $root 'Protection'
if ($Action -eq 'New') {
    if (Test-Path -LiteralPath $root) { throw 'New requires a fresh directory. For renewal use Rewrap.' }
} else {
    if (!(Test-Path -LiteralPath $root -PathType Container)) { throw 'Select the existing data directory with -Path.' }
    if (!(Test-Path -LiteralPath $CurrentPfx -PathType Leaf)) { throw 'Cannot find the file specified by -CurrentPfx.' }
    if (!(Test-Path -LiteralPath $CurrentMasterKey -PathType Leaf)) { throw 'Cannot find the file specified by -CurrentMasterKey.' }
    $CurrentPfx = (Get-Item -LiteralPath $CurrentPfx).FullName
    $CurrentMasterKey = (Get-Item -LiteralPath $CurrentMasterKey).FullName
    $target = Join-Path $root ("Protection-" + [DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss-fff'))
}

Write-Host "$Action | RSA $KeySize | $ValidityDays days | Output $target"
$key = $null
$verified = $null
$cert = $null
$rsa = $null
$rng = [RandomNumberGenerator]::Create()
try {
    if ($Action -eq 'Rewrap') {
        $key = Read-VaultMasterKey $CurrentPfx $CurrentMasterKey $CurrentPassword
    } else {
        $key = [byte[]]::new(32)
        $rng.GetBytes($key)
    }
    if ($GeneratePassword) {
        $random = [byte[]]::new(32)
        $rng.GetBytes($random)
        $Password = ConvertTo-SecureString ([Convert]::ToBase64String($random)) -AsPlainText -Force
        [Array]::Clear($random, 0, $random.Length)
    }

    $rsa = if ($windowsHost) { [RSACng]::new($KeySize) } else { [RSA]::Create($KeySize) }
    $request = [CertificateRequest]::new('CN=CredentialVault Keys', $rsa,
        [HashAlgorithmName]::SHA256, [RSASignaturePadding]::Pkcs1)
    $now = [DateTimeOffset]::UtcNow
    $cert = $request.CreateSelfSigned($now.AddMinutes(-5), $now.AddDays($ValidityDays))
    $wrapped = [ordered]@{
        Version = 1
        Algorithm = 'RSA-OAEP-SHA256'
        CertificateThumbprint = $cert.Thumbprint
        WrappedKey = [Convert]::ToBase64String($rsa.Encrypt($key, [RSAEncryptionPadding]::OaepSHA256))
    }

    if ($Action -eq 'New') {
        New-VaultDirectory $root
        foreach ($folder in 'Keys','Backup','Logs') { New-VaultDirectory (Join-Path $root $folder) 'M' }
    }
    New-VaultDirectory $target
    $pfxPath = Join-Path $target 'vault.pfx'
    $keyPath = Join-Path $target 'masterkey.json'
    [IO.File]::WriteAllBytes($pfxPath, $cert.Export([X509ContentType]::Pfx, $Password))
    [IO.File]::WriteAllText($keyPath, ($wrapped | ConvertTo-Json), [Text.UTF8Encoding]::new($false))
    $verified = Read-VaultMasterKey $pfxPath $keyPath $Password
    if (![Linq.Enumerable]::SequenceEqual($key, $verified)) { throw 'Key verification failed. Do not use the new files.' }
} finally {
    if ($key) { [Array]::Clear($key, 0, $key.Length) }
    if ($verified) { [Array]::Clear($verified, 0, $verified.Length) }
    if ($cert) { $cert.Dispose() }
    if ($rsa) { $rsa.Dispose() }
    $rng.Dispose()
}

$settings = [ordered]@{}
if ($Action -eq 'New') {
    $settings.Directory = (Join-Path $root 'Keys').Replace('\','/')
    $settings.Backup = (Join-Path $root 'Backup').Replace('\','/')
}
$settings.Certificate = $pfxPath.Replace('\','/')
$settings.MasterKey = $keyPath.Replace('\','/')
$settings.Password = '<supply securely>'
Write-Host 'Verified. Update only these fields inside Protection. Keep the existing XML key directories on renewal.'
Write-Host ($settings | ConvertTo-Json)
if ($GeneratePassword) { return $Password }
