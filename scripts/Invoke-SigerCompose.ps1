#Requires -Version 7.2
[CmdletBinding()]
param(
    [ValidateSet('Start', 'Stop', 'Status', 'Initialize')]
    [string]$Action = 'Start',

    [switch]$NoBuild
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$composeFile = Join-Path $repo 'compose.yaml'
$apiProject = Join-Path $repo 'SIGER.API/SIGER.API.csproj'
[xml]$project = Get-Content -LiteralPath $apiProject -Raw
$secretId = [string]$project.Project.PropertyGroup.UserSecretsId
$secretFile = Join-Path ([Environment]::GetFolderPath('ApplicationData')) "Microsoft/UserSecrets/$secretId/secrets.json"
$settings = @{}
if (Test-Path -LiteralPath $secretFile -PathType Leaf) {
    $settings = Get-Content -LiteralPath $secretFile -Raw | ConvertFrom-Json -AsHashtable
}

$database = $settings['ConnectionStrings:SIGERDatabase'] ?? $settings.ConnectionStrings.SIGERDatabase
$supabaseUrl = $settings['Supabase:Url'] ?? $settings.Supabase.Url
$serviceRole = $settings['Supabase:ServiceRoleKey'] ?? $settings.Supabase.ServiceRoleKey
$issuer = $settings['Supabase:JwtIssuer'] ?? $settings.Supabase.JwtIssuer
$audience = $settings['Supabase:JwtAudience'] ?? $settings.Supabase.JwtAudience

if ($Action -eq 'Initialize') {
    if ([string]::IsNullOrWhiteSpace($database)) {
        $database = Read-Host 'Cadena PostgreSQL en formato Npgsql (Host=...;Database=...;Username=...;Password=...)' -MaskInput
    }
    if ([string]::IsNullOrWhiteSpace($supabaseUrl)) { $supabaseUrl = Read-Host 'URL HTTPS del proyecto Supabase' }
    if ([string]::IsNullOrWhiteSpace($serviceRole)) { $serviceRole = Read-Host 'Clave service_role de Supabase' -MaskInput }
}

if ([string]::IsNullOrWhiteSpace($database) -or [string]::IsNullOrWhiteSpace($supabaseUrl) -or
    [string]::IsNullOrWhiteSpace($serviceRole)) {
    throw 'Faltan los User Secrets de SIGER.API. Ejecuta el script con -Action Initialize.'
}

$connection = [Data.Common.DbConnectionStringBuilder]::new()
try { $connection.set_ConnectionString($database) }
catch { throw 'La cadena de PostgreSQL debe usar el formato Npgsql clave=valor.' }
$ca = [string]$connection['Root Certificate']
if ($Action -eq 'Initialize') {
    if (-not (Test-Path -LiteralPath $ca -PathType Leaf)) { $ca = Read-Host 'Ruta del certificado CA descargado de Supabase' }
    if (-not (Test-Path -LiteralPath $ca -PathType Leaf)) { throw 'No se encontró el certificado CA de Supabase.' }
    $ca = (Resolve-Path -LiteralPath $ca).Path
    $connection['Root Certificate'] = $ca
    $connection['SSL Mode'] = 'VerifyFull'
    @{
        'ConnectionStrings:SIGERDatabase' = $connection.get_ConnectionString()
        'Supabase:Url' = $supabaseUrl
        'Supabase:ServiceRoleKey' = $serviceRole
    } | ConvertTo-Json -Compress | & dotnet user-secrets set --project $apiProject
    if ($LASTEXITCODE -ne 0) { throw 'No se pudieron guardar los User Secrets de SIGER.API.' }
    & dotnet dev-certs https --trust --quiet
    if ($LASTEXITCODE -ne 0) { throw 'No se pudo confiar en el certificado HTTPS local.' }
}

if ([string]$connection['SSL Mode'] -ne 'VerifyFull' -or -not (Test-Path -LiteralPath $ca -PathType Leaf)) {
    throw 'Configura SSL Mode=VerifyFull y un Root Certificate válido con -Action Initialize.'
}

$certDir = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'SIGER/certificates'
$certFile = Join-Path $certDir 'docker-localhost.pem'
$keyFile = Join-Path $certDir 'docker-localhost.key'
if ($Action -in 'Start', 'Initialize') {
    $trusted = & dotnet dev-certs https --check-trust-machine-readable
    if ($LASTEXITCODE -ne 0) { throw 'El certificado HTTPS de desarrollo debe ser confiable. Ejecuta -Action Initialize.' }
    $thumbprints = @($trusted | ConvertFrom-Json | Where-Object TrustLevel -eq 'Full' | Select-Object -ExpandProperty Thumbprint)
    if ($thumbprints.Count -eq 0) { throw 'El certificado HTTPS de desarrollo no es confiable.' }
    $certificate = $null
    if ((Test-Path -LiteralPath $certFile -PathType Leaf) -and (Test-Path -LiteralPath $keyFile -PathType Leaf)) {
        try { $certificate = [Security.Cryptography.X509Certificates.X509Certificate2]::CreateFromPemFile($certFile, $keyFile) }
        catch [Security.Cryptography.CryptographicException] { }
    }
    try {
        if (-not $certificate -or $certificate.Thumbprint -notin $thumbprints) {
            New-Item -Path $certDir -ItemType Directory -Force | Out-Null
            & dotnet dev-certs https --export-path $certFile --format PEM --no-password --quiet
            if ($LASTEXITCODE -ne 0) { throw 'No se pudo exportar el certificado HTTPS local.' }
        }
    }
    finally { if ($certificate) { $certificate.Dispose() } }
}

if ($Action -eq 'Initialize') {
    Write-Output 'Configuración local preparada. Ejecuta el script con -Action Start.'
    return
}

$connection['Root Certificate'] = '/run/secrets/supabase-ca.crt'
$runtimeEnvironment = @{
    SIGER_DB_CONNECTION = $connection.get_ConnectionString()
    SIGER_SUPABASE_URL = $supabaseUrl
    SIGER_SUPABASE_SERVICE_ROLE_KEY = $serviceRole
    SIGER_SUPABASE_JWT_ISSUER = $issuer
    SIGER_SUPABASE_JWT_AUDIENCE = $audience
    SIGER_SUPABASE_CA_FILE = (Resolve-Path -LiteralPath $ca).Path
    SIGER_HTTPS_CERT_FILE = $certFile
    SIGER_HTTPS_KEY_FILE = $keyFile
}
$composeArgs = switch ($Action) {
    Start { @('up', $(if ($NoBuild) { '--no-build' } else { '--build' }), '--wait', '--wait-timeout', '90') }
    Stop { @('down') }
    Status { @('ps', '--all') }
}
$start = [Diagnostics.ProcessStartInfo]::new('docker')
$start.WorkingDirectory = $repo
$start.UseShellExecute = $false
foreach ($argument in (@('compose', '--file', $composeFile) + $composeArgs)) {
    $start.ArgumentList.Add($argument)
}
foreach ($variable in $runtimeEnvironment.Keys) {
    if ($null -eq $runtimeEnvironment[$variable]) { $start.Environment.Remove($variable) | Out-Null }
    else { $start.Environment[$variable] = $runtimeEnvironment[$variable] }
}

$process = [Diagnostics.Process]::Start($start)
try {
    $process.WaitForExit()
    if ($process.ExitCode -ne 0) { throw "Docker Compose terminó con código $($process.ExitCode)." }
}
finally { $process.Dispose() }
