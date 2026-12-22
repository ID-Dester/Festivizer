param([ValidatePattern('^[a-zA-Z0-9_-]+$')][string]$Folder='final09', [ValidateSet('0.9.0','1.0.0')][string]$Version='0.9.0')
$ErrorActionPreference='Stop'
$root = Join-Path $PSScriptRoot "../../artifacts/sampler-$([guid]::NewGuid())"
New-Item -ItemType Directory -Path "$root/tests" | Out-Null
# Isolate the sampler from artifacts/tools to exercise the missing-counters path.
Copy-Item "$PSScriptRoot/../Measure-ProcessResources.ps1" "$root/tests/"
$marker = Join-Path $root 'ready'
$exe = Join-Path $PSScriptRoot "../../artifacts/$Folder/$Version/GarlandForWindows.exe"
$p = Start-Process $exe -ArgumentList "hidden `"$marker`"" -PassThru -WindowStyle Hidden
try {
    for ($i=0; $i -lt 100 -and !(Test-Path $marker) -and !$p.HasExited; $i++) { Start-Sleep -Milliseconds 100 }
    if (!(Test-Path $marker)) { throw 'No test process' }
    foreach ($v in '0.5.0',$Version) {
        & "$root/tests/Measure-ProcessResources.ps1" -TargetProcessId $p.Id -Version $v -Mode hidden -WarmupSeconds 1 -DurationSeconds 2 -SampleSeconds 1 2>&1 | Out-Null
        $code = $LASTEXITCODE
        $s = Get-Content "$root/artifacts/validation/$v/*/summary.json" -Raw | ConvertFrom-Json
        if ($v -eq '0.5.0') {
            if ($code -ne 1 -or $s.status -ne 'FAIL' -or $s.error -notlike '*version does not match*') { throw 'Version guard' }
        } elseif ($code -ne 0 -or $s.status -ne 'PASS' -or $s.runtimeCounters -ne 'NOT_RUN' -or
                  $s.sampleCount -ne 2 -or $s.processId -ne $p.Id -or $s.executable -ne $p.Path -or
                  ([datetime]$s.processStartUtc).ToUniversalTime().Ticks -ne $p.StartTime.ToUniversalTime().Ticks) { throw "Sampler mismatch exit=$code id=$($p.Id) sample=$($s.processId) path=$($p.Path -eq $s.executable) time=$(([datetime]$s.processStartUtc).ToUniversalTime().Ticks) expected=$($p.StartTime.ToUniversalTime().Ticks)" }
        "PASS $v $($s.runId) exit=$code"
    }
} finally {
    if (Test-Path $marker) { Remove-Item -LiteralPath $marker }
    if (!$p.WaitForExit(5000) -or $p.ExitCode -ne 0) { throw 'Test process cleanup' }
}
