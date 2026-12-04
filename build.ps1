param([string]$OutputName = 'ZipPeel.exe')

$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
$references = 'System.dll', 'System.Core.dll', 'System.Drawing.dll', 'System.Windows.Forms.dll', 'System.IO.Compression.dll' |
    ForEach-Object { '/reference:' + (Join-Path $framework $_) }
$sources = Get-ChildItem -LiteralPath $PSScriptRoot -File -Filter '*.cs' | Select-Object -ExpandProperty FullName
$manifest = '/win32manifest:' + (Join-Path $PSScriptRoot 'ZipPeel.manifest')
$icon = Join-Path $PSScriptRoot 'ZipPeel-Light.ico'
$windowsIcon = '/win32icon:' + $icon
$uiIcon = '/resource:' + $icon + ',ZipPeel.AppIcon.ico'
$output = '/out:' + (Join-Path $PSScriptRoot $OutputName)
& $compiler /nologo /noconfig /codepage:65001 /target:winexe /platform:x64 /optimize+ $manifest $windowsIcon $uiIcon $output @references @sources
if ($LASTEXITCODE -ne 0) { throw "编译失败（退出码 $LASTEXITCODE）" }
