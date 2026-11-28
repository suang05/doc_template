<#
.SYNOPSIS
  Checks AGENTS.md and active specs/ Markdown files for broken links, retired legacy symbols,
  ASCII box art, and unauthorized legacy structural headings.

.DESCRIPTION
  Runs cross-platform in both Windows PowerShell 5.1 and PowerShell 7 (pwsh).
  Excludes historical snapshot folder specs/**/_review/.
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$repoRoot = Resolve-Path (Join-Path (Join-Path $PSScriptRoot '..') '..')

$files = [System.Collections.Generic.List[string]]::new()
$agentsPath = Join-Path $repoRoot 'AGENTS.md'
if (Test-Path $agentsPath) {
    $files.Add((Resolve-Path $agentsPath).Path)
}

$specsRoot = Join-Path $repoRoot 'specs'
if (Test-Path $specsRoot) {
    Get-ChildItem -Path $specsRoot -Filter '*.md' -Recurse -File |
        Where-Object { $_.FullName -notmatch '([\\/])_review([\\/]|$)' } |
        ForEach-Object { $files.Add($_.FullName) }
}

$brokenLinks = [System.Collections.Generic.List[string]]::new()
$legacyHits  = [System.Collections.Generic.List[string]]::new()
$backlogHits = [System.Collections.Generic.List[string]]::new()

$inlineCodePattern = [regex]'`[^`]*`'
$linkPattern       = [regex]'\[[^\]]+\]\(([^)]+)\)'
$legacyPatterns    = @(
    @{ Name = 'ResultEnvelope<'; Regex = [regex]'ResultEnvelope<' },
    @{ Name = 'ProjectDbContext'; Regex = [regex]'\bProjectDbContext\b' },
    @{ Name = 'IStorageService byte[]'; Regex = [regex]'IStorageService\.[A-Za-z]+\(byte\[\]' },
    @{ Name = 'ASCII Box Art'; Regex = [regex]'(\+[-=]{4,}\+|\|\s{4,}\|)' }
)

$legacyHeadingRegex = [regex]'^##\s+\d+\.\s+Level\s+\d+'
$legacyHeadingBacklog = [System.Collections.Generic.HashSet[string]]::new([System.StringComparer]::OrdinalIgnoreCase)
@(
    'specs/backend/domain_invariants.md',
    'specs/backend/application_usecases.md',
    'specs/backend/infrastructure_ports.md',
    'specs/backend/presentation_routing.md',
    'specs/backend/testing_archetypes.md',
    'specs/backend/subsystems/database_persistence_and_rls.md',
    'specs/backend/subsystems/document_rendering_engine.md',
    'specs/backend/subsystems/multi_tenant_pipeline.md',
    'specs/frontend/nextjs_app_router.md',
    'specs/frontend/ui_design_tokens.md'
) | ForEach-Object { [void]$legacyHeadingBacklog.Add($_) }

foreach ($file in $files) {
    $lines = Get-Content -Path $file -Encoding UTF8
    $dir = Split-Path -Path $file -Parent
    $relFile = $file.Substring($repoRoot.Path.Length).TrimStart('\', '/')
    $normRelFile = $relFile.Replace('\', '/')
    $inFence = $false

    for ($i = 0; $i -lt $lines.Count; $i++) {
        $line = $lines[$i]
        $isFenceMarker = $line -match '^\s*```'

        # Check universal legacy patterns (including ASCII Box Art) across all lines
        foreach ($lp in $legacyPatterns) {
            if ($lp.Regex.IsMatch($line)) {
                $legacyHits.Add("${relFile}:$($i + 1) [$($lp.Name)]: $($line.Trim())")
            }
        }

        # Check legacy structural headings outside code blocks
        if (-not $inFence -and -not $isFenceMarker -and $legacyHeadingRegex.IsMatch($line)) {
            if ($legacyHeadingBacklog.Contains($normRelFile)) {
                $backlogHits.Add("${relFile}:$($i + 1): $($line.Trim())")
            } else {
                $legacyHits.Add("${relFile}:$($i + 1) [Legacy Level Heading in Refactored Scope]: $($line.Trim())")
            }
        }

        if ($isFenceMarker) {
            $inFence = -not $inFence
            continue
        }
        if ($inFence) {
            continue
        }

        # Check relative link targets outside code blocks
        $lineWithoutCode = $inlineCodePattern.Replace($line, '')
        foreach ($m in $linkPattern.Matches($lineWithoutCode)) {
            $rawTarget = $m.Groups[1].Value.Trim()
            if ([string]::IsNullOrWhiteSpace($rawTarget)) { continue }
            if ($rawTarget -match '^(https?://|mailto:|file://|#)') { continue }
            if ($rawTarget -match '^\{[^}]+\}$') { continue }

            $targetPart = ($rawTarget -split '#', 2)[0]
            $targetPart = ($targetPart -split '\s+', 2)[0].Trim('<', '>')
            if ([string]::IsNullOrWhiteSpace($targetPart)) { continue }

            $resolved = Join-Path $dir $targetPart
            if (-not (Test-Path $resolved)) {
                $brokenLinks.Add("${relFile}:$($i + 1) -> $rawTarget")
            }
        }
    }
}

Write-Host "Checked $($files.Count) specification Markdown files." -ForegroundColor Cyan

if ($brokenLinks.Count -gt 0) {
    Write-Host 'Broken relative links found:' -ForegroundColor Red
    $brokenLinks | ForEach-Object { Write-Host "  - $_" -ForegroundColor Red }
}

if ($legacyHits.Count -gt 0) {
    Write-Host 'Retired legacy symbols or prohibited patterns found:' -ForegroundColor Red
    $legacyHits | ForEach-Object { Write-Host "  - $_" -ForegroundColor Red }
}

if ($backlogHits.Count -gt 0) {
    $pendingFileCount = ($backlogHits | ForEach-Object { ($_ -split ':', 2)[0] } | Select-Object -Unique).Count
    Write-Host "Migration backlog tracking: $pendingFileCount files pending Phase 2/3 refactoring ($($backlogHits.Count) legacy level headings)." -ForegroundColor Yellow
}

if ($brokenLinks.Count -gt 0 -or $legacyHits.Count -gt 0) {
    exit 1
}

Write-Host 'ALL_CHECKS_PASSED (0 broken links, 0 legacy symbol hits, 0 ASCII box art, refactored scopes fully compliant).' -ForegroundColor Green
