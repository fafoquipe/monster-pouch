#requires -Version 7.2
# Run in pwsh on Windows. No secrets in parameters, output, project or transcript.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateSet('RegisterExisting','InitializeNew')][string]$Mode,
    [string]$KeystorePath,
    [Parameter(Mandatory)][ValidatePattern('^[A-Za-z0-9_.-]+$')][string]$Alias,
    [switch]$GeneratePassword,
    [string]$AndroidPlayer = 'C:\Program Files\Unity\Hub\Editor\6000.3.9f1\Editor\Data\PlaybackEngines\AndroidPlayer'
)
$ErrorActionPreference = 'Stop'
if ($env:OS -ne 'Windows_NT') { throw 'DPAPI signing setup requires Windows.' }
if ($GeneratePassword -and $Mode -ne 'InitializeNew') { throw '-GeneratePassword is available only with InitializeNew. RegisterExisting requires the existing passwords.' }
$signingDirectory = [IO.Path]::GetFullPath((Join-Path $env:LOCALAPPDATA 'MonstersOfEronya\AndroidSigning'))
$configPath = Join-Path $signingDirectory 'upload-key.json'
if (Test-Path -LiteralPath $configPath) { throw 'Signing configuration already exists; it is preserved. Use the existing configuration.' }
if (-not $KeystorePath) {
    if ($Mode -eq 'RegisterExisting') { throw 'Supply the existing keystore path; no replacement key will be generated.' }
    $KeystorePath = Join-Path $signingDirectory 'upload.jks'
}
$KeystorePath = [IO.Path]::GetFullPath($KeystorePath)
$projectDirectory = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..')).TrimEnd('\') + '\'
if ($KeystorePath.StartsWith($projectDirectory,[StringComparison]::OrdinalIgnoreCase)) { throw 'Keep the keystore outside the project/repository.' }
if ($Mode -eq 'InitializeNew' -and (Test-Path -LiteralPath $KeystorePath)) { throw 'Keystore already exists; use RegisterExisting. It will not be overwritten.' }
if ($Mode -eq 'RegisterExisting' -and -not (Test-Path -LiteralPath $KeystorePath -PathType Leaf)) { throw 'Existing keystore not found.' }
$keytoolPath = Join-Path $AndroidPlayer 'OpenJDK\bin\keytool.exe'
if (-not (Test-Path -LiteralPath $keytoolPath -PathType Leaf)) { throw 'Unity keytool not found.' }
if ($Mode -eq 'InitializeNew' -and [IO.Path]::GetDirectoryName($KeystorePath) -ne $signingDirectory) {
    throw 'New keys are created only in the dedicated signing directory. Register an existing key elsewhere.'
}
if ($env:ERONYA_UPLOAD_STOREPASS -or $env:ERONYA_UPLOAD_KEYPASS) { throw 'Transient signing environment names are already in use; refusing to overwrite them.' }
New-Item -ItemType Directory -Force -Path $signingDirectory | Out-Null
$directory = Get-Item -LiteralPath $signingDirectory
if ($directory.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Signing directory must not be a link.' }
$acl = New-Object Security.AccessControl.DirectorySecurity
$acl.SetAccessRuleProtection($true,$false)
$currentSid = [Security.Principal.WindowsIdentity]::GetCurrent().User
foreach ($sid in @($currentSid, [Security.Principal.SecurityIdentifier]::new('S-1-5-18'))) {
    $acl.AddAccessRule([Security.AccessControl.FileSystemAccessRule]::new($sid,'FullControl','ContainerInherit,ObjectInherit','None','Allow'))
}
Set-Acl -LiteralPath $signingDirectory -AclObject $acl

function New-RandomSigningPassword {
    # 256 random bits; base64 is accepted by keytool and avoids shell metacharacters.
    $bytes = [byte[]]::new(32)
    $password = [Security.SecureString]::new()
    try {
        [Security.Cryptography.RandomNumberGenerator]::Fill($bytes)
        foreach ($character in [Convert]::ToBase64String($bytes).ToCharArray()) { $password.AppendChar($character) }
        $password.MakeReadOnly()
        return $password
    } catch { $password.Dispose(); throw }
    finally { [Array]::Clear($bytes,0,$bytes.Length) }
}
function Write-NewPrivateText([string]$Path, [string]$Value) {
    $stream = [IO.File]::Open($Path,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::None)
    try {
        $writer = [IO.StreamWriter]::new($stream,[Text.UTF8Encoding]::new($false))
        try { $writer.Write($Value); $writer.Flush(); $stream.Flush($true) }
        finally { $writer.Dispose() }
    } finally { $stream.Dispose() }
}

$lockStream = $null; $storePassword = $null; $aliasPassword = $null; $transactionDirectory = $null
$lockPath = Join-Path $signingDirectory 'setup.lock'
try {
    # CreateNew is also the cross-process lock. A stale lock requires explicit recovery.
    $lockStream = [IO.File]::Open($lockPath,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::None)
    if (Test-Path -LiteralPath $configPath) { throw 'Signing configuration already exists; it is preserved.' }
    foreach ($file in @('storepass.dpapi','aliaspass.dpapi')) {
        if (Test-Path -LiteralPath (Join-Path $signingDirectory $file)) { throw 'Encrypted credential already exists; preserved. Recover the incomplete setup explicitly.' }
    }
    if (@(Get-ChildItem -LiteralPath $signingDirectory -Directory -Filter 'pending-*').Count -gt 0) {
        throw 'An incomplete setup is preserved in pending-*. Recover it explicitly; no new key will be generated.'
    }
    if ($Mode -eq 'InitializeNew' -and (Test-Path -LiteralPath $KeystorePath)) { throw 'Keystore already exists; it will not be overwritten.' }
    if ($GeneratePassword) {
        $storePassword = New-RandomSigningPassword
        $aliasPassword = New-RandomSigningPassword
    } else {
        $storePassword = Read-Host 'Keystore password (save it in your password manager)' -AsSecureString
        $aliasPassword = Read-Host 'Key alias password (save it in your password manager)' -AsSecureString
    }
    if ($storePassword.Length -lt 6 -or $aliasPassword.Length -lt 6) { throw 'Passwords must have at least six characters.' }
    $transactionDirectory = Join-Path $signingDirectory ('pending-' + [Guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $transactionDirectory | Out-Null
    # Protect and round-trip both credentials BEFORE generating a key. These are preserved
    # on failure so a generated key can never be stranded without its passwords.
    foreach ($entry in @(@('storepass.dpapi',$storePassword),@('aliaspass.dpapi',$aliasPassword))) {
        $protectedPath = Join-Path $transactionDirectory $entry[0]
        Write-NewPrivateText $protectedPath (ConvertFrom-SecureString $entry[1])
        $recovered = ConvertTo-SecureString ([IO.File]::ReadAllText($protectedPath))
        try { if ($recovered.Length -ne $entry[1].Length) { throw 'DPAPI round-trip verification failed.' } }
        finally { $recovered.Dispose() }
    }
    $recovery = @{ mode=$Mode; keystorePath=$KeystorePath; alias=$Alias; stage='credentials-protected'; generatedPassword=[bool]$GeneratePassword }
    Write-NewPrivateText (Join-Path $transactionDirectory 'recovery.json') ($recovery | ConvertTo-Json)
    $env:ERONYA_UPLOAD_STOREPASS = [Net.NetworkCredential]::new('',$storePassword).Password
    $env:ERONYA_UPLOAD_KEYPASS = [Net.NetworkCredential]::new('',$aliasPassword).Password
    $workingKey = $KeystorePath
    if ($Mode -eq 'InitializeNew') {
        # A distinct private path plus non-replacing final move protects existing keys.
        $workingKey = Join-Path $transactionDirectory 'upload.jks'
        $creation = & $keytoolPath -genkeypair -keystore $workingKey -alias $Alias -storetype JKS -keyalg RSA -keysize 3072 -validity 10000 -dname 'CN=Monsters of Eronia' -storepass:env ERONYA_UPLOAD_STOREPASS -keypass:env ERONYA_UPLOAD_KEYPASS 2>&1
        if ($LASTEXITCODE -ne 0) { throw 'Key generation failed; private recovery files are preserved. Do not publish tool output.' }
    }
    $certificate = & $keytoolPath '-J-Duser.language=en' '-J-Duser.country=US' -list -v -keystore $workingKey -alias $Alias -storepass:env ERONYA_UPLOAD_STOREPASS 2>&1
    if ($LASTEXITCODE -ne 0) { throw 'Keystore password/alias verification failed. Private recovery files are preserved.' }
    $certificateText = $certificate -join "`n"
    if ($certificateText -notmatch 'Entry type:\s*PrivateKeyEntry') { throw 'The alias does not contain a private signing key.' }
    if ($certificateText -match '(?i)CN\s*=\s*Android Debug(?:\s*[,;\r\n]|$)') { throw 'Android Debug key cannot be used for Play upload.' }
    $match = [regex]::Match($certificateText, 'SHA256:\s*([A-Fa-f0-9:]+)')
    if (-not $match.Success) { throw 'Public certificate SHA-256 could not be read.' }
    $keyCheck = & $keytoolPath -certreq -keystore $workingKey -alias $Alias -storepass:env ERONYA_UPLOAD_STOREPASS -keypass:env ERONYA_UPLOAD_KEYPASS 2>&1
    if ($LASTEXITCODE -ne 0) { throw 'Private key password verification failed. Private recovery files are preserved.' }
    $config = @{ keystorePath=$KeystorePath; alias=$Alias; certificateSha256=$match.Groups[1].Value.Replace(':','').ToLowerInvariant() }
    Write-NewPrivateText (Join-Path $transactionDirectory 'upload-key.json') ($config | ConvertTo-Json)
    # Every destination move refuses replacement. Config is the last commit marker:
    # Unity cannot consume a configuration before both credentials and key exist.
    if ($Mode -eq 'InitializeNew') { [IO.File]::Move($workingKey,$KeystorePath) }
    foreach ($file in @('storepass.dpapi','aliaspass.dpapi','upload-key.json')) {
        [IO.File]::Move((Join-Path $transactionDirectory $file),(Join-Path $signingDirectory $file))
    }
    # No private material remains in this directory after a successful commit.
    Remove-Item -LiteralPath (Join-Path $transactionDirectory 'recovery.json')
    [IO.Directory]::Delete($transactionDirectory,$false)
    $transactionDirectory = $null
    Write-Output 'Upload signing configured outside the repository. No build or upload was performed.'
    if ($GeneratePassword) { Write-Output 'Generated passwords are protected by this Windows identity (DPAPI). This is not a portable backup.' }
} finally {
    # Only remove environment names after this process acquired the setup lock.
    if ($null -ne $lockStream) {
        Remove-Item Env:\ERONYA_UPLOAD_STOREPASS -ErrorAction SilentlyContinue
        Remove-Item Env:\ERONYA_UPLOAD_KEYPASS -ErrorAction SilentlyContinue
    }
    if ($null -ne $storePassword) { $storePassword.Dispose() }
    if ($null -ne $aliasPassword) { $aliasPassword.Dispose() }
    $creation=$null; $certificate=$null; $certificateText=$null; $keyCheck=$null
    if ($null -ne $lockStream) { $lockStream.Dispose(); Remove-Item -LiteralPath $lockPath -ErrorAction SilentlyContinue }
}
