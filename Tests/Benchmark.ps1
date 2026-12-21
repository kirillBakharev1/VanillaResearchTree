# PowerShell 7. Run in a fresh process. Optional input: Player.log from
# -quicktest -layoutprobe -layoutsample. Only the project geometry is read.
param([string]$Log, [string]$Baseline = '26e86b2', [ValidateRange(1,1000)][int]$Runs = 15,
    [switch]$VerifyGeometry)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$before = git -C $root show "${Baseline}:Source/Layout.cs"
if ($LASTEXITCODE) { throw "Cannot read layout at $Baseline" }
$after = Get-Content "$root/Source/Layout.cs" -Raw
$driver = Get-Content "$PSScriptRoot/Standalone/Benchmark.cs" -Raw
$sample = [string[]]@()
if ($Log) {
    $sample = [string[]]@(Select-String -LiteralPath $Log -Pattern '\[LayoutSample\] (.+)' |
        ForEach-Object { $_.Matches[0].Groups[1].Value })
    if (!$sample.Length) { throw 'No layout sample in log' }
}
Add-Type -TypeDefinition ((($before -join "`n") + "`n" + $driver).Replace('namespace VanillaResearchLayout;', 'namespace Previous;')) -CompilerOptions '/optimize+'
Add-Type -TypeDefinition ($after + "`n" + $driver) -CompilerOptions '/optimize+'
foreach ($size in @(0, 200, 600, 1000)) {
    if (!$size -and !$sample.Length) { continue }
    foreach ($height in 525,798) {
        $inputRows = if (!$size) { $sample } else { $null }
        $count = if (!$size) { $sample.Length } else { $size }
        [Previous.Benchmark]::Run($Baseline,$inputRows,$count,$height,$Runs)
        [VanillaResearchLayout.Benchmark]::Run('current',$inputRows,$count,$height,$Runs)
        [VanillaResearchLayout.Benchmark]::CheckOrder($inputRows,$count,$height)
        if ($VerifyGeometry -and
            [Previous.Benchmark]::Geometry($inputRows,$count,$height) -cne
            [VanillaResearchLayout.Benchmark]::Geometry($inputRows,$count,$height)) {
            throw "Geometry changed for $count projects at height $height"
        }
    }
}
