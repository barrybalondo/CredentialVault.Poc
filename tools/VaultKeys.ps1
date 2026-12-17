#Requires -Version 5.1
using namespace System.Security.Cryptography
using namespace System.Security.Cryptography.X509Certificates

<#
.SYNOPSIS
Creates a vault key set or rewraps the current 32-byte master key for renewal.
.DESCRIPTION
Path is the installation data directory, outside the source tree and web root.
CurrentPath is the directory containing the active vault.pfx and masterkey.json.
No appsettings file is created or changed. Never pass plaintext passwords.
GeneratePassword returns a SecureString to the caller. Capture it in a variable.
.EXAMPLE
.\VaultKeys.ps1 -Action New -Path D:\VaultData -AppPool CredentialVault
.EXAMPLE
.\VaultKeys.ps1 -Action Rewrap -Path D:\VaultData -CurrentPath D:\VaultData\Protection
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateSet('New','Rewrap')][string]$Action,
    [string]$Path,
    [string]$CurrentPath,
    [string]$AppPool,
    [ValidateSet(3072,4096)][int]$KeySize = 3072,
    [ValidateRange(1,3650)][int]$ValidityDays = 365,
    [SecureString]$CurrentPassword,
    [SecureString]$Password,
    [switch]$GeneratePassword
)

$ErrorActionPreference = 'Stop'
$windowsHost = $PSVersionTable.PSEdition -eq 'Desktop' -or $IsWindows
$defaultFolder = 'CredentialVault.Poc'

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

function Read-VaultMasterKey([string]$Folder, [SecureString]$Passphrase) {
    $pfx = $null
    $privateKey = $null
    try {
        $pfx = [X509Certificate2]::new((Join-Path $Folder 'vault.pfx'), $Passphrase, [X509KeyStorageFlags]::EphemeralKeySet)
        $privateKey = [RSACertificateExtensions]::GetRSAPrivateKey($pfx)
        if (!$privateKey) { throw 'The PFX needs an RSA private key.' }
        try {
            $doc = [IO.File]::ReadAllText((Join-Path $Folder 'masterkey.json')) | ConvertFrom-Json
        } catch {
            throw 'Cannot read masterkey.json. Check the file and JSON format.'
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

if ($AppPool -and !$windowsHost) { throw 'AppPool requires Windows.' }
if ($Password -and $GeneratePassword) { throw 'Choose Password or GeneratePassword.' }
if ($Action -eq 'New' -and ($CurrentPath -or $CurrentPassword)) { throw 'CurrentPath and CurrentPassword require Rewrap.' }
if (!$Path) {
    $suggestion = Join-Path ([Environment]::GetFolderPath('CommonApplicationData')) $defaultFolder
    $Path = Read-Host "Data directory [$suggestion]"
    if (!$Path) { $Path = $suggestion }
}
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
    if (!$CurrentPath) {
        if (Get-ChildItem -LiteralPath $root -Directory -Filter 'Protection-*') {
            throw 'Specify -CurrentPath with the active folder from Protection:Certificate.'
        }
        $CurrentPath = $target
    }
    $CurrentPath = (Get-Item -LiteralPath $CurrentPath).FullName
    foreach ($file in 'vault.pfx','masterkey.json') {
        if (![IO.File]::Exists((Join-Path $CurrentPath $file))) { throw "Missing $file in the selected current directory." }
    }
    $target = Join-Path $root ("Protection-" + [DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss-fff'))
    Write-Host "Reusing the master key from $CurrentPath"
    if (!$CurrentPassword) { $CurrentPassword = Read-Host 'Current PFX password' -AsSecureString }
    if (!$CurrentPassword.Length) { throw 'Current PFX password is required.' }
}

Write-Host "$Action | RSA $KeySize | $ValidityDays days | Output $target"
$copyPassword = $false
if (!$Password -and !$GeneratePassword) {
    $Password = Read-Host 'New PFX password (Enter for a generated password)' -AsSecureString
    if ($Password.Length) {
        $repeat = Read-Host 'Confirm new PFX password' -AsSecureString
        if ([Net.NetworkCredential]::new('', $Password).Password -cne [Net.NetworkCredential]::new('', $repeat).Password) {
            throw 'The passwords did not match.'
        }
    } else {
        $copyPassword = (Read-Host 'Clipboard history may retain passwords. Type COPY to copy once, or cancel with Enter') -ceq 'COPY'
        if (!$copyPassword) { throw 'Cancelled before creating files.' }
    }
}

$key = $null
$verified = $null
$cert = $null
$rsa = $null
$rng = [RandomNumberGenerator]::Create()
try {
    if ($Action -eq 'Rewrap') {
        $key = Read-VaultMasterKey $CurrentPath $CurrentPassword
    } else {
        $key = [byte[]]::new(32)
        $rng.GetBytes($key)
    }
    if ($GeneratePassword -or $copyPassword) {
        $random = [byte[]]::new(32)
        $rng.GetBytes($random)
        $Password = ConvertTo-SecureString ([Convert]::ToBase64String($random)) -AsPlainText -Force
        [Array]::Clear($random, 0, $random.Length)
    }
    if ([string]::IsNullOrWhiteSpace([Net.NetworkCredential]::new('', $Password).Password)) {
        throw 'An empty PFX password cannot be used.'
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
    $verified = Read-VaultMasterKey $target $Password
    if (![Linq.Enumerable]::SequenceEqual($key, $verified)) { throw 'Key verification failed. Do not use the new files.' }
} finally {
    if ($key) { [Array]::Clear($key, 0, $key.Length) }
    if ($verified) { [Array]::Clear($verified, 0, $verified.Length) }
    if ($cert) { $cert.Dispose() }
    if ($rsa) { $rsa.Dispose() }
    $rng.Dispose()
}

if ($copyPassword) {
    Set-Clipboard -Value ([Net.NetworkCredential]::new('', $Password).Password)
    Write-Host 'Save the copied password in your secret store, then clear the clipboard.'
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
