#Requires -Version 7.2
[CmdletBinding()]
param(
    [string]$OutputDirectory = (Join-Path ([Environment]::GetFolderPath('UserProfile')) 'Downloads'),
    [string]$MakensisPath
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$project = Join-Path $repo 'SIGER.Desktop/SIGER.Desktop.csproj'
$icon = Join-Path $repo 'SIGER.Desktop/Resources/SIGER.ico'
[xml]$metadata = Get-Content -LiteralPath $project -Raw
$version = [string]$metadata.Project.PropertyGroup.Version
if ($version -notmatch '^\d+\.\d+\.\d+$') { throw 'La versión de Desktop debe tener el formato mayor.menor.parche.' }

if (-not $MakensisPath) {
    $compiler = Get-Command makensis.exe -ErrorAction SilentlyContinue
    $MakensisPath = if ($compiler) { $compiler.Source } else { Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'NSIS/makensis.exe' }
}
if (-not (Test-Path -LiteralPath $MakensisPath -PathType Leaf)) {
    throw 'No se encontró makensis.exe. Instala NSIS (winget install --id NSIS.NSIS -e) o especifica -MakensisPath.'
}
$MakensisPath = (Resolve-Path -LiteralPath $MakensisPath).Path

$out = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)
New-Item -ItemType Directory -Path $out -Force | Out-Null
$installer = Join-Path $out "SIGER.Desktop-$version-win-x64-Setup.exe"
$tempRoot = (Resolve-Path -LiteralPath ([IO.Path]::GetTempPath())).Path
$stage = Join-Path $tempRoot "siger-installer-$([Guid]::NewGuid().ToString('N'))"
New-Item -ItemType Directory -Path $stage | Out-Null
$publish = Join-Path $stage 'publish'

try {
    $publishArgs = @('publish', $project, '-c', 'Release', '-r', 'win-x64', '--self-contained', 'true',
        '-o', $publish, '-p:DebugType=None', '-p:DebugSymbols=false')
    & dotnet @publishArgs
    if ($LASTEXITCODE -ne 0) { throw 'Falló la publicación autocontenida de Desktop.' }

    $files = @(Get-ChildItem -LiteralPath $publish -File -Recurse | Sort-Object FullName)
    if ($files.Count -eq 0 -or -not (Test-Path -LiteralPath (Join-Path $publish 'coreclr.dll'))) {
        throw 'La publicación no contiene el runtime autocontenido esperado.'
    }
    if ($files | Where-Object { $_.Name -match '(?i)^(?:\.env(?:\.|$)|secrets\.json$)|\.(?:crt|cer|pem|key|pfx|p12|pdb)$' }) {
        throw 'La publicación contiene un archivo que no debe empaquetarse.'
    }

    # Generate exact install and uninstall entries from the same fresh publish.
    $installLines = [Collections.Generic.List[string]]::new()
    $removeLines = [Collections.Generic.List[string]]::new()
    $subdirs = [Collections.Generic.HashSet[string]]::new()
    $previousDir = $null
    foreach ($file in $files) {
        $relative = [IO.Path]::GetRelativePath($publish, $file.FullName)
        $relativeDir = [IO.Path]::GetDirectoryName($relative)
        if ($relativeDir -ne $previousDir) {
            $suffix = if ($relativeDir) { '\' + $relativeDir.Replace('$', '$$') } else { '' }
            $installLines.Add(('  SetOutPath "$INSTDIR{0}"' -f $suffix))
            $previousDir = $relativeDir
        }
        $installLines.Add(('  File "{0}"' -f $file.FullName.Replace('$', '$$')))
        $removeLines.Add(('  Delete "$INSTDIR\{0}"' -f $relative.Replace('$', '$$')))
        while ($relativeDir) {
            $null = $subdirs.Add($relativeDir)
            $relativeDir = [IO.Path]::GetDirectoryName($relativeDir)
        }
    }
    foreach ($subdir in ($subdirs | Sort-Object { $_.Length } -Descending)) {
        $removeLines.Add(('  RMDir "$INSTDIR\{0}"' -f $subdir.Replace('$', '$$')))
    }
    $manifest = Join-Path $stage 'PublishedFiles.nsh'
    $lines = @('!macro InstallPublishedFiles') + $installLines.ToArray() + @('!macroend', '!macro RemovePublishedFiles') + $removeLines.ToArray() + @('!macroend')
    [IO.File]::WriteAllLines($manifest, $lines, [Text.UTF8Encoding]::new($true))
    $sizeKiB = [Math]::Ceiling(($files | Measure-Object -Property Length -Sum).Sum / 1KB)

    $compiledInstaller = Join-Path $stage ([IO.Path]::GetFileName($installer))
    $nsisArgs = @('/WX', '/V2', '/INPUTCHARSET', 'UTF8', "/DPRODUCT_VERSION=$version", "/DICON_FILE=$icon",
        "/DPUBLISH_MANIFEST=$manifest", "/DESTIMATED_SIZE=$sizeKiB", "/DSETUP_OUTPUT=$compiledInstaller",
        (Join-Path $PSScriptRoot 'SIGER.Desktop.nsi'))
    & $MakensisPath @nsisArgs
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $compiledInstaller -PathType Leaf)) {
        throw 'NSIS no pudo generar el instalador.'
    }
    Copy-Item -LiteralPath $compiledInstaller -Destination $installer -Force
    Get-Item -LiteralPath $installer
    Get-FileHash -LiteralPath $installer -Algorithm SHA256
}
finally {
    $resolved = (Resolve-Path -LiteralPath $stage).Path
    if ($resolved -eq $stage -and (Split-Path -Parent $resolved) -eq $tempRoot) {
        Remove-Item -LiteralPath $resolved -Recurse -Force
    }
}
