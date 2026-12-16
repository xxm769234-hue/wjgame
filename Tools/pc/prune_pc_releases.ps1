param([int]$Keep = 3, [switch]$Apply)

$ErrorActionPreference = 'Stop'
if ($Keep -lt 3) { throw 'At least three releases must be retained.' }
$deliveryRoot = (Resolve-Path -LiteralPath 'D:\ShuYuMengXing\Updates').Path.TrimEnd('\')
$buildRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..\..\Builds\PC')).Path.TrimEnd('\')
$auditRoot = Join-Path $deliveryRoot '_cleanup-records'
$releases = @(Get-ChildItem -LiteralPath $deliveryRoot -Directory | Where-Object {
    $_.Name -match '^\d{8}-PC-[A-Za-z0-9-]+$' -and (Test-Path -LiteralPath (Join-Path $_.FullName 'package-manifest.json'))
} | Sort-Object { (Get-Item -LiteralPath (Join-Path $_.FullName 'package-manifest.json')).LastWriteTimeUtc } -Descending)
if ($releases.Count -le $Keep) { Write-Output 'No obsolete PC releases.'; exit 0 }
$retained = @($releases | Select-Object -First $Keep)
$obsolete = @($releases | Select-Object -Skip $Keep)
$targets = @()
$skipped = @()
$activePaths = @(Get-CimInstance Win32_Process | Where-Object ExecutablePath | Select-Object -ExpandProperty ExecutablePath)
foreach ($release in $obsolete) {
    $manifest = Get-Content -LiteralPath (Join-Path $release.FullName 'package-manifest.json') -Raw | ConvertFrom-Json
    if ($manifest.platform -ne 'Windows x64') { throw ('Unexpected package platform: ' + $release.FullName) }
    $candidates = @([pscustomobject]@{ Path = $release.FullName; Root = $deliveryRoot; Kind = 'delivery' })
    $buildDirectory = Join-Path $buildRoot $release.Name
    $player = Join-Path $buildDirectory 'Player'
    if (Test-Path -LiteralPath $player) {
        if (-not (Test-Path -LiteralPath (Join-Path $buildDirectory 'build-report.json'))) { throw ('Missing build report: ' + $buildDirectory) }
        $candidates += [pscustomobject]@{ Path = $player; Root = $buildRoot; Kind = 'built-player' }
    }
    $inUse = @($candidates | Where-Object {
        $candidatePath = $_.Path.TrimEnd('\')
        @($activePaths | Where-Object { $_.StartsWith($candidatePath + '\', [StringComparison]::OrdinalIgnoreCase) }).Count -gt 0
    })
    if ($inUse.Count -gt 0) {
        $skipped += [pscustomobject]@{ Version = $release.Name; Reason = 'Running application'; Paths = @($inUse.Path) }
        continue
    }
    foreach ($candidate in $candidates) {
        $resolved = (Resolve-Path -LiteralPath $candidate.Path).Path.TrimEnd('\')
        $expected = if ($candidate.Kind -eq 'delivery') { Join-Path $deliveryRoot $release.Name } else { Join-Path (Join-Path $buildRoot $release.Name) 'Player' }
        if ($resolved -ne $expected -or -not $resolved.StartsWith($candidate.Root + '\', [StringComparison]::OrdinalIgnoreCase)) { throw ('Unsafe cleanup target: ' + $resolved) }
        $items = @(Get-Item -LiteralPath $resolved) + @(Get-ChildItem -LiteralPath $resolved -Recurse -Force)
        if (@($items | Where-Object { $_.Attributes -band [IO.FileAttributes]::ReparsePoint }).Count -gt 0) { throw ('Linked path in cleanup target: ' + $resolved) }
        if (@($activePaths | Where-Object { $_.StartsWith($resolved + '\', [StringComparison]::OrdinalIgnoreCase) }).Count -gt 0) { throw ('A program from this package is running: ' + $resolved) }
        $bytes = ($items | Where-Object { -not $_.PSIsContainer } | Measure-Object -Property Length -Sum).Sum
        $targets += [pscustomobject]@{ Path = $resolved; Kind = $candidate.Kind; Bytes = [long]$bytes; Removed = $false }
    }
}
$report = [ordered]@{
    Applied = [bool]$Apply
    Retained = @($retained.Name)
    ObsoleteVersions = $obsolete.Count
    PlannedBytes = [long](($targets | Measure-Object -Property Bytes -Sum).Sum)
    Preserved = @('WeChat packages', 'Unity source and assets', 'Staging build project', 'Build checks and source snapshots')
    Before = @(Get-Volume -DriveLetter C,D | Select-Object DriveLetter,SizeRemaining)
    Targets = $targets
    Skipped = $skipped
}
if ($Apply) {
    New-Item -ItemType Directory -Path $auditRoot -Force | Out-Null
    $auditPath = Join-Path $auditRoot ((Get-Date -Format 'yyyyMMdd-HHmmss') + '-pc-cleanup.json')
    $report | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $auditPath -Encoding utf8
    foreach ($target in $targets) {
        if ((Resolve-Path -LiteralPath $target.Path).Path.TrimEnd('\') -ne $target.Path) { throw ('Target changed: ' + $target.Path) }
        Remove-Item -LiteralPath $target.Path -Recurse -Force
        $target.Removed = -not (Test-Path -LiteralPath $target.Path)
        $report | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $auditPath -Encoding utf8
        if (-not $target.Removed) { throw ('Cleanup incomplete: ' + $target.Path) }
    }
    $report['After'] = @(Get-Volume -DriveLetter C,D | Select-Object DriveLetter,SizeRemaining)
    $report['RemovedBytes'] = [long](($targets | Where-Object Removed | Measure-Object -Property Bytes -Sum).Sum)
    $report | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $auditPath -Encoding utf8
    Write-Output ('Cleanup audit: ' + $auditPath)
}
$report | ConvertTo-Json -Depth 8
