#Requires -Version 5.1
# For a fresh, disposable Credential Vault installation only.
using namespace System.Security.Cryptography
using namespace System.Security.Cryptography.X509Certificates

[CmdletBinding()]
param(
    [string] $Directory = (Join-Path ([Environment]::GetFolderPath('CommonApplicationData')) 'CredentialVault.Poc')
)

$ErrorActionPreference = 'Stop'
$windowsHost = $PSVersionTable.PSEdition -eq 'Desktop' -or $IsWindows
$root = [IO.Path]::GetFullPath($Directory)
$source = [IO.Path]::GetFullPath((Split-Path $PSScriptRoot -Parent))
$separator = [IO.Path]::DirectorySeparatorChar
if (($root + $separator).StartsWith(($source + $separator), [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Choose a private directory outside the source tree.'
}
if (Test-Path -LiteralPath $root) {
    throw "Refusing to overwrite $root. Reuse the existing files or choose a new directory for a fresh POC."
}

# Restrict access before writing any key material.
$null = New-Item -ItemType Directory -Path $root
if ($windowsHost) {
    $principal = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value
    & icacls.exe $root /inheritance:r /grant:r "*${principal}:(OI)(CI)F" '*S-1-5-18:(OI)(CI)F' '*S-1-5-32-544:(OI)(CI)F' | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'Could not restrict the key directory.' }
} else {
    & chmod 700 -- $root
    if ($LASTEXITCODE -ne 0) { throw 'Could not restrict the key directory.' }
}

foreach ($folder in 'Protection','Keys','Backup','Logs') {
    $null = New-Item -ItemType Directory -Path (Join-Path $root $folder)
}
$protection = Join-Path $root 'Protection'
$pfxPath = Join-Path $protection 'vault.pfx'
$keyPath = Join-Path $protection 'masterkey.json'
$configPath = Join-Path $root 'appsettings.Production.json'
$utf8 = [Text.UTF8Encoding]::new($false)

# RSACng supports OAEP-SHA256 on Windows PowerShell 5.1.
$rsa = if ($windowsHost) { [RSACng]::new(3072) } else { [RSA]::Create(3072) }
$rng = [RandomNumberGenerator]::Create()
$key = [byte[]]::new(32)
$passwordBytes = [byte[]]::new(32)
$cert = $null
try {
    $request = [CertificateRequest]::new('CN=CredentialVault POC Keys', $rsa,
        [HashAlgorithmName]::SHA256, [RSASignaturePadding]::Pkcs1)
    $now = [DateTimeOffset]::UtcNow
    $cert = $request.CreateSelfSigned($now.AddMinutes(-5), $now.AddDays(180))
    $rng.GetBytes($passwordBytes)
    $password = [Convert]::ToBase64String($passwordBytes)
    $rng.GetBytes($key)
    $wrapped = [ordered]@{
        Version = 1
        Algorithm = 'RSA-OAEP-SHA256'
        CertificateThumbprint = $cert.Thumbprint
        WrappedKey = [Convert]::ToBase64String($rsa.Encrypt($key, [RSAEncryptionPadding]::OaepSHA256))
    }
    [IO.File]::WriteAllBytes($pfxPath, $cert.Export([X509ContentType]::Pfx, $password))
    [IO.File]::WriteAllText($keyPath, ($wrapped | ConvertTo-Json), $utf8)

    # ASP.NET Core loads this private override alongside the published appsettings.json.
    $config = [ordered]@{
        Logging = @{ FilePath = Join-Path (Join-Path $root 'Logs') 'vault-.log' }
        Protection = [ordered]@{
            Directory = Join-Path $root 'Keys'
            Backup = Join-Path $root 'Backup'
            Certificate = $pfxPath
            MasterKey = $keyPath
            Password = $password
        }
    }
    [IO.File]::WriteAllText($configPath, ($config | ConvertTo-Json -Depth 4), $utf8)
} finally {
    [Array]::Clear($key, 0, $key.Length)
    [Array]::Clear($passwordBytes, 0, $passwordBytes.Length)
    if ($cert) { $cert.Dispose() }
    $rsa.Dispose()
    $rng.Dispose()
}
Write-Host "Created a 180-day POC certificate and wrapped master key in $protection."
Write-Host "Copy $configPath to the private IIS deployment folder. It contains the PFX password."
