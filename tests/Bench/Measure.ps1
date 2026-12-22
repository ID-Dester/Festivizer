param([Parameter(Mandatory)][ValidateSet('0.5.0','0.9.0','1.0.0')][string]$Version,
    [ValidateRange(1,30)][int]$Warmup=5, [ValidateRange(1,75)][int]$Duration=15,
    [ValidateRange(1,10)][int]$Repeat=3, [switch]$Gpu,
    [ValidatePattern('^[a-zA-Z0-9_-]+$')][string]$Folder="bench",
    [ValidateSet('twinkle','wave','static','hidden','colorCycle')][string[]]$Styles=@('twinkle','wave','static','hidden'))
$ErrorActionPreference='Stop'
$dir = Join-Path $PSScriptRoot "../../artifacts/$Folder/$Version"
foreach ($i in 1..$Repeat) {
    foreach ($style in $Styles) {
        $mode = if ($style -eq 'hidden') {'hidden'} else {'both'}
        $marker = Join-Path $dir "$style-$i-$([guid]::NewGuid())"
        $p = Start-Process -FilePath "$dir/GarlandForWindows.exe" -ArgumentList "$style `"$marker`"" -WindowStyle Hidden -PassThru
        try {
            for ($n=0; $n -lt 100 -and !(Test-Path $marker) -and !$p.HasExited; $n++) { Start-Sleep -Milliseconds 100 }
            if (!(Test-Path $marker)) {throw 'No benchmark window'}
            if ($Gpu) {
                Start-Sleep -Seconds $Warmup
                $data = Get-Counter "\GPU Engine(pid_$($p.Id)_*)\Utilization Percentage" -SampleInterval 1 -MaxSamples $Duration |
                    ForEach-Object CounterSamples | Where-Object { $_.Status -in 0,1 } |
                    Select-Object Timestamp,InstanceName,CookedValue
                if ($p.HasExited) {throw 'Test process exited'}
                if (!$data) {
                    "No GPU Engine samples for PID $($p.Id)" | Set-Content "$marker.gpu-unavailable.txt"
                    continue
                }
                $data | Export-Csv "$marker.gpu.csv"
                continue
            }
            $result = & "$PSScriptRoot/../Measure-ProcessResources.ps1" -TargetProcessId $p.Id -Version $Version -Mode $mode -WarmupSeconds $Warmup -DurationSeconds $Duration -SampleSeconds 1
            if ($LASTEXITCODE -ne 0) {throw 'Sampling failed'}
            "$style $i $result" | Tee-Object -Append -FilePath "$dir/runs.txt"
        } finally {
            if (Test-Path $marker) {Remove-Item -LiteralPath $marker}
            if (!$p.WaitForExit(5000) -or $p.ExitCode -ne 0) {throw 'Bench cleanup failed'}
        }
    }
}
