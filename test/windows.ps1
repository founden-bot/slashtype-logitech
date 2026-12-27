# Runs on GitHub's Windows: installs Logi Options+ the quiet way, puts the plugin into Logitech's own service and has
# it type into Notepad. The copy tried here has the test door (src/TestDoor.cs), since no Logitech device is plugged in.
$ErrorActionPreference = 'Continue'; New-Item -ItemType Directory -Force out | Out-Null
$script:wrong = 0
function Say($t) { "$(Get-Date -Format HH:mm:ss) $t" | Tee-Object -Append out/log.txt }
function Check($what, $got, $want) { if ($got -ceq $want) { Say "RIGHT $what" } else { $script:wrong++; Say "WRONG $what : [$got] instead of [$want]" } }
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Add-Type 'using System; using System.Runtime.InteropServices; public static class W { [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h); [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow(); [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int n); }'
function Shot($n) { $b = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds; $i = New-Object System.Drawing.Bitmap $b.Width, $b.Height; $g = [System.Drawing.Graphics]::FromImage($i); try { $g.CopyFromScreen(0, 0, 0, 0, $i.Size); $i.Save("$PWD/out/$n.png") } catch { Say "no picture $n" } }
$door = "$HOME/text-snippets-test"
function Press($t) { $n = [guid]::NewGuid().ToString('N'); [IO.File]::WriteAllText("$door/$n.tmp", $t); [IO.File]::Move("$door/$n.tmp", "$door/$n.press") }
# Logitech's service runs on Microsoft's .NET desktop runtime, which a rented Windows does not have; the installer starts the service, so it comes first.
Invoke-WebRequest 'https://dot.net/v1/dotnet-install.ps1' -OutFile "$env:RUNNER_TEMP/dotnet-install.ps1"
& "$env:RUNNER_TEMP/dotnet-install.ps1" -Runtime windowsdesktop -Channel 10.0 -InstallDir "$env:ProgramFiles\dotnet" -NoPath | Out-Null
$installer = "$env:RUNNER_TEMP/options.exe"
Invoke-WebRequest 'https://download01.logi.com/web/ftp/pub/techsupport/optionsplus/logioptionsplus_installer.exe' -OutFile $installer
$p = Start-Process $installer '/quiet /analytics No /flow No /sso No /update No /dfu No /backlight No' -PassThru
$service = "$env:ProgramFiles\Logi\LogiPluginService\LogiPluginService.exe"
for ($i = 0; $i -lt 100 -and !(Test-Path $service); $i++) { Start-Sleep 3 }
$p.WaitForExit(200000) | Out-Null
# The installer ends before its files are all there: until the service's own list of what it runs on is, it cannot start.
$runsOn = "$env:ProgramFiles\Logi\LogiPluginService\LogiPluginService.runtimeconfig.json"
for ($i = 0; $i -lt 50 -and !(Test-Path $runsOn); $i++) { Start-Sleep 3 }
Start-Sleep 5
Say "Options+ installer ended: $($p.HasExited) $($p.ExitCode); service there: $(Test-Path $service) $((Get-Item $service -ErrorAction Ignore).VersionInfo.FileVersion)"
$plugins = "$env:LOCALAPPDATA\Logi\LogiPluginService\Plugins"; New-Item -ItemType Directory -Force $plugins | Out-Null
Set-Content "$plugins\TextSnippetsPlugin.link" "$PWD\bin\Release\"
Get-Process LogiPluginService* -ErrorAction Ignore | Stop-Process -Force; Start-Sleep 1
Say "it runs on: $((Get-Content $runsOn -Raw -ErrorAction Ignore) -replace '\s+', ' '); there are: $((Get-ChildItem "$env:ProgramFiles\dotnet\shared\*" -Directory -ErrorAction Ignore | Get-ChildItem -Directory | ForEach-Object { "$($_.Parent.Name) $($_.Name)" }) -join ', ')"
Remove-Item Env:DOTNET_ROOT -ErrorAction Ignore
Start-Process $service
for ($i = 0; $i -lt 60 -and !(Test-Path "$door/loaded.log"); $i++) { Start-Sleep 1 }
if (!(Test-Path "$door/loaded.log")) { # why not
  Get-CimInstance Win32_Process -Filter "Name like 'Logi%'" | ForEach-Object { Say "$($_.Name) session $($_.SessionId) $((Invoke-CimMethod $_ GetOwner).User) $($_.CommandLine)" }
  Say "me: $env:USERNAME session $((Get-Process -Id $PID).SessionId)"
  Get-ChildItem "$env:LOCALAPPDATA\Logi", "$env:ProgramData\Logi", "$env:APPDATA\Logi" -Recurse -Depth 4 -ErrorAction Ignore | Select-Object -First 40 | ForEach-Object { Say $_.FullName }
  Get-WinEvent -FilterHashtable @{ LogName = 'Application'; Level = 1, 2 } -MaxEvents 8 -ErrorAction Ignore | ForEach-Object { Say ($_.Message -replace "\s+", ' ').Substring(0, [Math]::Min(500, $_.Message.Length)) }
  Say "beside it: $((Get-ChildItem (Split-Path $service) | Select-Object -First 200 | ForEach-Object Name) -join ' ')"
  Shot screen; Copy-Item "$env:LOCALAPPDATA\Logi\LogiPluginService\Logs" out/logs -Recurse -ErrorAction Ignore
  exit 1
}
Check 'Logitech''s service loads the plugin' (Test-Path "$door/loaded.log") $true
Check 'every action is in Logitech''s list' ((Get-Content "$door/actions.log") -join ' ') 'ConnectSlashtype DisconnectSlashtype InsertSnippet InsertText OpenSnippets SaveSelection SnippetsFolder'
Get-Process | Where-Object { $_.Name -match 'logi' } | ForEach-Object { Say "running: $($_.Name)" }
function Note($name) {
  Get-Process notepad -ErrorAction Ignore | Stop-Process -Force; [IO.File]::WriteAllText("$HOME/$name.txt", '')
  $script:pad = Start-Process notepad "$HOME/$name.txt" -PassThru; $null = $script:pad.WaitForInputIdle(10000); Start-Sleep 2
  $h = (Get-Process -Id $script:pad.Id).MainWindowHandle; [W]::ShowWindow($h, 9) | Out-Null; [W]::SetForegroundWindow($h) | Out-Null; Start-Sleep 1
  if ([W]::GetForegroundWindow() -ne $h) { Say 'Notepad is not in front' }
}
function Saved($name) { [System.Windows.Forms.SendKeys]::SendWait('^s'); Start-Sleep 1; ([IO.File]::ReadAllText("$HOME/$name.txt")) -replace "`r`n", '|' }
Set-Clipboard 'WHAT I COPIED'
Note one; Press 'text|Best regards,\nAnna "teh" npm i -D'; Start-Sleep 3
Check 'a text with a line break, exactly' (Saved one) 'Best regards,|Anna "teh" npm i -D'
Check 'my own clipboard is back' (Get-Clipboard) 'WHAT I COPIED'
Note two; Press 'text|{clipboard}: {date yyyy}{cursor}!'.Replace('{date yyyy}', '{date:yyyy}'); Start-Sleep 3; [System.Windows.Forms.SendKeys]::SendWait('x'); Start-Sleep 1
Check 'the clipboard, the date and the cursor' (Saved two) "WHAT I COPIED: $(Get-Date -Format yyyy)x!"
Note three; 1..5 | ForEach-Object { Press "text|$_ " }; Start-Sleep 5
Check 'five presses without a pause' ((Saved three).Trim().Split(' ') | Sort-Object | Join-String -Separator ' ') '1 2 3 4 5'
Check 'my own clipboard is still there' (Get-Clipboard) 'WHAT I COPIED'
Note four; Press 'snippet|Thank you'; Start-Sleep 3; Shot notepad
Check 'a ready-made snippet' (Saved four) "Hi,||Thank you for your message. I'll look into it and get back to you today.||Best regards,|"
Note five; Press 'text|We ship every order within two days.'; Start-Sleep 3; [System.Windows.Forms.SendKeys]::SendWait('^a'); Start-Sleep 1; Press 'save'; Start-Sleep 3
Check 'selected text is saved under its first words' (Get-Content "$door/saved.log" -Raw) 'We ship every order within two'
Check 'its file' (Get-Content "$HOME/Text Snippets/We ship every order within two.txt" -Raw) 'We ship every order within two days.'
Check 'saving left my clipboard alone' (Get-Clipboard) 'WHAT I COPIED'
Note six; Press 'snippet|We ship every order within two'; Start-Sleep 3; Check 'and it goes in' (Saved six) 'We ship every order within two days.'
Copy-Item "$env:LOCALAPPDATA\Logi\LogiPluginService\Logs" out/logs -Recurse -ErrorAction Ignore
Say "end, $script:wrong wrong"; if ($script:wrong) { exit 1 }
