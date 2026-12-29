# Builds Tallfred and its installer. Needs the .NET 10 SDK; the installer step also needs NSIS (makensis).
$ErrorActionPreference = 'Stop'
$version = '1.0.0'
$work = "$env:LOCALAPPDATA\tallfred-build"
$app = "$work\publish-$version"
$dotnet = "$env:LOCALAPPDATA\Microsoft\dotnet\dotnet.exe"; if (-not (Test-Path $dotnet)) { $dotnet = 'dotnet' }
$env:DOTNET_CLI_TELEMETRY_OPTOUT = 1
& $dotnet publish "$PSScriptRoot\src\Tallfred" -c Release -o $app --nologo -v q
if ($LASTEXITCODE) { throw 'The build failed.' }

$makensis = @((Get-Command makensis -ErrorAction SilentlyContinue).Source) + @(Get-ChildItem "$env:LOCALAPPDATA\electron-builder\Cache", "${env:ProgramFiles(x86)}\NSIS" -Recurse -Filter makensis.exe -ErrorAction SilentlyContinue | ForEach-Object FullName) | Where-Object { $_ } | Select-Object -First 1
if (-not $makensis) { "Built $app. Install NSIS to make the installer."; return }

# The uninstaller removes exactly what was installed, by name.
$files = Get-ChildItem $app -Recurse -File
$list = @($files | ForEach-Object { 'Delete "$INSTDIR\' + $_.FullName.Substring($app.Length + 1) + '"' }) + @(Get-ChildItem $app -Recurse -Directory | Sort-Object { $_.FullName.Length } -Descending | ForEach-Object { 'RMDir "$INSTDIR\' + $_.FullName.Substring($app.Length + 1) + '"' })
[IO.File]::WriteAllLines("$work\uninstall-files.nsh", $list)
$kb = [int](($files | Measure-Object Length -Sum).Sum / 1KB)
New-Item -ItemType Directory -Force "$PSScriptRoot\release" | Out-Null
& $makensis /V2 "/DSRC=$app" "/DOUT=$PSScriptRoot\release\Tallfred-Setup-$version.exe" "/DVERSION=$version" "/DKB=$kb" "/DLIST=$work\uninstall-files.nsh" "$PSScriptRoot\installer\tallfred.nsi"
if ($LASTEXITCODE) { throw 'The installer failed.' }
"{0} files, {1:n0} MB installed" -f $files.Count, ($kb / 1024)
Get-Item "$PSScriptRoot\release\Tallfred-Setup-$version.exe" | ForEach-Object { "{0}  {1:n1} MB" -f $_.Name, ($_.Length / 1MB) }
