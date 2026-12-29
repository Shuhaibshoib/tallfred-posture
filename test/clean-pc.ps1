# Installs Tallfred on a PC that has never had it, checks that it runs, and removes it again. For the build server.
# Refuses to touch a PC where Tallfred is already installed or has saved data.
$ErrorActionPreference = 'Stop'
$app = "$env:LOCALAPPDATA\Programs\Tallfred"; $data = "$env:APPDATA\Tallfred"; $key = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\Tallfred'
if ((Test-Path $app) -or (Test-Path $data)) { throw 'Tallfred is already on this PC, so this test would disturb it.' }
$setup = Get-Item "$PSScriptRoot\..\release\Tallfred-Setup-*.exe" | Select-Object -First 1
Start-Process $setup.FullName '/S' -Wait
if (-not (Test-Path "$app\Tallfred.exe")) { throw 'It did not install.' }
if (-not (Get-ItemProperty $key).DisplayVersion) { throw 'It is not listed in Windows settings.' }
$scratch = Join-Path ([IO.Path]::GetTempPath()) "tallfred-clean-$PID"; New-Item -ItemType Directory $scratch | Out-Null
'{"settings":{"mode":"timer"}}' | Set-Content "$scratch\tallfred.json"
$p = Start-Process "$app\Tallfred.exe" @('--hidden', '--data', "`"$scratch`"") -PassThru
Start-Sleep 8; if ($p.HasExited) { throw "It stopped by itself with code $($p.ExitCode)." }
Start-Process "$app\Tallfred.exe" @('--quit', '--data', "`"$scratch`"") -Wait
if (-not $p.WaitForExit(10000)) { throw 'It did not quit.' }
Get-Content "$scratch\tallfred.log"
if (Select-String -Path "$scratch\tallfred.log" -Pattern ' error ' -Quiet) { throw 'It logged an error.' }

# Now with the window, which needs the Windows App Runtime that Tallfred brings along.
$p = Start-Process "$app\Tallfred.exe" @('--data', "`"$scratch`"") -PassThru
Start-Sleep 15
$parts = @(Get-Process Tallfred -ErrorAction SilentlyContinue)
if ($parts | Where-Object MainWindowTitle -match 'could not be started') { throw 'The window could not start.' }
$xaml = @($parts | ForEach-Object { $_.Modules } | Where-Object ModuleName -eq 'Microsoft.UI.Xaml.dll')
if ($parts.Count -ne 2 -or $xaml.Count -ne 1) { throw "The window did not open ($($parts.Count) parts running)." }
if ($xaml[0].FileName -notlike "$app\*") { throw "The window uses another copy of the runtime: $($xaml[0].FileName)" }
Start-Process "$app\Tallfred.exe" @('--quit', '--data', "`"$scratch`"") -Wait
if (-not $p.WaitForExit(10000)) { throw 'It did not quit with its window open.' }
Start-Sleep 2
if (Get-Process Tallfred -ErrorAction SilentlyContinue) { throw 'The window stayed open.' }
if (Select-String -Path "$scratch\tallfred.log" -Pattern ' error ' -Quiet) { Get-Content "$scratch\tallfred.log"; throw 'It logged an error with its window open.' }
Start-Process "$app\Uninstall.exe" '/S' -Wait
for ($i = 0; $i -lt 40 -and (Test-Path $app); $i++) { Start-Sleep -Milliseconds 500 }
if ((Test-Path $app) -or (Test-Path $key)) { throw 'Something was left behind after uninstalling.' }
'Installed, ran, opened its window, quit and uninstalled cleanly.'
