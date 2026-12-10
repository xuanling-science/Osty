[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [ValidateSet('Push', 'Pull')]
    [string] $Action,

    [string] $Message,

    [switch] $PublishBuild
)

$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$branch = 'main'
$remoteBranch = "refs/remotes/origin/$branch"
$github = '^https://github\.com/xuanling-science/Osty(?:\.git)?/?$'

function Invoke-RepoGit {
    & git -C $project @args
    if ($LASTEXITCODE) { throw "Git command failed ($LASTEXITCODE): $($args[0])" }
}

function Test-Ancestor([string] $Ancestor, [string] $Descendant) {
    & git -C $project merge-base --is-ancestor $Ancestor $Descendant
    if ($LASTEXITCODE -gt 1) { throw "Could not compare $Ancestor and $Descendant." }
    return $LASTEXITCODE -eq 0
}

function Copy-InstallBuild {
    $build = Join-Path $project 'dist/Osty'
    $install = Join-Path $project 'Osty'
    $names = @('Osty.dll', 'Osty.pck', 'mod_manifest.json')
    foreach ($name in $names) {
        if (!(Test-Path -LiteralPath (Join-Path $build $name) -PathType Leaf)) {
            throw "Build missing $name. Run tools/build.ps1 first."
        }
    }
    $sourceVersion = (Get-Content -Encoding UTF8 -Raw -LiteralPath (Join-Path $project 'mod_manifest.json') | ConvertFrom-Json).version
    $buildVersion = (Get-Content -Encoding UTF8 -Raw -LiteralPath (Join-Path $build 'mod_manifest.json') | ConvertFrom-Json).version
    if (!$buildVersion -or $sourceVersion -ne $buildVersion) {
        throw 'The build version and source mod version differ. Build again before publishing.'
    }
    $instructionsPath = Join-Path $project '安装说明.txt'
    $instructions = Get-Content -Encoding UTF8 -Raw -LiteralPath $instructionsPath
    $introduction = $instructions -split '\r?\n', 2 | Select-Object -First 1
    if ($introduction -notmatch '\bv(?<version>\d+\.\d+\.\d+)\b') {
        throw 'Could not read the mod version from the first line of the installation instructions.'
    }
    $installVersion = $Matches['version']
    foreach ($name in $names) {
        Copy-Item -LiteralPath (Join-Path $build $name) -Destination (Join-Path $install $name) -Force
    }
    if ($installVersion -and $installVersion -ne $buildVersion) {
        $text = $instructions -replace "\bv$([regex]::Escape($installVersion))\b", "v$buildVersion"
        [IO.File]::WriteAllText($instructionsPath, $text, [Text.UTF8Encoding]::new($true))
    }
}

# An empty prefix proves that Git is already at the worktree root, without
# decoding a potentially non-ASCII path from Git's output in PowerShell 5.1.
if ((Invoke-RepoGit rev-parse --is-inside-work-tree) -ne 'true' -or
    (Invoke-RepoGit rev-parse --show-prefix)) {
    throw 'Run this script from a checkout of the Osty project itself.'
}
$urls = @(Invoke-RepoGit config --get-all remote.origin.url)
$pushUrls = @(& git -C $project config --get-all remote.origin.pushurl)
if ($LASTEXITCODE -gt 1) { throw 'Could not read the origin push URL.' }
if ($urls.Count -ne 1 -or $urls[0] -notmatch $github -or @($pushUrls -notmatch $github).Count) {
    throw 'origin must point to https://github.com/xuanling-science/Osty.git.'
}
if ((Invoke-RepoGit branch --show-current) -ne $branch) {
    throw "Switch to $branch before synchronizing."
}

$dirty = @(Invoke-RepoGit status --porcelain=v1 --untracked-files=all)
if ($Action -eq 'Pull') {
    if ($dirty.Count) { throw 'Commit or stash local changes before pulling.' }
    Invoke-RepoGit fetch origin
    if (!(Test-Ancestor 'HEAD' $remoteBranch)) {
        throw 'Local main has unpushed commits. Push them or resolve the divergence first.'
    }
    Invoke-RepoGit merge --ff-only $remoteBranch
    return
}

if (($dirty.Count -or $PublishBuild) -and [string]::IsNullOrWhiteSpace($Message)) {
    throw 'Pass -Message to commit local changes before pushing.'
}
Invoke-RepoGit fetch origin
if (!(Test-Ancestor $remoteBranch 'HEAD')) {
    throw 'Remote main has new commits. Synchronize with origin/main before pushing.'
}
if ($PublishBuild) { Copy-InstallBuild }
if (@(Invoke-RepoGit status --porcelain=v1 --untracked-files=all).Count) {
    Invoke-RepoGit add --all -- .
    Invoke-RepoGit diff --cached --stat
    Invoke-RepoGit commit -m $Message
}
Invoke-RepoGit push origin "HEAD:refs/heads/$branch"
