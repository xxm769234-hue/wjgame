$ErrorActionPreference = 'Stop'
$projectRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../..')).Path
$stagePath = (Resolve-Path -LiteralPath (Join-Path $projectRoot 'Builds/PC/20261202-PC-Server/Staging')).Path
$checksPath = Join-Path $projectRoot 'Builds/PC/20261215-PC-SelectedUiMerge/Checks'
$unityEditor = 'D:/unity work space/2022.3.62f3c1/Editor/Unity.exe'
$sourceFolder = 'Assets/_Imported/weijun-game-project/Assets/Scripts/UI'
foreach ($sourceName in @('HomePageBookLayout.cs', 'HomePageModalBackdrop.cs', 'HomePageScenePanel.cs', 'HomePageUI.cs',
    'HomePageUIAvatarApi.cs', 'HomePageUIEquipmentBreakthroughView.cs', 'HomePageUIEquipmentGrowth.cs',
    'HomePageUIEquipmentPanel.cs', 'HomePageUIFriendDialogs.cs', 'HomePageUIFriendRequests.cs', 'HomePageUIPlayerApi.cs',
    'HomePageUIPresentation.cs', 'HomePageUIReadability.cs', 'HomePageUIRoleSynthesis.cs', 'HomePageUIScenePanels.cs', 'HomePageUISocialPanels.cs')) {
    $relativeSource = Join-Path $sourceFolder $sourceName
    Copy-Item -LiteralPath (Join-Path $projectRoot $relativeSource) -Destination (Join-Path $stagePath $relativeSource) -Force
}
foreach ($check in @('Tools/pc/ValidateRoleEquipment.cs', 'Tools/pc/ValidateProfileEquipmentMoyuan.cs',
    'Tools/pc/ValidateSelectedUiMerge.cs', 'Tools/content/ValidateTaskPanelInteraction.cs')) {
    Copy-Item -LiteralPath (Join-Path $projectRoot $check) -Destination (Join-Path $stagePath ('Assets/Editor/' + (Split-Path $check -Leaf))) -Force
}
New-Item -ItemType Directory -Path $checksPath -Force | Out-Null
$profilePath = Join-Path $stagePath 'ProjectSettings/WindowsRelease.json'
$profile = Get-Content -LiteralPath $profilePath -Raw | ConvertFrom-Json
$profile.outputDirectory = Join-Path (Split-Path $checksPath -Parent) 'Player'
$profile | ConvertTo-Json -Depth 20 | Set-Content -LiteralPath $profilePath -Encoding UTF8
$steps = @(
    @{ Method = 'ValidateTaskPanelInteraction.Run'; Log = 'task-scroll.log'; Report = 'task-scroll-check.json'; Quit = $true },
    @{ Method = 'ValidateRoleEquipment.Run'; Log = 'role-equipment.log'; Report = 'role-equipment-check.json'; Quit = $false },
    @{ Method = 'ValidateProfileEquipmentMoyuan.Run'; Log = 'profile-equipment.log'; Report = 'profile-equipment-moyuan-check.json'; Quit = $false },
    @{ Method = 'ValidateGuideTargetAccess.Run'; Log = 'guide-target-access.log'; Report = 'guide-target-access-check.json'; Quit = $false },
    @{ Method = 'ValidateRewardContracts.Run'; Log = 'reward-contract.log'; Report = 'reward-contract-check.json'; Quit = $false }
)
foreach ($step in $steps) {
    $logPath = Join-Path $checksPath $step.Log
    $arguments = @('-batchmode', '-projectPath', ('"' + $stagePath + '"'), '-executeMethod', $step.Method, '-logFile', ('"' + $logPath + '"'))
    if ($step.Quit) { $arguments += '-quit' }
    Write-Output ('Running ' + $step.Method)
    $startedAt = [DateTime]::UtcNow
    $process = Start-Process -FilePath $unityEditor -ArgumentList $arguments -WindowStyle Hidden -PassThru
    $process.WaitForExit()
    if ($process.ExitCode -ne 0) { throw ($step.Method + ' failed; inspect ' + $logPath) }
    $reportPath = Join-Path $checksPath $step.Report
    if (!(Test-Path -LiteralPath $reportPath) -or (Get-Item -LiteralPath $reportPath).LastWriteTimeUtc -lt $startedAt.AddSeconds(-1)) {
        throw ($step.Method + ' did not write a fresh report; inspect ' + $logPath)
    }
    $report = Get-Content -LiteralPath $reportPath -Raw | ConvertFrom-Json
    if (!$report.passed -or $report.liveAccountActions) { throw ($step.Method + ' report failed: ' + $reportPath) }
    Write-Output ('Passed ' + $step.Method)
}
