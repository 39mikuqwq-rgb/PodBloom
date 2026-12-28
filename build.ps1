param([switch]$Test)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$f = "$env:windir\Microsoft.NET\Framework64\v4.0.30319"
$m = "$env:windir\System32\WinMetadata"
$refs = @("System.Runtime","System.Runtime.WindowsRuntime","System.Runtime.InteropServices.WindowsRuntime",
    "WPF\WindowsBase","WPF\PresentationCore","WPF\PresentationFramework","System.Xaml",
    "System.Windows.Forms","System.Drawing","System.Net.Http","System.Web.Extensions") | ForEach-Object { "/r:$f\$_.dll" }
$refs += @("Devices","Foundation","Storage","Networking","System","Media","ApplicationModel","UI","Security") |
    ForEach-Object { "/r:$m\Windows.$_.winmd" }
New-Item -ItemType Directory -Force dist | Out-Null
$sources = @('src\App.cs','src\Audio.cs','src\Updates.cs')
$name = 'PodBloom.exe'
if ($Test) {
    $name = 'PodBloom.Tests.exe'
    $sources += @('/define:TESTS','tests\Smoke.cs')
}
$images = Get-ChildItem assets\*.png | ForEach-Object { "/resource:assets\$($_.Name),$($_.BaseName)" }
& "$f\csc.exe" /nologo /target:winexe /platform:x64 "/out:dist\$name"  $images /resource:src\Card.xaml,card /win32icon:assets\pod.ico /optimize+ $refs $sources
if ($LASTEXITCODE -ne 0) { throw "Compilation failed" }
if ($Test) {
    Push-Location dist
    try {
        foreach ($mode in @('test','windowtest')) {
            $report = if ($mode -eq 'test') { 'check.txt' } else { 'windowcheck.txt' }
            Set-Content $report 'PENDING'
            $job = Start-Process ".\$name" -ArgumentList "/$mode" -WindowStyle Hidden -PassThru
            if (!$job.WaitForExit(20000)) { $job.Kill(); throw "$mode timed out" }
            if ((Get-Content $report -Raw).Trim() -ne 'PASS') { throw "$mode failed. See dist\$report" }
            Write-Output "$mode passed"
        }
        $report = "$name.result"
        Set-Content $report 'PENDING'
        $job = Start-Process ".\$name" -ArgumentList "/updatetest" -WindowStyle Hidden -PassThru
        if (!$job.WaitForExit(30000)) { $job.Kill(); throw 'update test timed out' }
        for ($i=0; $i -lt 60; $i++) {
            if ((Get-Content $report -Raw -ErrorAction SilentlyContinue).Trim() -eq 'PASS') { break }
            Start-Sleep -Milliseconds 100
        }
        if ($i -eq 60) { throw 'update test failed' }
        Write-Output 'update test passed'
    } finally { Pop-Location }
}
