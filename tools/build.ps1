[CmdletBinding()]
param(
    [string] $GameDir = 'D:\steam\steamapps\common\Slay the Spire 2',
    [string] $BaseLibDir = 'D:\steam\steamapps\workshop\content\2868840\3737335127\BaseLib',
    [string] $OutputDir,
    [switch] $UseEmbeddedRoslyn
)

$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$modId = 'Osty'
$gameData = Join-Path $GameDir 'data_sts2_windows_x86_64'
if (!$OutputDir) { $OutputDir = Join-Path $project "dist\$modId" }
$OutputDir = [IO.Path]::GetFullPath($OutputDir)

$release = Get-Content -Raw -LiteralPath (Join-Path $GameDir 'release_info.json') | ConvertFrom-Json
if ($release.version -ne 'v0.115.0') {
    throw "This build targets STS2 v0.115.0. Found $($release.version)."
}

$referencePaths = @('sts2.dll', 'GodotSharp.dll', '0Harmony.dll') |
    ForEach-Object { (Resolve-Path -LiteralPath (Join-Path $gameData $_)).Path }
$referencePaths += (Resolve-Path -LiteralPath (Join-Path $BaseLibDir 'BaseLib.dll')).Path
New-Item -ItemType Directory -Path $OutputDir -Force | Out-Null
$assemblyPath = Join-Path $OutputDir "$modId.dll"

$useCsc = $false
$cscPath = 'C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\Roslyn\csc.exe'
if (!$UseEmbeddedRoslyn) {
    $sdks = & dotnet --list-sdks 2>$null
    if (!$sdks -and (Test-Path -LiteralPath $cscPath)) {
        $useCsc = $true
    }
}

if (!$UseEmbeddedRoslyn -and !$useCsc) {
    & dotnet build (Join-Path $project "$modId.csproj") --configuration Release --output $OutputDir `
        "-p:Sts2GameDir=$GameDir" "-p:BaseLibDir=$BaseLibDir"
    if ($LASTEXITCODE) { throw "dotnet build failed with exit code $LASTEXITCODE." }
} elseif ($useCsc) {
    $allRefs = @($referencePaths) + @(Get-ChildItem -LiteralPath $gameData -File | Where-Object {
        ($_.Name -match '^System\..+\.dll$' -and $_.Name -notlike '*.Native.dll') -or
            $_.Name -in 'mscorlib.dll', 'netstandard.dll', 'Microsoft.CSharp.dll'
    } | Select-Object -ExpandProperty FullName)
    $csFiles = Get-ChildItem -LiteralPath (Join-Path $project 'src') -Filter '*.cs' -Recurse | Select-Object -ExpandProperty FullName
    $rsp = Join-Path $OutputDir "$modId.csc.rsp"
    $rspLines = @(
        '-nologo',
        '-nostdlib+',
        '-target:library',
        '-langversion:13.0',
        '-nullable:enable',
        '-optimize+',
        '-deterministic+',
        "-out:`"$assemblyPath`""
    )
    foreach ($r in $allRefs) { $rspLines += "-r:`"$r`"" }
    foreach ($f in $csFiles) { $rspLines += "`"$f`"" }
    [IO.File]::WriteAllLines($rsp, $rspLines, [Text.UTF8Encoding]::new($false))
    try {
        & $cscPath -noconfig "@$rsp"
        if ($LASTEXITCODE) { throw "csc.exe compilation failed with exit code $LASTEXITCODE." }
    } finally {
        Remove-Item -LiteralPath $rsp -Force -ErrorAction SilentlyContinue
    }
} else {
    # PowerShell Core ships Roslyn. Reference the game's .NET 9 assemblies, not the host's framework.
    $referencePaths += Get-ChildItem -LiteralPath $gameData -File | Where-Object {
        ($_.Name -match '^System\..+\.dll$' -and $_.Name -notlike '*.Native.dll') -or
            $_.Name -in 'mscorlib.dll', 'netstandard.dll', 'Microsoft.CSharp.dll'
    } | Select-Object -ExpandProperty FullName
    $parseOptions = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::new(
        [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp13)
    [Microsoft.CodeAnalysis.SyntaxTree[]] $syntaxTrees = Get-ChildItem -LiteralPath (Join-Path $project 'src') -Filter '*.cs' -Recurse |
        ForEach-Object {
            [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
                [IO.File]::ReadAllText($_.FullName), $parseOptions, $_.FullName, [Text.Encoding]::UTF8)
        }
    [Microsoft.CodeAnalysis.MetadataReference[]] $references = $referencePaths |
        ForEach-Object { [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($_) }
    $options = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary)
    $options = $options.WithNullableContextOptions([Microsoft.CodeAnalysis.NullableContextOptions]::Enable)
    $options = $options.WithOptimizationLevel([Microsoft.CodeAnalysis.OptimizationLevel]::Release).WithDeterministic($true)
    $compilation = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create($modId, $syntaxTrees, $references, $options)
    $binary = [IO.MemoryStream]::new()
    try {
        $result = $compilation.Emit($binary)
        $result.Diagnostics | ForEach-Object { Write-Host $_.ToString() }
        if (!$result.Success) { throw 'Roslyn compilation failed.' }
        [IO.File]::WriteAllBytes($assemblyPath, $binary.ToArray())
    } finally {
        $binary.Dispose()
    }
}

$visualBuild = Join-Path (Split-Path -Parent $OutputDir) 'visual-build'
$prepared = Join-Path $visualBuild 'prepared-art'
$portraitSource = Join-Path $project 'assets\source\portraits'
$v3CardSource = Join-Path $project 'assets\images\cards'
$portraitOutput = Join-Path $prepared 'portraits'
$itemSource = Join-Path $project 'assets\source\menu\items'
$v3RelicSource = Join-Path $project 'assets\images\relics'
$v3PowerSource = Join-Path $project 'assets\images\powers'
$itemOutput = Join-Path $prepared 'items'
$iconSource = Join-Path $project 'assets\source\menu\icons'
$iconOutput = Join-Path $prepared 'icons'
$audioSource = Join-Path $project 'assets\audio'
$audioOutput = Join-Path $prepared 'audio'
New-Item -ItemType Directory -Path $portraitOutput, $itemOutput, $iconOutput, $audioOutput -Force | Out-Null

function Invoke-VisualTool([string] $Action, [string[]] $Arguments) {
    $start = [Diagnostics.ProcessStartInfo]::new()
    $start.FileName = Join-Path $GameDir 'SlayTheSpire2.exe'
    $start.WorkingDirectory = $GameDir
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.EnvironmentVariables['APPDATA'] = Join-Path $visualBuild 'AppData'
    $log = Join-Path $visualBuild "$Action.log"
    $allArgs = @('--headless', '--log-file', $log, '--script',
        (Join-Path $PSScriptRoot 'prepare_visuals.gd'), '--', $Action) + $Arguments
    if ($PSVersionTable.PSVersion.Major -ge 7) {
        foreach ($arg in $allArgs) { $start.ArgumentList.Add($arg) }
    } else {
        $start.Arguments = ($allArgs | ForEach-Object {
            $escaped = $_.Replace('"', '\"')
            "`"$escaped`""
        }) -join ' '
    }
    $engine = [Diagnostics.Process]::Start($start)
    try {
        if (!$engine.WaitForExit(30000)) {
            $engine.Kill()
            throw "Godot visual build action '$Action' timed out. See $log."
        }
        if ($engine.ExitCode) {
            Get-Content -LiteralPath $log -Tail 45 | Write-Host
            throw "Godot visual build action '$Action' failed. See $log."
        }
    } finally {
        $engine.Dispose()
    }
}

Invoke-VisualTool -Action portraits -Arguments @($portraitSource, $portraitOutput, $v3CardSource)
Invoke-VisualTool -Action items -Arguments @($itemSource, $itemOutput, $v3RelicSource, $v3PowerSource)
Invoke-VisualTool -Action icons -Arguments @($iconSource, $iconOutput)
Invoke-VisualTool -Action audio -Arguments @($audioSource, $audioOutput)
$pack = Join-Path $OutputDir "$modId.pck"
& python (Join-Path $PSScriptRoot 'pack_localization.py') (Join-Path $project $modId) $pack --prepared $prepared
if ($LASTEXITCODE) { throw 'Godot resource packing failed.' }
$portraitDirs = @($portraitSource, $v3CardSource) | Where-Object { Test-Path -LiteralPath $_ }
$customPortraits = @($portraitDirs | ForEach-Object { Get-ChildItem -LiteralPath $_ -Filter '*.png' -File } | ForEach-Object {
    "res://$modId/portraits/$($_.BaseName).res"
} | Select-Object -Unique)
$itemDirs = @($itemSource, $v3RelicSource, $v3PowerSource) | Where-Object { Test-Path -LiteralPath $_ }
$customPortraits += @($itemDirs | ForEach-Object { Get-ChildItem -LiteralPath $_ -Filter '*.png' -File } | ForEach-Object {
    "res://$modId/items/$($_.BaseName).res"
    "res://$modId/items/$($_.BaseName)_outline.res"
} | Select-Object -Unique)
$largeRelics = @(
    'phalanx_core', 'spare_knuckle', 'sharpened_phalanx', 'fossil_marrow', 'overclocked_bone_core',
    'strong_bone_glue', 'returning_knuckle', 'bone_abacus', 'debt_collector_seal', 'soulfire_phalanx_core',
    'bone_rubbing', 'pawn_receipt'
)
foreach ($lr in $largeRelics) {
    if (Test-Path -LiteralPath (Join-Path $itemOutput "${lr}_large.res")) {
        $customPortraits += "res://$modId/items/${lr}_large.res"
    }
}
$customPortraits += @("res://$modId/portraits/protector.tres",
    "res://$modId/icons/osty.ctex", "res://$modId/icons/osty_roster.ctex",
    "res://$modId/icons/osty_outline.res", "res://$modId/icons/bone_mass.res",
    "res://$modId/icons/osty_point.ctex", "res://$modId/icons/osty_paper.ctex",
    "res://$modId/icons/osty_rock.ctex", "res://$modId/icons/osty_scissors.ctex", "res://$modId/icons/osty_grip_parts.ctex")
$stockTextures = [System.Collections.Generic.HashSet[string]]::new()
foreach ($file in Get-ChildItem -LiteralPath (Join-Path $project 'src') -Filter '*.cs' -Recurse) {
    $code = Get-Content -Raw -LiteralPath $file.FullName
    foreach ($match in [regex]::Matches($code, '"(res://images/[^"{}]*\.(?:png|tres))"')) {
        [void]$stockTextures.Add($match.Groups[1].Value)
    }
    foreach ($match in [regex]::Matches($code, '"([a-z_]+)",\s+useOfficialArt: true')) {
        [void]$stockTextures.Add("res://images/packed/card_portraits/necrobinder/$($match.Groups[1].Value).png")
    }
    foreach ($match in [regex]::Matches($code, 'IconBaseName => "([a-z_]+)"')) {
        $icon = $match.Groups[1].Value
        [void]$stockTextures.Add("res://images/atlases/relic_atlas.sprites/$icon.tres")
    }
}
$audioResources = @(Get-ChildItem -LiteralPath $audioSource -Filter '*.ogg' -File | ForEach-Object {
    "res://$modId/audio/$($_.BaseName).res"
})
Invoke-VisualTool -Action verify -Arguments @($pack, ($customPortraits -join "`n"), ($stockTextures -join "`n"),
    ($audioResources -join "`n"))
Copy-Item -LiteralPath (Join-Path $project 'mod_manifest.json') -Destination $OutputDir -Force
Get-Item -LiteralPath $assemblyPath, (Join-Path $OutputDir "$modId.pck"), (Join-Path $OutputDir 'mod_manifest.json') |
    Select-Object FullName, Length
