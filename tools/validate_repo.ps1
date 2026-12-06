<#
.SYNOPSIS
  Read-only health check for research_studio_team_9. Run it before every commit / pull request.

.DESCRIPTION
  Prints PASS / WARNING / FAIL for each check. It never deletes, changes, commits or pushes anything.
  Exit code: 0 = no FAIL, 1 = at least one FAIL.

.EXAMPLE
  .\tools\validate_repo.ps1
  powershell -ExecutionPolicy Bypass -File .\tools\validate_repo.ps1
  .\tools\validate_repo.ps1 -WarnMB 20 -FailMB 90
#>
[CmdletBinding()]
param(
    [int]$WarnMB = 50,          # GitHub warns above 50 MB
    [int]$FailMB = 95,          # GitHub refuses files above 100 MB
    [string]$TeamRepo = 'iaac-maai/research_studio_team_9'
)

# ASCII only in this file: Windows PowerShell 5.1 reads scripts without BOM as ANSI.

$script:results = New-Object System.Collections.Generic.List[object]
$oldEncoding = [Console]::OutputEncoding
try { [Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false) } catch { }

function Add-Result([string]$Status, [string]$Check, [string]$Message, [string[]]$Details) {
    $script:results.Add([pscustomobject]@{ Status = $Status; Check = $Check; Message = $Message; Details = $Details })
    $color = @{ 'PASS' = 'Green'; 'WARNING' = 'Yellow'; 'FAIL' = 'Red' }[$Status]
    Write-Host ('[{0,-7}] {1}: {2}' -f $Status, $Check, $Message) -ForegroundColor $color
    if ($Details) {
        $shown = $Details | Select-Object -First 15
        foreach ($d in $shown) { Write-Host ('           - ' + $d) }
        if ($Details.Count -gt 15) { Write-Host ('           ... and {0} more' -f ($Details.Count - 15)) }
    }
}

function Invoke-Git {
    # Runs git read-only, returns output lines (stderr dropped). $LASTEXITCODE is kept.
    $out = & git -c core.quotepath=false @args 2>$null
    return $out
}

function Get-TopFolders([string[]]$Paths, [int]$Depth = 2) {
    $Paths | ForEach-Object {
        $parts = $_ -split '/'
        if ($parts.Count -gt $Depth) { ($parts[0..($Depth - 1)] -join '/') + '/' } else { $_ }
    } | Group-Object | Sort-Object Count -Descending | ForEach-Object { '{0} ({1} files)' -f $_.Name, $_.Count }
}

Write-Host ''
Write-Host 'research_studio_team_9: repository check (read-only)' -ForegroundColor Cyan
Write-Host ''

# ---------------------------------------------------------------- 1. git + root
if (-not (Get-Command git -ErrorAction SilentlyContinue)) {
    Add-Result 'FAIL' 'Git' 'git is not installed or not on PATH.'
    exit 1
}
$expectedRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$cwdTop = (Invoke-Git rev-parse --show-toplevel) | Select-Object -First 1
if (-not $cwdTop) {
    Add-Result 'FAIL' 'Git root' ("The current folder is not inside a git repository. cd to {0}" -f $expectedRoot)
} else {
    $cwdTopWin = [System.IO.Path]::GetFullPath(($cwdTop -replace '/', '\')).TrimEnd('\')
    if ($cwdTopWin -ieq $expectedRoot.TrimEnd('\')) {
        Add-Result 'PASS' 'Git root' $expectedRoot
    } else {
        Add-Result 'FAIL' 'Git root' ("You are in another repository ({0}). This script belongs to {1}." -f $cwdTopWin, $expectedRoot)
    }
}
Set-Location $expectedRoot

$parent = Split-Path $expectedRoot -Parent
$outerTop = & git -C $parent rev-parse --show-toplevel 2>$null
if ($LASTEXITCODE -eq 0 -and $outerTop) {
    Add-Result 'WARNING' 'Outer repository' ("This repo sits inside another git repo ({0}). That outer repo may try to track it. Move the clone to a plain folder." -f $outerTop)
} else {
    Add-Result 'PASS' 'Outer repository' 'The clone is not inside another git repository.'
}

# ---------------------------------------------------------------- 2. remotes
$remotes = Invoke-Git remote -v
$teamRemote = $remotes | Where-Object { $_ -match [regex]::Escape($TeamRepo) + '(\.git)?\s+\(fetch\)' } | Select-Object -First 1
if ($teamRemote) {
    Add-Result 'PASS' 'Remote' ('Team repo found: ' + (($teamRemote -split '\s+')[0]) + ' -> ' + $TeamRepo)
} else {
    Add-Result 'FAIL' 'Remote' ("No remote points at {0}. Add it: git remote add team https://github.com/{0}.git" -f $TeamRepo) ($remotes | Where-Object { $_ -match '\(fetch\)' })
}

# ---------------------------------------------------------------- 3. branch
$branch = (Invoke-Git branch --show-current) | Select-Object -First 1
$changes = Invoke-Git status --porcelain
if (-not $branch) {
    Add-Result 'WARNING' 'Branch' 'Detached HEAD (no branch). Create one: git switch -c feature/name'
} elseif ($branch -eq 'main' -and $changes.Count -gt 0) {
    Add-Result 'WARNING' 'Branch' ("You have {0} changed file(s) on 'main'. Work on a feature branch: git switch -c feature/name" -f $changes.Count)
} else {
    Add-Result 'PASS' 'Branch' ("'{0}', {1} changed file(s)" -f $branch, $changes.Count)
}

# ---------------------------------------------------------------- 4. nested repositories / submodules
$gitlinks = Invoke-Git ls-files -s | Where-Object { $_ -match '^160000 ' } | ForEach-Object { ($_ -split "`t", 2)[1] }
$modules = @()
if (Test-Path '.gitmodules') { $modules = Invoke-Git config -f .gitmodules --get-regexp 'submodule\..*\.path' | ForEach-Object { ($_ -split ' ', 2)[1] } }
$brokenLinks = @($gitlinks | Where-Object { $modules -notcontains $_ })
if ($brokenLinks.Count -gt 0) {
    Add-Result 'FAIL' 'Submodule links' 'Folders stored as links to another repo without .gitmodules: they are EMPTY after a clone. Fix: docs/GIT_WORKFLOW.md R8.' $brokenLinks
} elseif ($gitlinks.Count -gt 0) {
    Add-Result 'WARNING' 'Submodule links' 'Submodules are in use. Make sure the team agreed (docs/PLUGIN_INTEGRATION.md).' $gitlinks
} else {
    Add-Result 'PASS' 'Submodule links' 'none'
}

$skipNames = @('node_modules', '.venv', 'venv', 'bin', 'obj', '.vs')
$nested = New-Object System.Collections.Generic.List[string]
$unreadable = New-Object System.Collections.Generic.List[string]
$stack = New-Object System.Collections.Generic.Stack[string]
$stack.Push($expectedRoot)
while ($stack.Count -gt 0) {
    $dir = $stack.Pop()
    try { $entries = [System.IO.Directory]::GetFileSystemEntries($dir) } catch { $unreadable.Add($dir); continue }
    foreach ($e in $entries) {
        $name = [System.IO.Path]::GetFileName($e)
        if ($name -eq '.git') {
            if ($dir -ne $expectedRoot) { $nested.Add($e.Substring($expectedRoot.Length + 1)) }
            continue
        }
        if ([System.IO.Directory]::Exists($e) -and ($skipNames -notcontains $name)) {
            $attr = [System.IO.File]::GetAttributes($e)
            if (($attr -band [System.IO.FileAttributes]::ReparsePoint) -eq 0) { $stack.Push($e) }
        }
    }
}
if ($nested.Count -gt 0) {
    Add-Result 'FAIL' 'Nested .git' 'A folder inside the repo has its own .git. git will store it as an empty link. Fix: docs/GIT_WORKFLOW.md R8.' $nested.ToArray()
} else {
    Add-Result 'PASS' 'Nested .git' 'no .git folder below the root'
}
if ($unreadable.Count -gt 0) {
    Add-Result 'WARNING' 'Long paths' 'Some folders could not be read (path too long?). Run: git config --global core.longpaths true' $unreadable.ToArray()
}

# ---------------------------------------------------------------- 5. required folders and files
$required = @(
    'README.md', 'AGENTS.md', '.gitignore', 'SpecSynthAI.slnx',
    'docs/GIT_WORKFLOW.md', 'docs/PLUGIN_INTEGRATION.md', 'docs/DATASETS.md',
    'plugins/_template/README.md', 'plugins/_template/plugin.json',
    'SpecSynthAI/SpecSynthAI.csproj',
    'SpecSynthAI.ver2/SpecSynthAI/SpecSynthAI.csproj', 'SpecSynthAI.ver2/install.ps1',
    'SpecSynthAI_Backend', '06_AI_Performance_Engine/01_Thermal_Engine/ThermalEngine.csproj',
    'data/CTE_Dataset', 'data/Yoshino'
)
$missing = @($required | Where-Object { -not (Test-Path (Join-Path $expectedRoot $_)) })
if ($missing.Count -gt 0) {
    Add-Result 'FAIL' 'Required files' ("{0} missing" -f $missing.Count) $missing
} else {
    Add-Result 'PASS' 'Required files' ("all {0} present" -f $required.Count)
}

# ---------------------------------------------------------------- 6. solution references
$slnProblems = New-Object System.Collections.Generic.List[string]
Get-ChildItem -Path $expectedRoot -File | Where-Object { $_.Extension -in '.sln', '.slnx' } | ForEach-Object {
    $sln = $_
    $text = Get-Content -Raw -LiteralPath $sln.FullName
    $refs = [regex]::Matches($text, '[^"=<>]+?\.(cs|vb|fs)proj') | ForEach-Object { $_.Value.Trim() } | Select-Object -Unique
    foreach ($r in $refs) {
        $p = Join-Path $sln.DirectoryName ($r -replace '/', '\')
        if (-not (Test-Path $p)) { $slnProblems.Add(('{0}: {1}' -f $sln.Name, $r)) }
    }
}
if ($slnProblems.Count -gt 0) {
    Add-Result 'FAIL' 'Solution files' 'Projects referenced by a solution are missing (wrong relative path?).' $slnProblems.ToArray()
} else {
    Add-Result 'PASS' 'Solution files' 'every referenced project exists'
}

# ---------------------------------------------------------------- 7. large files (tracked + new, not ignored)
$files = Invoke-Git ls-files --cached --others --exclude-standard
$big = New-Object System.Collections.Generic.List[object]
foreach ($f in $files) {
    $full = Join-Path $expectedRoot ($f -replace '/', '\')
    try {
        $fi = New-Object System.IO.FileInfo($full)
        if ($fi.Exists -and $fi.Length -ge ($WarnMB * 1MB)) { $big.Add([pscustomobject]@{ Path = $f; MB = [math]::Round($fi.Length / 1MB, 1) }) }
    } catch { }
}
$tooBig = @($big | Where-Object { $_.MB -ge $FailMB })
$warnBig = @($big | Where-Object { $_.MB -lt $FailMB })
if ($tooBig.Count -gt 0) {
    Add-Result 'FAIL' 'Large files' ("{0} file(s) over {1} MB: GitHub will refuse the push. See docs/DATASETS.md." -f $tooBig.Count, $FailMB) ($tooBig | ForEach-Object { '{0} MB  {1}' -f $_.MB, $_.Path })
}
if ($warnBig.Count -gt 0) {
    Add-Result 'WARNING' 'Large files' ("{0} file(s) over {1} MB. Consider Git LFS (docs/DATASETS.md)." -f $warnBig.Count, $WarnMB) ($warnBig | ForEach-Object { '{0} MB  {1}' -f $_.MB, $_.Path })
}
if ($big.Count -eq 0) { Add-Result 'PASS' 'Large files' ("none over {0} MB ({1} files checked)" -f $WarnMB, $files.Count) }

# ---------------------------------------------------------------- 8. tracked files that .gitignore says to ignore
$ignoredTracked = Invoke-Git ls-files -ci --exclude-standard
if ($ignoredTracked.Count -gt 0) {
    Add-Result 'WARNING' 'Ignored but tracked' ("{0} file(s) are in git although .gitignore excludes them (e.g. build output, Revit backups). Un-track only after asking the owner: git rm --cached <path>" -f $ignoredTracked.Count) (Get-TopFolders $ignoredTracked 2)
} else {
    Add-Result 'PASS' 'Ignored but tracked' 'none'
}

# ---------------------------------------------------------------- 9. secrets
$secretPattern = 'AIza[0-9A-Za-z_-]{35}|sk-(proj-)?[A-Za-z0-9]{20,}|ghp_[A-Za-z0-9]{30,}|github_pat_[A-Za-z0-9_]{30,}|AKIA[0-9A-Z]{16}|-----BEGIN [A-Z ]*PRIVATE KEY-----|xox[baprs]-[A-Za-z0-9-]{10,}'
$hits = Invoke-Git grep --untracked -I -l -E $secretPattern
$secretGrepFailed = ($LASTEXITCODE -gt 1)
$envFiles = @($files | Where-Object { $_ -match '(^|/)\.env($|\.)' -and $_ -notmatch '\.example$' })
$secretFindings = @($hits) + $envFiles | Where-Object { $_ } | Select-Object -Unique
if ($secretGrepFailed) {
    Add-Result 'WARNING' 'Secrets' 'The search for keys could not run (git grep error). CANNOT VERIFY.'
}
if ($secretFindings.Count -gt 0) {
    Add-Result 'FAIL' 'Secrets' 'Possible API keys / credentials in these files. Remove them and rotate the key. Values are not printed here.' $secretFindings
} elseif (-not $secretGrepFailed) {
    Add-Result 'PASS' 'Secrets' 'no API keys, private keys or .env files found'
}

# ---------------------------------------------------------------- 10. machine-specific paths
$pathPattern = '[A-Za-z]:[\\/]+Users[\\/]+[A-Za-z0-9._-]+'
$pathHits = Invoke-Git grep --untracked -I -l -E $pathPattern -- . ':(exclude)docs' ':(exclude)tools' ':(exclude)plugins/_template' ':(exclude)*.ipynb'
$pathGrepFailed = ($LASTEXITCODE -gt 1)
$nbHits = Invoke-Git grep --untracked -I -l -E $pathPattern -- '*.ipynb'
if ($pathGrepFailed) {
    Add-Result 'WARNING' 'Personal paths' 'The search could not run (git grep error). CANNOT VERIFY.'
} elseif ($pathHits.Count -gt 0) {
    Add-Result 'WARNING' 'Personal paths' ("{0} file(s) contain C:\Users\<name>\... paths. Use %USERPROFILE%, a setting or an environment variable." -f $pathHits.Count) $pathHits
} else {
    Add-Result 'PASS' 'Personal paths' 'none in code or config'
}
if ($nbHits.Count -gt 0) {
    Add-Result 'WARNING' 'Notebook outputs' ("{0} notebook(s) contain personal paths (usually in saved outputs). Clear outputs before committing." -f $nbHits.Count) $nbHits
}

# ---------------------------------------------------------------- 11. plugin documentation and dependencies
$pluginProblems = New-Object System.Collections.Generic.List[string]
$pluginCount = 0
if (Test-Path 'plugins') {
    Get-ChildItem 'plugins' -Directory | Where-Object { $_.Name -ne '_template' } | ForEach-Object {
        Get-ChildItem $_.FullName -Directory | ForEach-Object {
            $pluginCount++
            $rel = 'plugins/' + $_.Parent.Name + '/' + $_.Name
            if (-not (Test-Path (Join-Path $_.FullName 'README.md'))) { $pluginProblems.Add("$rel : README.md missing") }
            if (-not (Test-Path (Join-Path $_.FullName 'plugin.json'))) { $pluginProblems.Add("$rel : plugin.json missing") }
            $dep = Get-ChildItem $_.FullName -Recurse -File -Include 'requirements.txt', 'environment.yml', 'pyproject.toml', '*.csproj' -ErrorAction SilentlyContinue | Select-Object -First 1
            if (-not $dep) { $pluginProblems.Add("$rel : no dependency file (requirements.txt / environment.yml / pyproject.toml / *.csproj)") }
        }
    }
}
# existing components (not yet under plugins/)
$components = @(
    @{ Path = 'SpecSynthAI.ver2'; Need = @('README.md') },
    @{ Path = 'SpecSynthAI_Backend'; Need = @('requirements.txt') },
    @{ Path = 'data/CTE_Dataset'; Need = @('README.md') },
    @{ Path = 'data/Yoshino'; Need = @('README.md') }
)
$componentWarnings = New-Object System.Collections.Generic.List[string]
foreach ($c in $components) {
    foreach ($n in $c.Need) {
        if ((Test-Path $c.Path) -and -not (Test-Path (Join-Path $c.Path $n))) { $componentWarnings.Add(('{0}: {1} missing' -f $c.Path, $n)) }
    }
}
if ($pluginProblems.Count -gt 0) {
    Add-Result 'FAIL' 'Plugin docs' 'Plugins under plugins/ must have README.md, plugin.json and a dependency file (docs/PLUGIN_INTEGRATION.md).' $pluginProblems.ToArray()
} else {
    Add-Result 'PASS' 'Plugin docs' ("{0} plugin(s) under plugins/ complete" -f $pluginCount)
}
if ($componentWarnings.Count -gt 0) {
    Add-Result 'WARNING' 'Component docs' 'Existing components with missing documentation or dependency list.' $componentWarnings.ToArray()
} else {
    Add-Result 'PASS' 'Component docs' 'existing components have README / dependency files'
}

# ---------------------------------------------------------------- summary
$nFail = @($script:results | Where-Object Status -eq 'FAIL').Count
$nWarn = @($script:results | Where-Object Status -eq 'WARNING').Count
$nPass = @($script:results | Where-Object Status -eq 'PASS').Count
Write-Host ''
$summaryColor = if ($nFail -gt 0) { 'Red' } elseif ($nWarn -gt 0) { 'Yellow' } else { 'Green' }
Write-Host ('Summary: {0} PASS, {1} WARNING, {2} FAIL' -f $nPass, $nWarn, $nFail) -ForegroundColor $summaryColor
if ($nFail -gt 0) { Write-Host 'Fix every FAIL before you commit or open a pull request.' -ForegroundColor Red }
Write-Host 'This script changed nothing.'
try { [Console]::OutputEncoding = $oldEncoding } catch { }
if ($nFail -gt 0) { exit 1 } else { exit 0 }
