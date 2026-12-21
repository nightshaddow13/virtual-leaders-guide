<#
.SYNOPSIS
Merges origin/main into a worktree's branch, pushes it, removes the worktree, and checks the branch out in the primary checkout.

.DESCRIPTION
Run from inside the worktree to move (or pass -Worktree). Stops, changing nothing further, at the first problem:
a merge conflict, a dirty worktree, a failed push, or a primary checkout whose uncommitted changes clash with the branch.
Uncommitted changes in the primary checkout are carried across by the checkout, never discarded. Does not run tests.

.PARAMETER Worktree
Path of the worktree to move. Defaults to the current directory.

.PARAMETER SkipMerge
Skip fetching and merging origin/main.
#>
[CmdletBinding()]
param(
    [string]$Worktree = (Get-Location).Path,
    [switch]$SkipMerge
)

$ErrorActionPreference = 'Stop'

function Invoke-Git {
    param([string]$Dir, [string[]]$GitArgs)
    $previous = $ErrorActionPreference
    $ErrorActionPreference = 'Continue' # Windows PowerShell 5.1 turns git's stderr progress text into a terminating error otherwise
    $output = & git -C $Dir @GitArgs 2>&1 | ForEach-Object { "$_" }
    $ErrorActionPreference = $previous
    if ($LASTEXITCODE -ne 0) { throw "git $($GitArgs -join ' ') failed in ${Dir}:`n$output" }
    return $output
}

$worktreePath = (Resolve-Path $Worktree).Path
$primaryPath = ((Invoke-Git $worktreePath @('worktree', 'list', '--porcelain')) | Select-Object -First 1) -replace '^worktree ', ''
if ((Resolve-Path $primaryPath).Path -eq $worktreePath) { throw "$worktreePath is the primary checkout; run this from a linked worktree." }

$branch = (Invoke-Git $worktreePath @('branch', '--show-current') | Out-String).Trim()
if (-not $branch) { throw "$worktreePath has a detached HEAD; there is no branch to move." }

if (Invoke-Git $worktreePath @('status', '--porcelain')) { throw "$worktreePath has uncommitted changes; commit or stash them first." }

if (-not $SkipMerge) {
    Invoke-Git $worktreePath @('fetch', 'origin') | Out-Null
    Invoke-Git $worktreePath @('merge', 'origin/main') | Select-Object -Last 1
}

Invoke-Git $worktreePath @('push', '-u', 'origin', $branch) | Out-Null
$local = (Invoke-Git $worktreePath @('rev-parse', 'HEAD') | Out-String).Trim()
$remote = (Invoke-Git $worktreePath @('rev-parse', "origin/$branch") | Out-String).Trim()
if ($local -ne $remote) { throw "origin/$branch ($remote) does not match local HEAD ($local) after pushing." }

$primaryBranch = (Invoke-Git $primaryPath @('branch', '--show-current') | Out-String).Trim()
Set-Location $primaryPath
Invoke-Git $primaryPath @('worktree', 'remove', $worktreePath) | Out-Null
Invoke-Git $primaryPath @('checkout', $branch) | Out-Null

"Moved '$branch' ($($local.Substring(0, 7))) from $worktreePath to $primaryPath. The primary was on '$primaryBranch'. The worktree is removed."
Invoke-Git $primaryPath @('status', '--short') | Select-Object -First 10
