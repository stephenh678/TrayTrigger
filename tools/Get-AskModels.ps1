<#
.SYNOPSIS
    Puts Smart Search's two models in .ask-model (and .ask-model\mt), where the build copies them beside TrayTrigger.exe.

.DESCRIPTION
    The files come from TrayTrigger's own GitHub releases (ask-model-2 for mdbr-leaf-ir, ask-model-mt-1 for
    mdbr-leaf-mt) and are checked against the SHA-256 values pinned in Services/Ask/AskModel.cs, the same ones the app
    checks before it loads them. A file already there with the right checksum isn't downloaded again. Any mismatch
    stops with an error, so a release is never built with models the app would refuse.

    Run by the release workflow before `dotnet publish`. To change a model: upload a new release, change the tag
    below and the checksums in AskModel.cs together.
#>
[CmdletBinding()]
param(
    [string]$Root
)

$ErrorActionPreference = 'Stop'
# Windows PowerShell 5.1 hasn't $PSScriptRoot yet while it reads param defaults.
if (-not $Root) { $Root = Split-Path -Parent $PSScriptRoot }
$base = 'https://github.com/stephenh678/TrayTrigger/releases/download'
$models = @(
    @{ Name = 'mdbr-leaf-ir'; Tag = 'ask-model-2';    Folder = '.ask-model' },
    @{ Name = 'mdbr-leaf-mt'; Tag = 'ask-model-mt-1'; Folder = '.ask-model\mt' }
)
$fileNames = @{ VocabFile = 'vocab.txt'; DenseFile = 'dense.safetensors'; ModelFile = 'model_quantized.onnx'; WeightsFile = 'model_quantized.onnx_data' }

# The pinned checksums, in the order AskModel.cs lists them: the matching model's four files, then the command model's.
$source = Get-Content -Raw (Join-Path $Root 'Services\Ask\AskModel.cs')
$pins = [regex]::Matches($source, '\((VocabFile|DenseFile|ModelFile|WeightsFile), "([0-9a-fA-F]{64})"')
if ($pins.Count -ne 8) { throw "Expected 8 pinned checksums in AskModel.cs, found $($pins.Count)." }

for ($m = 0; $m -lt $models.Count; $m++) {
    $model = $models[$m]
    $folder = Join-Path $Root $model.Folder
    New-Item -ItemType Directory -Force -Path $folder | Out-Null
    for ($f = 0; $f -lt 4; $f++) {
        $pin = $pins[$m * 4 + $f]
        $file = $fileNames[$pin.Groups[1].Value]
        $sha = $pin.Groups[2].Value
        $target = Join-Path $folder $file
        if ((Test-Path $target) -and (Get-FileHash $target -Algorithm SHA256).Hash -eq $sha) {
            Write-Host "$($model.Name) $file already here."
            continue
        }
        Write-Host "Downloading $($model.Name) $file from $($model.Tag)..."
        Invoke-WebRequest -Uri "$base/$($model.Tag)/$file" -OutFile $target -UseBasicParsing
        $got = (Get-FileHash $target -Algorithm SHA256).Hash
        if ($got -ne $sha) {
            Remove-Item $target -Force
            throw "$($model.Name) $file didn't match its pinned checksum (got $got, expected $sha)."
        }
    }
    $licence = Join-Path $folder 'LICENSE.txt'
    if (-not (Test-Path $licence)) {
        Invoke-WebRequest -Uri "$base/$($model.Tag)/LICENSE.txt" -OutFile $licence -UseBasicParsing
    }
}
Write-Host "Smart Search's models are in place and checked."
