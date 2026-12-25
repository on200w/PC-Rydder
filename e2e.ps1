$ErrorActionPreference='Stop'
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes,System.Windows.Forms,System.Drawing
mkdir bilder | Out-Null
$script:fail=0
function Ok($name,$cond){ if($cond){"OK   $name"}else{"FEIL $name";$script:fail++} }
function Shot($n){ $b=[Windows.Forms.SystemInformation]::VirtualScreen; $i=[Drawing.Bitmap]::new($b.Width,$b.Height); [Drawing.Graphics]::FromImage($i).CopyFromScreen(0,0,0,0,$i.Size); $i.Save("$pwd\bilder\$n.png") }
function Click($procId,$name,$sec=60){
  $end=(Get-Date).AddSeconds($sec)
  while((Get-Date) -lt $end){
    $w=[Windows.Automation.AutomationElement]::RootElement.FindAll('Children',[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ProcessIdProperty,$procId))
    foreach($x in $w){ $e=$x.FindAll('Descendants',[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ControlTypeProperty,[Windows.Automation.ControlType]::Button)) | ?{$_.Current.Name -eq $name -and $_.Current.IsEnabled -and -not $_.Current.IsOffscreen}
      if($e){ @($e)[0].GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke(); return $true } }
    Start-Sleep -Milliseconds 500 }
  return $false }
function Run($f,$a){ $p=Start-Process $f $a -PassThru; if(!$p.WaitForExit(120000)){Shot "heng-$([IO.Path]::GetFileName($f))"; throw "$f $a henger"}; $p.ExitCode }
$un='Software\Microsoft\Windows\CurrentVersion\Uninstall\PC-Vaktmester_is1'
$own="$env:LOCALAPPDATA\Programs\PC-Vaktmester"; $pf="$env:ProgramFiles\PC-Vaktmester"
"UAC: $((Get-ItemProperty HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System).EnableLUA)"
$srv=Start-Process python '-m http.server 8000 --bind 127.0.0.1 -d serve' -PassThru -WindowStyle Hidden
mkdir "$env:LOCALAPPDATA\PC-Vaktmester" -Force | Out-Null  # hopper over veiledningen

"--- Gammel installasjon oppdaterer seg selv som før"
Ok 'gammel installert' ((Run "gammel\PC-Vaktmester-Setup.exe" '/VERYSILENT /SUPPRESSMSGBOXES') -eq 0)
Copy-Item ut\91.0.0\PC-Vaktmester.exe "$own\PC-Vaktmester.ny.exe"
Start-Process "$own\PC-Vaktmester.ny.exe" "--oppdater 999999 `"$own\PC-Vaktmester.exe`""
for($i=0;$i -lt 60 -and (Get-ItemProperty "HKCU:\$un").DisplayVersion -ne '91.0.0';$i++){Start-Sleep 1}
Ok 'gammel fikk ny versjon' ((Get-ItemProperty "HKCU:\$un").DisplayVersion -eq '91.0.0')
Ok 'gammel er fortsatt en fil' (!(Test-Path "$own\PC-Vaktmester.dll"))
Start-Sleep 3; Get-Process PC-Vaktmester* | Stop-Process -Force; Start-Sleep 2

foreach($mode in '/ALLUSERS','/CURRENTUSER'){
  "--- Ny installasjon $mode"
  $dir= if($mode -eq '/ALLUSERS'){$pf}else{$own}; $hive= if($mode -eq '/ALLUSERS'){'HKLM:'}else{'HKCU:'}
  Ok 'installert' ((Run "ut\90.0.0\PC-Vaktmester-Setup.exe" "$mode /VERYSILENT /SUPPRESSMSGBOXES /LOG=$pwd\bilder\inst$($mode.Substring(1)).txt") -eq 0)
  Start-Sleep 5
  Ok 'startet etter stille installasjon' ([bool](Get-Process PC-Vaktmester -ea 0))
  Get-Process PC-Vaktmester -ea 0 | Stop-Process -Force; Start-Sleep 1
  Ok 'løse filer' (Test-Path "$dir\PC-Vaktmester.dll")
  if($mode -eq '/ALLUSERS'){ icacls $dir; Ok 'gammel i egen mappe står igjen uten SPAWNWND' (Test-Path "$own\PC-Vaktmester.exe") }
  Remove-Item "$env:TEMP\.net\PC-Vaktmester" -Recurse -Force -ea 0
  $p=Start-Process "$dir\PC-Vaktmester.exe" -PassThru; Start-Sleep 6
  Ok 'ingen utpakking i Temp' (!(Test-Path "$env:TEMP\.net\PC-Vaktmester"))
  $outside=$p.Modules | ?{$_.FileName -like "$env:TEMP*"}
  Ok 'ingen moduler fra Temp' (!$outside)
  Ok 'oppdateringsknapp' (Click $p.Id 'Oppdater til 91.0.0'); Start-Sleep 1; Shot "spor$($mode.Substring(1))"
  Ok 'bekreftet' (Click $p.Id 'Oppdater')
  for($i=0;$i -lt 90 -and (Get-ItemProperty "$hive\$un").DisplayVersion -ne '91.0.0';$i++){Start-Sleep 1; if($i -eq 4){Shot "under$($mode.Substring(1))"}}
  Start-Sleep 8; Shot "etter$($mode.Substring(1))"
  Ok 'Windows viser 91.0.0' ((Get-ItemProperty "$hive\$un").DisplayVersion -eq '91.0.0')
  Ok 'programfilen er 91.0.0' ((Get-Item "$dir\PC-Vaktmester.dll").VersionInfo.FileVersion -like '91.0.0*')
  $n=Get-Process PC-Vaktmester -ea 0
  Ok 'startet igjen, én gang' (@($n).Count -eq 1 -and $n.Id -ne $p.Id -and $n.Path -eq "$dir\PC-Vaktmester.exe")
  Ok 'nedlastet fil ryddet' (!(Test-Path "$env:TEMP\PC-Vaktmester-Setup.exe"))
  $n | Stop-Process -Force; Start-Sleep 1
  [void](Run "$dir\unins000.exe" '/VERYSILENT /SUPPRESSMSGBOXES'); Start-Sleep 5
  Ok 'avinstallert, mappen er borte' (!(Test-Path $dir)); Get-ChildItem $dir -ea 0 | select -First 5
  Ok 'innstillinger beholdt' (Test-Path "$env:LOCALAPPDATA\PC-Vaktmester")
}
"--- Dialogen"
Start-Process ut\91.0.0\PC-Vaktmester-Setup.exe; Start-Sleep 8; Shot 'dialog'
"Feil: $script:fail"; if($script:fail){exit 1}
