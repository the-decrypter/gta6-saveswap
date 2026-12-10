param(
    [string]$Output = (Join-Path $PSScriptRoot 'dist'),
    [string]$Cache = (Join-Path $PSScriptRoot '.build-cache'),
    [string]$InstallerCompiler = 'ISCC.exe',
    [switch]$PreviewBuild
)
$ErrorActionPreference = 'Stop'
$Output = [IO.Path]::GetFullPath($Output)
$Cache = [IO.Path]::GetFullPath($Cache)
$src = Join-Path $PSScriptRoot 'src'
$package = Join-Path $Output 'LARP Control'
$engine = Join-Path $package 'engine'
$python = Join-Path $engine 'python'

function Require-NativeSuccess([string]$Step) {
    if ($LASTEXITCODE -ne 0) { throw "$Step failed (exit $LASTEXITCODE)." }
}

function Get-Checkout([string]$Name, [string]$Url, [string]$Commit) {
    $directory = Join-Path $Cache $Name
    if (!(Test-Path -LiteralPath $directory)) {
        & git clone --no-checkout $Url $directory
        Require-NativeSuccess "Clone $Name"
        & git -C $directory checkout --detach $Commit
        Require-NativeSuccess "Check out $Name"
    }
    $actual = & git -C $directory rev-parse HEAD
    Require-NativeSuccess "Verify $Name"
    if ($actual -ne $Commit) { throw "$Name cache is at an unexpected commit." }
    $modified = & git -C $directory status --porcelain --untracked-files=no
    Require-NativeSuccess "Inspect $Name"
    if ($modified) { throw "$Name cache contains modified tracked files." }
    return $directory
}

if (Test-Path -LiteralPath $package) { throw "Choose a new build directory or move the previous package first: $package" }
New-Item -ItemType Directory -Force -Path $Cache, $package, $engine, $python | Out-Null
$lab = Get-Checkout 'upstream-savelab' 'https://github.com/htsecurity/GTA-VI-Save-Lab.git' 'a9d7d5ad35401927ce447ed1e5918c2d481f038a'
$garage = Get-Checkout 'upstream-garage' 'https://github.com/NotHGM/save-garage.git' 'd4b6a4a9bf95450121252d25412ba4b655c681c4'
$labTarget = Join-Path $engine 'save-lab'
$formatTarget = Join-Path $engine 'xbox-format'
New-Item -ItemType Directory -Path $labTarget, $formatTarget | Out-Null
foreach ($name in 'savelab','vendor','engine_loader.py','lab_messages.py','engine-sha256.json','LICENSE') {
    Copy-Item -LiteralPath (Join-Path $lab $name) -Destination $labTarget -Recurse
}
foreach ($name in 'xboxsave.py','platforms.py') {
    Copy-Item -LiteralPath (Join-Path $garage "engine\$name") -Destination $formatTarget
}
foreach ($name in 'LICENSE','NOTICE','CREDITS.md') {
    Copy-Item -LiteralPath (Join-Path $garage $name) -Destination $formatTarget
}
Copy-Item -LiteralPath (Join-Path $src 'local_codec.py') -Destination $engine
Copy-Item -LiteralPath (Join-Path $src 'editor_bridge.py') -Destination $engine
$pythonZip = Join-Path $Cache 'python-embed.zip'
if (!(Test-Path -LiteralPath $pythonZip)) {
    Invoke-WebRequest 'https://www.python.org/ftp/python/3.13.11/python-3.13.11-embed-amd64.zip' -OutFile $pythonZip
}
if ((Get-FileHash -LiteralPath $pythonZip -Algorithm SHA256).Hash -ne '1EC066FB61BA5E8C73E29E048CD07C26850F74585E3A116005135B31B8004890') {
    throw 'The Python archive did not match the expected SHA-256.'
}
Expand-Archive -LiteralPath $pythonZip -DestinationPath $python
& py -3.13 -m pip install --only-binary=:all: --no-compile --target $python cryptography==51.0.1 cffi==2.1.1 pycparser==3.12
Require-NativeSuccess 'Install Python runtime dependencies'

$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$references = 'WPF\WindowsBase.dll','WPF\PresentationCore.dll','WPF\PresentationFramework.dll','System.Xaml.dll',
    'System.Windows.Forms.dll','System.IO.Compression.dll','System.IO.Compression.FileSystem.dll','System.Drawing.dll',
    'System.Management.dll','System.Web.Extensions.dll','WPF\UIAutomationProvider.dll','WPF\UIAutomationTypes.dll' | ForEach-Object { '/reference:' + (Join-Path $framework $_) }
$icon = Join-Path $Output 'LARP-Control.ico'
& (Join-Path $src 'icon.ps1') -Output $icon
$compilerOptions = @('/nologo', '/target:winexe', '/platform:x64', '/optimize+',
    "/win32manifest:$src\Studio.manifest", "/win32icon:$icon", "/out:$package\LARP Control.exe", "/resource:$src\Studio.xaml,Studio.xaml", "/resource:$src\catalog.txt,catalog.txt", "/resource:$PSScriptRoot\assets\logo.png,logo.png")
if ($PreviewBuild) { $compilerOptions += '/define:STUDIO_VERIFY' }
$sources = Get-ChildItem -LiteralPath $src -Filter '*.cs' | ForEach-Object FullName
& (Join-Path $framework 'csc.exe') @compilerOptions @references @sources
Require-NativeSuccess 'Compile LARP Control'

$sparkleZip = Join-Path $Cache 'WinSparkle-0.9.4.zip'
if (!(Test-Path -LiteralPath $sparkleZip)) {
    Invoke-WebRequest 'https://github.com/vslavik/winsparkle/releases/download/v0.9.4/WinSparkle-0.9.4.zip' -OutFile $sparkleZip
}
if ((Get-FileHash $sparkleZip).Hash -ne '6037DF37FC263BD1650A1C4949681A9D40FFE991D01F35892A406CB5D103C976') { throw 'WinSparkle checksum mismatch.' }
$sparkleDir = Join-Path $Output 'updater-build'
Expand-Archive -LiteralPath $sparkleZip -DestinationPath $sparkleDir
$sparkle = Join-Path $sparkleDir 'WinSparkle-0.9.4'
Copy-Item -LiteralPath (Join-Path $sparkle 'x64/Release/WinSparkle.dll') -Destination $package
foreach ($notice in 'COPYING','COPYING.expat','AUTHORS') {
    Copy-Item -LiteralPath (Join-Path $sparkle $notice) -Destination (Join-Path $package ("WinSparkle-" + $notice))
}

$sourceCopy = Join-Path $package 'source'
New-Item -ItemType Directory -Path $sourceCopy | Out-Null
Copy-Item -LiteralPath $src, (Join-Path $PSScriptRoot 'assets') -Destination $sourceCopy -Recurse
foreach ($name in 'build.ps1','installer.iss','README.md','LICENSE') {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot $name) -Destination $sourceCopy
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot $name) -Destination $package
}
Write-Output (Join-Path $package 'LARP Control.exe')

& $InstallerCompiler "/DBuildRoot=$Output" "/O$Output" (Join-Path $PSScriptRoot "installer.iss")
Require-NativeSuccess "Build Windows installer"


