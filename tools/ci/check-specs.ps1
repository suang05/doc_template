<#
.SYNOPSIS
  Validates the canonical SSoT specifications (AGENTS.md, specs/00-governance.md,
  specs/adr/*.md, specs/playbooks/*.md, specs/contracts/*.md) for broken links,
  line-count cognitive budgets, LaTeX math, ASCII box art, and retired legacy symbols.

.DESCRIPTION
  Runs cross-platform in Windows PowerShell 5.1 and PowerShell 7 (pwsh).
  Reports a non-blocking warning if retired legacy spec folders still exist locally.
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$repoRoot = Resolve-Path (Join-Path (Join-Path $PSScriptRoot '..') '..')

# Anti-monolith safety ceilings per spec tier (defined in specs/00-governance.md)
# Balances high-fidelity Golden Skeletons & exact contracts against monolithic file bloat.
$exactLineBudgets = @{
    'AGENTS.md'                                           = 120
    'specs/00-governance.md'                              = 120
    'specs/migration-state.md'                            = 120
    'specs/contracts/domain-model-and-schema.md'          = 240
    'specs/contracts/api-wire-and-errors.md'              = 240
    'specs/contracts/config-and-env.md'                   = 240
    'specs/contracts/forbidden-shortcuts.md'              = 160
    'specs/playbooks/01-backend-feature-slice.md'         = 280
    'specs/playbooks/02-persistence-rls-and-outbox.md'    = 280
    'specs/playbooks/03-rendering-and-pipelines.md'       = 280
    'specs/playbooks/04-external-adapters-and-workers.md' = 280
    'specs/playbooks/05-testing-and-verification.md'      = 280
    'specs/playbooks/06-portal-nextjs15.md'               = 280
}

$files = [System.Collections.Generic.List[string]]::new()
foreach ($fixed in @('AGENTS.md', 'specs/00-governance.md', 'specs/migration-state.md')) {
    $full = Join-Path $repoRoot $fixed
    if (Test-Path $full) {
        $files.Add((Resolve-Path $full).Path)
    }
}
foreach ($folder in @('specs/adr', 'specs/playbooks', 'specs/contracts')) {
    $dirPath = Join-Path $repoRoot $folder
    if (Test-Path $dirPath) {
        Get-ChildItem -Path $dirPath -Filter '*.md' -File |
            Sort-Object Name |
            ForEach-Object { $files.Add($_.FullName) }
    }
}

$brokenLinks  = [System.Collections.Generic.List[string]]::new()
$budgetHits   = [System.Collections.Generic.List[string]]::new()
$hygieneHits  = [System.Collections.Generic.List[string]]::new()

$inlineCodePattern = [regex]'`[^`]*`'
$linkPattern       = [regex]'\[[^\]]+\]\(([^)]+)\)'
$routerPathPattern = [regex]'(?:specs/(?:playbooks|contracts|adr)/|\.\./(?:adr|contracts|playbooks)/|\.\./00-governance\.md|[0-9]{2}-[a-z0-9-]+\.md|(?:domain-model-and-schema|api-wire-and-errors|config-and-env|forbidden-shortcuts)\.md)'
$latexPattern      = [regex]'(\$[^$\r\n]{1,40}\$|\\(?:rightarrow|le|ge|text)\b)'
$asciiBoxPattern   = [regex]'(\+[-=]{4,}\+|\|\s{4,}\|)'
$retiredSymbols    = @(
    @{ Name = 'ResultEnvelope<'; Regex = [regex]'ResultEnvelope<' },
    @{ Name = 'ProjectDbContext'; Regex = [regex]'\bProjectDbContext\b' },
    @{ Name = 'IStorageService byte[]'; Regex = [regex]'IStorageService\.[A-Za-z]+\(byte\[\]' },
    @{ Name = 'Wrong Solution Name (SmkDoc.sln)'; Regex = [regex]'\bSmkDoc\.sln\b' },
    @{ Name = 'Repeated AI Guardrails Tag'; Regex = [regex]'<ai_[a-z_]+_guardrails>' }
)

foreach ($file in $files) {
    $lines = Get-Content -Path $file -Encoding UTF8
    $dir = Split-Path -Path $file -Parent
    $relFile = $file.Substring($repoRoot.Path.Length).TrimStart('\', '/')
    $normRel = $relFile.Replace('\', '/')

    # 1. Check anti-monolith line ceiling
    $maxLines = if ($exactLineBudgets.ContainsKey($normRel)) {
        $exactLineBudgets[$normRel]
    } elseif ($normRel -like 'specs/adr/*.md') {
        60
    } elseif ($normRel -like 'specs/playbooks/*.md') {
        280
    } elseif ($normRel -like 'specs/contracts/*.md') {
        240
    } else {
        240
    }

    if ($lines.Count -gt $maxLines) {
        $budgetHits.Add("${normRel}: $($lines.Count) lines exceeds hard budget ($maxLines lines)")
    }

    $inFence = $false
    for ($i = 0; $i -lt $lines.Count; $i++) {
        $line = $lines[$i]
        $isFenceMarker = $line -match '^\s*```'

        # Universal hygiene checks (including inside fences)
        if ($asciiBoxPattern.IsMatch($line)) {
            $hygieneHits.Add("${normRel}:$($i + 1) [ASCII Box Art]: $($line.Trim())")
        }
        foreach ($rs in $retiredSymbols) {
            if ($rs.Regex.IsMatch($line)) {
                $hygieneHits.Add("${normRel}:$($i + 1) [$($rs.Name)]: $($line.Trim())")
            }
        }

        if ($isFenceMarker) {
            $inFence = -not $inFence
            continue
        }
        if ($inFence) { continue }

        # Prose-only checks (outside code fences)
        $lineWithoutCode = $inlineCodePattern.Replace($line, '')
        if ($latexPattern.IsMatch($lineWithoutCode)) {
            $hygieneHits.Add("${normRel}:$($i + 1) [LaTeX Math Forbidden]: $($line.Trim())")
        }

        # Check Markdown links [label](target)
        foreach ($m in $linkPattern.Matches($lineWithoutCode)) {
            $rawTarget = $m.Groups[1].Value.Trim()
            if ([string]::IsNullOrWhiteSpace($rawTarget)) { continue }
            if ($rawTarget -match '^(https?://|mailto:|file://|#)') { continue }
            $targetPart = (($rawTarget -split '#', 2)[0] -split '\s+', 2)[0].Trim('<', '>')
            if ([string]::IsNullOrWhiteSpace($targetPart)) { continue }
            $resolved = Join-Path $dir $targetPart
            if (-not (Test-Path $resolved)) {
                $brokenLinks.Add("${normRel}:$($i + 1) -> $rawTarget")
            }
        }

        # Check AGENTS.md <task_router> table target columns (columns 2 & 3 only)
        if ($normRel -eq 'AGENTS.md' -and $line -match '^\|') {
            $cols = $line.Trim('|') -split '\|'
            if ($cols.Count -ge 3) {
                $targetCells = @($cols[1], $cols[2])
                foreach ($cell in $targetCells) {
                    foreach ($cm in $inlineCodePattern.Matches($cell)) {
                        $codeVal = $cm.Value.Trim('`')
                        if ($codeVal -notmatch '\.md$') { continue }
                        $candidate = if ($codeVal -like '../*') {
                            Join-Path (Join-Path $repoRoot 'specs/playbooks') $codeVal
                        } elseif ($codeVal -match '^[0-9]{2}-') {
                            Join-Path (Join-Path $repoRoot 'specs/playbooks') $codeVal
                        } else {
                            Join-Path (Join-Path $repoRoot 'specs/contracts') $codeVal
                        }
                        if (-not (Test-Path $candidate)) {
                            $brokenLinks.Add("${normRel}:$($i + 1) [Router Target Missing] -> $codeVal")
                        }
                    }
                }
            }
        }
    }
}

Write-Host "Checked $($files.Count) canonical SSoT Markdown files." -ForegroundColor Cyan

# Check for retired legacy folders still sitting in specs/
$legacyDirsPresent = @('specs/core', 'specs/backend', 'specs/frontend', 'specs/ai-context') |
    Where-Object { Test-Path (Join-Path $repoRoot $_) }

if ($legacyDirsPresent.Count -gt 0) {
    Write-Host "WARNING: Retired legacy spec folders still exist (remove or archive manually to prevent LLM split-brain): $($legacyDirsPresent -join ', ')" -ForegroundColor Yellow
}

if ($brokenLinks.Count -gt 0) {
    Write-Host 'Broken links found:' -ForegroundColor Red
    $brokenLinks | ForEach-Object { Write-Host "  - $_" -ForegroundColor Red }
}
if ($budgetHits.Count -gt 0) {
    Write-Host 'Cognitive line-budget violations found:' -ForegroundColor Red
    $budgetHits | ForEach-Object { Write-Host "  - $_" -ForegroundColor Red }
}
if ($hygieneHits.Count -gt 0) {
    Write-Host 'Hygiene or retired-symbol violations found:' -ForegroundColor Red
    $hygieneHits | ForEach-Object { Write-Host "  - $_" -ForegroundColor Red }
}

if ($brokenLinks.Count -gt 0 -or $budgetHits.Count -gt 0 -or $hygieneHits.Count -gt 0) {
    exit 1
}

Write-Host 'ALL_CHECKS_PASSED (0 broken links, 0 line-budget breaches, 0 LaTeX/ASCII-art/retired-symbol hits).' -ForegroundColor Green
