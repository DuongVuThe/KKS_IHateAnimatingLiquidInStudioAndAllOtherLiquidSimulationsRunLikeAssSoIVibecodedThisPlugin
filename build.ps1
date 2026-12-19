# Rebuilds build\stringgoo.unity3d (the shaders and the rain picture) from unity\ with Unity 5.6.2f1.
#   .\build.ps1 -unity "C:\Program Files\Unity\Hub\Editor\5.6.2f1\Editor\Unity.exe"
# Only needed after changing a shader; the built bundle is already in build\.
param([string]$unity = "C:\Program Files\Unity\Hub\Editor\5.6.2f1\Editor\Unity.exe", [string]$method = "BuildStringGoo.Bundle", [string]$out = (Join-Path $PSScriptRoot "build"))
$p = Join-Path $PSScriptRoot "unity"
$l = Join-Path $PSScriptRoot "build.log"
$a = @("-batchmode", "-projectPath", $p, "-executeMethod", $method, "-out", $out, "-logFile", $l)
if ($method -like "*.Bundle") { $a += "-quit" }
$pr = Start-Process -FilePath $unity -ArgumentList $a -PassThru -Wait
"exit $($pr.ExitCode)"
Select-String -Path $l -Pattern "STRINGGOO (BUNDLE|LOOK)|error CS|Shader error|Shader warning|Exception:" | Select-Object -First 20 | ForEach-Object { $_.Line }
