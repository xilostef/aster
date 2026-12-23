# Runs the independent parts of the test suite at the same time. Usage: tools\test.ps1 [logic] [voice] [phrases] [desktop]
# voice and phrases share the Whisper port, so they never run together.
$batches = if ($args.Count) { , @($args) } else { @('logic', 'phrases', 'desktop'), @('voice') }
$root = Split-Path $PSScriptRoot
$started = Get-Date
$failed = 0
foreach ($parts in $batches) {
    $running = $parts | ForEach-Object {
        $process = Start-Process "$root\Aster.exe" -ArgumentList "--test results-$_.txt $_" -WorkingDirectory $root -PassThru
        $null = $process.Handle
        [pscustomobject]@{ Part = $_; Process = $process }
    }
    foreach ($r in $running) {
        if (!$r.Process.WaitForExit(170000)) { $r.Process.Kill(); "$($r.Part): TIMEOUT"; $failed++ }
        $lines = Get-Content "$root\results-$($r.Part).txt" -Encoding UTF8
        "$($r.Part): exit $($r.Process.ExitCode), $(@($lines -match '^PASS').Count) passed"
        if ($r.Process.ExitCode) { $failed++; $lines | Select-Object -Last 4 }
    }
}
"{0:n0} s" -f ((Get-Date) - $started).TotalSeconds
exit $failed
