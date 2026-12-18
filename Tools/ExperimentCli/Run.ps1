# Headless A/B/C experiment batch. Example:
#   & 'Tools/ExperimentCli/Run.ps1' --run-id principal --train 300 --eval-seeds 20
# Options are listed with --help. Results go to Results/<run-id> unless --out is given.
# Set $env:UNITY_EDITOR_DATA to use a specific editor (folder .../Editor/Data).
$EditorData = $env:UNITY_EDITOR_DATA

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
if ([string]::IsNullOrWhiteSpace($EditorData)) {
    $version = (Get-Content (Join-Path $root 'ProjectSettings/ProjectVersion.txt') -TotalCount 1).Split(':')[1].Trim()
    $EditorData = Join-Path $env:ProgramFiles "Unity/Hub/Editor/$version/Editor/Data"
    if (-not (Test-Path $EditorData)) {
        # Fall back to the newest installed editor of the same major version.
        $major = $version.Split('.')[0]
        $editor = Get-ChildItem (Join-Path $env:ProgramFiles 'Unity/Hub/Editor') -Directory -Filter "$major.*" |
            Sort-Object Name -Descending | Select-Object -First 1
        if ($null -eq $editor) { throw "Unity $version not found; set UNITY_EDITOR_DATA." }
        $EditorData = Join-Path $editor.FullName 'Editor/Data'
    }
}

$output = Join-Path $root ('Temp/ExperimentCli-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force -Path $output | Out-Null
$runtime = Join-Path $EditorData 'NetCoreRuntime/dotnet.exe'
$compiler = Join-Path $EditorData 'DotNetSdkRoslyn/csc.dll'
$references = @("-r:$EditorData/NetStandard/ref/2.1.0/netstandard.dll")
foreach ($module in @('CoreModule', 'SharedInternalsModule')) {
    $assembly = Join-Path $EditorData "Managed/UnityEngine/UnityEngine.$module.dll"
    $references += "-r:$assembly"
    Copy-Item -LiteralPath $assembly -Destination $output
}
$sources = @(Get-ChildItem (Join-Path $root 'Assets/Cardumen') -Filter '*.cs').FullName
foreach ($folder in @('Simulation', 'Experiments')) {
    $sources += (Get-ChildItem (Join-Path $root "Assets/Cardumen/$folder") -Filter '*.cs').FullName
}
$program = Join-Path $output 'ExperimentCli.dll'
& $runtime $compiler -nologo -noconfig -nostdlib -optimize+ -langversion:9.0 -warnaserror+ -nowarn:0649 "-out:$program" $references $sources (Join-Path $PSScriptRoot 'Program.cs')
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
$framework = Get-ChildItem (Join-Path $EditorData 'NetCoreRuntime/shared/Microsoft.NETCore.App') -Directory |
    Sort-Object { [version]$_.Name } -Descending | Select-Object -First 1
@{ runtimeOptions = @{ framework = @{ name = 'Microsoft.NETCore.App'; version = $framework.Name } } } |
    ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $output 'ExperimentCli.runtimeconfig.json') -Encoding utf8
Push-Location $root
try { & $runtime $program @args } finally { Pop-Location }
exit $LASTEXITCODE
