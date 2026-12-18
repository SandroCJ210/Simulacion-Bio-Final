param([string]$EditorData)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
if ([string]::IsNullOrWhiteSpace($EditorData)) {
    $version = (Get-Content (Join-Path $root 'ProjectSettings/ProjectVersion.txt') -TotalCount 1).Split(':')[1].Trim()
    $EditorData = Join-Path $env:ProgramFiles "Unity/Hub/Editor/$version/Editor/Data"
}

$output = Join-Path $root ('Temp/SimulationChecks-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force -Path $output | Out-Null
$runtime = Join-Path $EditorData 'NetCoreRuntime/dotnet.exe'
$compiler = Join-Path $EditorData 'DotNetSdkRoslyn/csc.dll'
$references = @("-r:$EditorData/NetStandard/ref/2.1.0/netstandard.dll")
foreach ($module in @('CoreModule', 'PhysicsModule', 'IMGUIModule', 'SharedInternalsModule', 'TextRenderingModule')) {
    $assembly = Join-Path $EditorData "Managed/UnityEngine/UnityEngine.$module.dll"
    $references += "-r:$assembly"
    Copy-Item -LiteralPath $assembly -Destination $output
}
$sources = (Get-ChildItem (Join-Path $root 'Assets/Cardumen') -Recurse -Filter '*.cs').FullName
$program = Join-Path $output 'Checks.dll'
& $runtime $compiler -nologo -noconfig -nostdlib -langversion:9.0 -warnaserror+ -nowarn:0649 "-out:$program" $references $sources (Join-Path $PSScriptRoot 'Program.cs')
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
$framework = Get-ChildItem (Join-Path $EditorData 'NetCoreRuntime/shared/Microsoft.NETCore.App') -Directory |
    Sort-Object { [version]$_.Name } -Descending | Select-Object -First 1
@{ runtimeOptions = @{ framework = @{ name = 'Microsoft.NETCore.App'; version = $framework.Name } } } |
    ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $output 'Checks.runtimeconfig.json') -Encoding utf8
& $runtime $program
exit $LASTEXITCODE
