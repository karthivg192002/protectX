# Installs the agent on Windows as a service. Run in an elevated PowerShell in the unpacked folder:
#   .\install.ps1 -Server https://protectz.example.com -Allow C:\inetpub\wwwroot[, more folders]
# The folders are the only ones that protectZ may ask to monitor. The token is asked for.
#Requires -RunAsAdministrator
param([Parameter(Mandatory)][uri]$Server, [Parameter(Mandatory)][string[]]$Allow)
$ErrorActionPreference = 'Stop'
$service = 'protectZ agent'
$account = "NT SERVICE\$service"   # A virtual account without rights of its own.
$program = Join-Path $env:ProgramFiles 'protectZ'
$settings = Join-Path $env:ProgramData 'protectZ'
$data = Join-Path $settings 'data'
foreach ($folder in $Allow) { if (-not (Test-Path $folder -PathType Container)) { throw "No such folder: $folder" } }

if (Get-Service $service -ErrorAction SilentlyContinue) { Stop-Service $service }
New-Item -ItemType Directory -Force $program, $data | Out-Null
Copy-Item (Join-Path $PSScriptRoot 'protectZ.agent.exe') $program -Force
$exe = Join-Path $program 'protectZ.agent.exe'
if (-not (Get-Service $service -ErrorAction SilentlyContinue)) {
    sc.exe create $service binPath= "`"$exe`" run" start= delayed-auto obj= $account | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'The service could not be created.' }
    sc.exe failure $service reset= 86400 actions= restart/30000/restart/60000/restart/300000 | Out-Null
}
# Administrators and the service only. The service may read its settings and write its data.
icacls $settings /inheritance:r /grant '*S-1-5-32-544:(OI)(CI)F' '*S-1-5-18:(OI)(CI)F' "${account}:(OI)(CI)RX" | Out-Null
icacls $data /grant "${account}:(OI)(CI)M" | Out-Null
$arguments = @('enrol', '--server', $Server) + ($Allow | ForEach-Object { '--allow', $_ })
& $exe @arguments
if ($LASTEXITCODE -ne 0) { throw 'The agent is not enrolled.' }
foreach ($folder in $Allow) { icacls $folder /grant "${account}:(OI)(CI)RX" | Out-Null }
Start-Service $service
Get-Service $service
