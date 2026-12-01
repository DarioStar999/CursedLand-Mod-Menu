$ErrorActionPreference = 'Stop'
$gameDirectory = Split-Path -Parent $PSScriptRoot
$managedDirectory = Join-Path $gameDirectory 'Cursedland_Data\Managed'
$loader = Join-Path $gameDirectory 'BepInEx\core\BepInEx.dll'
if (-not (Test-Path -LiteralPath $loader -PathType Leaf)) {
    throw 'Estrai BepInEx 5 per Windows x64 nella cartella di Cursedland prima di compilare.'
}

$sdk = dotnet --list-sdks | Select-Object -Last 1
if ($sdk -notmatch '^(\S+) \[(.+)\]$') {
    throw 'Serve un SDK .NET per compilare il plugin.'
}
$compiler = Join-Path $Matches[2] "$($Matches[1])\Roslyn\bincore\csc.dll"
$references = @(
    'mscorlib.dll'
    'netstandard.dll'
    'System.dll'
    'System.Core.dll'
    'UnityEngine.dll'
    'UnityEngine.CoreModule.dll'
    'UnityEngine.IMGUIModule.dll'
    'UnityEngine.TextRenderingModule.dll'
    'UnityEngine.InputLegacyModule.dll'
    'UnityEngine.Physics2DModule.dll'
    'UnityEngine.AnimationModule.dll'
    'Assembly-CSharp.dll'
    'Facepunch.Steamworks.Win64.dll'
) | ForEach-Object { "/reference:$(Join-Path $managedDirectory $_)" }
$harmony = Join-Path (Split-Path -Parent $loader) '0Harmony.dll'

$pluginDirectory = Join-Path $gameDirectory 'BepInEx\plugins'
New-Item -ItemType Directory -Force -Path $pluginDirectory | Out-Null
$plugin = Join-Path $pluginDirectory 'CursedlandModMenu.dll'
$buildDirectory = Join-Path $PSScriptRoot 'build'
New-Item -ItemType Directory -Force -Path $buildDirectory | Out-Null
$builtPlugin = Join-Path $buildDirectory 'CursedlandModMenu.dll'
$sources = @('ModMenu.cs', 'FunMods.cs', 'MenuTheme.cs') | ForEach-Object { Join-Path $PSScriptRoot $_ }
dotnet $compiler /nologo /noconfig /nostdlib+ /target:library /optimize+ "/out:$builtPlugin" "/reference:$loader" "/reference:$harmony" @references @sources
if ($LASTEXITCODE -ne 0) {
    throw "Compilazione fallita (codice $LASTEXITCODE)."
}
if (Test-Path -LiteralPath $plugin) {
    $backup = Join-Path $buildDirectory ("CursedlandModMenu-" + [Guid]::NewGuid() + ".bak")
    Move-Item -LiteralPath $plugin -Destination $backup
}
Copy-Item -LiteralPath $builtPlugin -Destination $plugin
Write-Output "Plugin compilato in $plugin"
