param(
    [Parameter(Mandatory)][int]$TargetProcessId,
    [Parameter(Mandatory)][ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version,
    [Parameter(Mandatory)][ValidateSet('both','taskbar','frame','hidden')][string]$Mode,
    [ValidateRange(1,3600)][int]$WarmupSeconds = 120,
    [ValidateRange(1,86400)][int]$DurationSeconds = 300,
    [ValidateRange(1,60)][int]$SampleSeconds = 5
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$runId = 'performance-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff') + '-' + [Guid]::NewGuid().ToString('N')
$dir = Join-Path $root "artifacts\validation\$Version\$runId"
New-Item -ItemType Directory -Force -Path $dir | Out-Null
try {
Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class GarlandProcessResources {
    [DllImport("user32.dll", SetLastError = true)] public static extern uint GetGuiResources(IntPtr process, uint flags);
    private delegate bool EnumCallback(IntPtr hwnd, IntPtr data);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool EnumWindows(EnumCallback callback, IntPtr data);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    public static int CountWindows(uint expectedPid) {
        int count = 0;
        if (!EnumWindows((hwnd, data) => { GetWindowThreadProcessId(hwnd, out uint pid); if (pid == expectedPid) count++; return true; }, IntPtr.Zero)) return -1;
        return count;
    }
}
'@
$process = Get-Process -Id $TargetProcessId -ErrorAction Stop
$startTime = $process.StartTime.ToUniversalTime()
$exePath = $process.Path
if ([string]::IsNullOrWhiteSpace($exePath) -or -not (Test-Path -LiteralPath $exePath)) { throw 'Cannot identify the target executable.' }
if ([IO.Path]::GetFileName($exePath) -ne 'GarlandForWindows.exe') { throw 'Target is not GarlandForWindows.exe.' }
$fileVersion = [version](Get-Item -LiteralPath $exePath).VersionInfo.FileVersion
if ("$($fileVersion.Major).$($fileVersion.Minor).$($fileVersion.Build)" -ne $Version) { throw 'Target executable version does not match the requested version.' }
$exeHash = (Get-FileHash -LiteralPath $exePath -Algorithm SHA256).Hash
$dllPath = Join-Path (Split-Path -Parent $exePath) 'GarlandForWindows.dll'
if (-not (Test-Path -LiteralPath $dllPath)) { throw 'Cannot identify GarlandForWindows.dll.' }
$dllHash = (Get-FileHash -LiteralPath $dllPath -Algorithm SHA256).Hash
} catch {
    [ordered]@{ runId=$runId; status='FAIL'; phase='preflight'; error=$_.Exception.Message; version=$Version; mode=$Mode; processId=$TargetProcessId; acceptance='NOT_RUN' } | ConvertTo-Json | Set-Content -Encoding utf8 -LiteralPath (Join-Path $dir 'summary.json')
    Write-Error "Performance measurement preflight failed: $($_.Exception.Message)" -ErrorAction Continue
    exit 1
}
$clock = [Diagnostics.Stopwatch]::StartNew()
$samples = [Collections.Generic.List[object]]::new()
$lastCpu = $null; $lastTime = $null; $status = 'PASS'; $problem = $null
$counterPath = Join-Path $root 'artifacts\tools\dotnet-counters.exe'
$counterProcess = $null; $counterStatus = 'NOT_RUN'; $counterError = $null; $counterAttempted = $false
try {
    Start-Sleep -Seconds $WarmupSeconds
    $end = $clock.Elapsed.TotalSeconds + $DurationSeconds
    while ($true) {
        $process.Refresh()
        if ($process.HasExited -or $process.Path -ne $exePath -or $process.StartTime.ToUniversalTime() -ne $startTime) { throw 'Target process exited or identity changed.' }
        $elapsed = $clock.Elapsed.TotalSeconds
        $cpu = $process.TotalProcessorTime.TotalSeconds
        if ($elapsed -ge $WarmupSeconds -and -not $counterAttempted) {
            $counterAttempted = $true
            if (Test-Path -LiteralPath $counterPath) {
                try {
                    $info = [Diagnostics.ProcessStartInfo]::new($counterPath)
                    $info.UseShellExecute = $false; $info.CreateNoWindow = $true; $info.RedirectStandardOutput = $true; $info.RedirectStandardError = $true
                    $duration = [TimeSpan]::FromSeconds($DurationSeconds).ToString("d\:hh\:mm\:ss")
                    foreach ($arg in @('collect','--process-id',"$TargetProcessId",'--counters','System.Runtime','--refresh-interval',"$SampleSeconds",'--duration',$duration,'--format','csv','--output',(Join-Path $dir 'runtime-counters.csv'))) { $info.ArgumentList.Add($arg) }
                    $counterProcess = [Diagnostics.Process]::Start($info)
                    if ($null -eq $counterProcess) { throw 'Could not start dotnet-counters.' }
                    $counterOut = $counterProcess.StandardOutput.ReadToEndAsync(); $counterErr = $counterProcess.StandardError.ReadToEndAsync()
                    $counterStatus = 'RUNNING'
                } catch { $counterStatus = 'FAIL'; $counterError = $_.Exception.Message }
            }
        }
        if ($null -ne $lastCpu -and $elapsed -ge $WarmupSeconds) {
            $cpuPercent = 100.0 * ($cpu - $lastCpu) / ($elapsed - $lastTime) / [Environment]::ProcessorCount
            $hwndCount = [GarlandProcessResources]::CountWindows([uint32]$TargetProcessId)
            if ($hwndCount -lt 0) { throw 'Could not enumerate top-level windows.' }
            $samples.Add([pscustomobject]@{ elapsedSeconds=[math]::Round($elapsed,3); cpuPercent=[math]::Round($cpuPercent,3); workingSet=$process.WorkingSet64; privateBytes=$process.PrivateMemorySize64; handles=$process.HandleCount; hwndCount=$hwndCount; gdi=[GarlandProcessResources]::GetGuiResources($process.Handle,0); user=[GarlandProcessResources]::GetGuiResources($process.Handle,1) })
        }
        $lastCpu = $cpu; $lastTime = $elapsed
        if ($elapsed -ge $end) { break }
        Start-Sleep -Seconds ([math]::Min($SampleSeconds, $end - $elapsed))
    }
    if ((Get-FileHash -LiteralPath $exePath).Hash -ne $exeHash -or (Get-FileHash -LiteralPath $dllPath).Hash -ne $dllHash) { throw "Target files changed." }
    if ($samples.Count -eq 0) { throw 'No measurements were collected.' }
} catch { $status = 'FAIL'; $problem = $_.Exception.Message }
if ($null -ne $counterProcess) {
    try {
        if (-not $counterProcess.WaitForExit(10000)) { $counterProcess.Kill(); $counterProcess.WaitForExit(); throw 'dotnet-counters did not stop on time.' }
        [IO.File]::WriteAllText((Join-Path $dir 'counters-stdout.txt'), $counterOut.GetAwaiter().GetResult())
        [IO.File]::WriteAllText((Join-Path $dir 'counters-stderr.txt'), $counterErr.GetAwaiter().GetResult())
        $counterFile = Join-Path $dir 'runtime-counters.csv'
        if ($counterProcess.ExitCode -ne 0 -or -not (Test-Path -LiteralPath $counterFile)) { throw 'dotnet-counters failed or did not produce output.' }
        $counterText = Get-Content -Raw -LiteralPath $counterFile
        if ($counterText -notmatch 'dotnet\.gc\.collections' -or $counterText -notmatch 'dotnet\.gc\.heap\.total_allocated') { throw 'Required GC or allocation counters are missing.' }
        $counterStatus = 'PASS'
    } catch { $counterStatus = 'FAIL'; $counterError = $_.Exception.Message }
    finally { $counterProcess.Dispose() }
}
$samples | Export-Csv -Encoding utf8 -LiteralPath (Join-Path $dir 'samples.csv')
$summary = [ordered]@{ runId=$runId; status=$status; error=$problem; version=$Version; mode=$Mode; modeEvidence='operator-declared'; processId=$TargetProcessId; processStartUtc=$startTime.ToString('o'); executable=$exePath; exeSha256=$exeHash; dllSha256=$dllHash; warmupSeconds=$WarmupSeconds; durationSeconds=$DurationSeconds; sampleSeconds=$SampleSeconds; sampleCount=$samples.Count; normalizedCpuLogicalProcessors=[Environment]::ProcessorCount; runtimeCounters=$counterStatus; runtimeCounterError=$counterError; acceptance='NOT_RUN'; notes='PASS only means process sampling succeeded. Runtime counter status is separate. Only top-level HWNDs are counted; environment configuration requires separate documentation.' }
$summary | ConvertTo-Json -Depth 4 | Set-Content -Encoding utf8 -LiteralPath (Join-Path $dir 'summary.json')
Write-Output "RUN $runId status=$status samples=$($samples.Count) directory=$dir"
if ($status -ne 'PASS') { exit 1 }
exit 0
