[CmdletBinding()]
param(
    [ValidatePattern('^\d+\.\d+\.\d+$')]
    [string] $Version = '0.2.1',
    [string] $IsccPath
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

$repo = Split-Path $PSScriptRoot -Parent
$buildDirectory = Join-Path $PSScriptRoot '.build'
$outputDirectory = Join-Path $repo 'dist'
$offlineInstaller = Join-Path $buildDirectory 'MicrosoftEdgeWebView2RuntimeInstallerX64.exe'
$appProject = Join-Path $repo 'alternativas\blazor-hybrid\Grabadora.BlazorHybrid.csproj'
$setupScript = Join-Path $PSScriptRoot 'GrabadoraWindows.iss'

if (!$IsccPath) {
    $compiler = Get-Command ISCC.exe -ErrorAction SilentlyContinue
    if ($compiler) {
        $IsccPath = $compiler.Source
    } else {
        $locations = @(
            (Join-Path $env:LOCALAPPDATA 'Programs\Inno Setup*\ISCC.exe')
            (Join-Path $env:ProgramFiles 'Inno Setup*\ISCC.exe')
            (Join-Path ${env:ProgramFiles(x86)} 'Inno Setup*\ISCC.exe')
        )
        $IsccPath = Get-ChildItem -Path $locations -File -ErrorAction SilentlyContinue |
            Sort-Object DirectoryName -Descending | Select-Object -First 1 -ExpandProperty FullName
    }
}
if (!$IsccPath -or !(Test-Path -LiteralPath $IsccPath -PathType Leaf)) {
    throw 'Instala Inno Setup o indica la ruta del compilador con -IsccPath.'
}

New-Item -Path $buildDirectory, $outputDirectory -ItemType Directory -Force | Out-Null
$publishDirectory = Join-Path $buildDirectory ('publish-' + [guid]::NewGuid().ToString('N'))

function Test-WebView2Installer([string] $Path) {
    if (!(Test-Path -LiteralPath $Path -PathType Leaf) -or (Get-Item -LiteralPath $Path).Length -lt 50MB) {
        return $false
    }

    $signature = Get-AuthenticodeSignature -LiteralPath $Path
    return $signature.Status -eq 'Valid' -and $signature.SignerCertificate.Subject -match 'CN=Microsoft Corporation(?:,|$)'
}

try {
    if (!(Test-WebView2Installer $offlineInstaller)) {
        $downloadPath = Join-Path $buildDirectory ("webview2-download-" + [guid]::NewGuid() + ".exe")
        try {
            Write-Host 'Descargando el instalador completo x64 de Microsoft Edge WebView2...'
            Invoke-WebRequest -UseBasicParsing -Uri 'https://go.microsoft.com/fwlink/?linkid=2124701' -OutFile $downloadPath
            if (!(Test-WebView2Installer $downloadPath)) {
                throw 'El instalador offline de WebView2 está incompleto o su firma de Microsoft no es válida.'
            }
            Move-Item -LiteralPath $downloadPath -Destination $offlineInstaller -Force
        } finally {
            if (Test-Path -LiteralPath $downloadPath) { Remove-Item -LiteralPath $downloadPath -Force }
        }
    }

    & dotnet publish $appProject -c Release -r win-x64 --self-contained true -p:Version=$Version -o $publishDirectory
    if ($LASTEXITCODE -ne 0) { throw 'Falló la publicación de la aplicación.' }

    & $IsccPath "/DAppVersion=$Version" "/DPublishDirectory=$publishDirectory" "/DWebView2Installer=$offlineInstaller" "/DInstallerOutput=$outputDirectory" $setupScript
    if ($LASTEXITCODE -ne 0) { throw 'Falló la generación del instalador con Inno Setup.' }

    $installer = Join-Path $outputDirectory "GrabadoraWindows-Setup-$Version-x64.exe"
    $releaseInstaller = Join-Path $outputDirectory 'GrabadoraWindows-Setup-x64.exe'
    Copy-Item -LiteralPath $installer -Destination $releaseInstaller -Force
    Get-Item -LiteralPath $installer
    Get-FileHash -LiteralPath $installer -Algorithm SHA256
} finally {
    if (Test-Path -LiteralPath $publishDirectory -PathType Container) {
        $resolvedBuild = (Resolve-Path -LiteralPath $buildDirectory).ProviderPath
        $resolvedPublish = (Resolve-Path -LiteralPath $publishDirectory).ProviderPath
        if ((Split-Path $resolvedPublish -Parent) -eq $resolvedBuild -and
            (Split-Path $resolvedPublish -Leaf) -match '^publish-[a-f0-9]{32}$') {
            Remove-Item -LiteralPath $resolvedPublish -Recurse -Force
        }
    }
}
