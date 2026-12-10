[CmdletBinding()]
param([switch]$NoStartup, [switch]$NoLaunch)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Speech
$speech = [System.Speech.Recognition.SpeechRecognitionEngine].Assembly.Location
$compiler = Join-Path ([System.Runtime.InteropServices.RuntimeEnvironment]::GetRuntimeDirectory()) 'csc.exe'
$install = Join-Path $env:LOCALAPPDATA 'JarvisWindows'
$app = Join-Path $install 'Jarvis.exe'
New-Item -ItemType Directory -Force -Path $install | Out-Null
$config = Join-Path $install 'config.xml'
if (!(Test-Path -LiteralPath $config)) { Copy-Item "$PSScriptRoot\config.example.xml" $config }
$temp = Join-Path $install ("build-" + [guid]::NewGuid() + ".exe")
try {
    & $compiler /nologo /target:winexe "/out:$temp" "/reference:$speech" /reference:System.Xml.Linq.dll /reference:System.Windows.Forms.dll /reference:System.Drawing.dll "$PSScriptRoot\Jarvis.cs"
    if ($LASTEXITCODE -ne 0) { throw 'Compilation failed.' }
    if ((Start-Process $temp -ArgumentList '--check' -Wait -PassThru).ExitCode -ne 0) {
        throw "Check the site URLs, unique spoken names and international numbers in $config."
    }
    $running = Get-Process -Name Jarvis -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $app }
    foreach ($instance in $running) {
        Write-Host 'Closing the installed Jarvis for this update...'
        if (!$instance.HasExited) {
            Stop-Process -InputObject $instance
            if (!$instance.WaitForExit(10000)) { throw 'Exit Jarvis from the tray, then run Install.cmd again.' }
        }
    }
    try {
        Copy-Item -LiteralPath $temp -Destination $app -Force
    } catch [System.IO.IOException] {
        throw "Windows could not replace $app. Close any program using it and retry. $($_.Exception.Message)"
    }
} finally {
    if (Test-Path -LiteralPath $temp) { Remove-Item -LiteralPath $temp }
}
$shell = New-Object -ComObject WScript.Shell
$shortcut = Join-Path ([Environment]::GetFolderPath('Startup')) 'Jarvis Voice Assistant.lnk'
if ($NoStartup) {
    if (Test-Path -LiteralPath $shortcut) { Remove-Item -LiteralPath $shortcut }
} else {
    $link = $shell.CreateShortcut($shortcut)
    $link.TargetPath = $app
    $link.WorkingDirectory = $install
    $link.Save()
}
if (!$NoLaunch) { Start-Process $app }
Write-Host "Installed $app"
