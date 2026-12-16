param([switch]$Build)
$ErrorActionPreference = 'Stop'
$projectRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../..')).Path
$stagePath = (Resolve-Path -LiteralPath (Join-Path $projectRoot 'Builds/PC/20261202-PC-Server/Staging')).Path
$checksPath = (Resolve-Path -LiteralPath (Join-Path $projectRoot 'Builds/PC/20261215-PC-OnboardingV198/Checks')).Path
$unityEditor = 'D:/unity work space/2022.3.62f3c1/Editor/Unity.exe'
$steps = @(
    @{ Method = 'ValidateGuideTargetAccess.Run'; Log = 'guide-target-access.log'; Report = 'guide-target-access-check.json'; Quit = $false },
    @{ Method = 'ValidateSupplyGuide.Run'; Log = 'supply-guide.log'; Report = 'supply-guide-check.json'; Quit = $true },
    @{ Method = 'ValidateOnboardingBattle.Run'; Log = 'onboarding-battle.log'; Report = 'onboarding-battle-check.json'; Quit = $true },
    @{ Method = 'ValidateSettlementGuidePolish.Run'; Log = 'settlement-guide-polish.log'; Report = 'settlement-guide-polish-check.json'; Quit = $false },
    @{ Method = 'ValidateRewardContracts.Run'; Log = 'reward-contract.log'; Report = 'reward-contract-check.json'; Quit = $false }
)
if ($Build) { $steps += @{ Method = 'WindowsServerBuild.BuildValidated'; Log = 'build.log'; Quit = $true } }
foreach ($step in $steps) {
    $logPath = Join-Path $checksPath $step.Log
    $unityArguments = @('-batchmode', '-projectPath', ('"' + $stagePath + '"'), '-executeMethod', $step.Method, '-logFile', ('"' + $logPath + '"'))
    if ($step.Quit) { $unityArguments += '-quit' }
    Write-Output ('Running ' + $step.Method)
    $startedAt = [DateTime]::UtcNow
    $process = Start-Process -FilePath $unityEditor -ArgumentList $unityArguments -WindowStyle Hidden -PassThru
    $process.WaitForExit()
    if ($process.ExitCode -ne 0) { throw ($step.Method + ' failed; inspect ' + $logPath) }
    if ($step.Report) {
        $reportPath = Join-Path $checksPath $step.Report
        if (!(Test-Path -LiteralPath $reportPath) -or (Get-Item -LiteralPath $reportPath).LastWriteTimeUtc -lt $startedAt.AddSeconds(-1)) {
            throw ($step.Method + ' did not write a fresh report; inspect ' + $logPath)
        }
        $report = Get-Content -LiteralPath $reportPath -Raw | ConvertFrom-Json
        if (!$report.passed -or $report.liveAccountActions) { throw ($step.Method + ' report failed: ' + $reportPath) }
    }
    Write-Output ('Passed ' + $step.Method)
}
