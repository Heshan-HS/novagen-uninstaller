# Builds and runs the safety tests. It needs no administrator rights and touches only what it creates.
$ErrorActionPreference = 'Stop'
$src = Split-Path -Parent $PSScriptRoot
$exe = Join-Path ([IO.Path]::GetTempPath()) 'NovaGenSafetyTests.exe'
& "$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /platform:x64 "/out:$exe" /r:System.ServiceProcess.dll /r:System.Drawing.dll /r:System.Management.dll "$PSScriptRoot\SafetyTests.cs" "$src\Services\*.cs" "$src\Models\*.cs"
if ($LASTEXITCODE -ne 0) { exit 1 }
& $exe
$code = $LASTEXITCODE
Remove-Item -LiteralPath $exe
exit $code
