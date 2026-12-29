# Görsel denetimi için çıplaklık modelini indirir (87 MB, git'te tutulmaz).
# Model: Falconsai/nsfw_image_detection (Apache-2.0), int8 ONNX sürümü onnx-community/nsfw_image_detection-ONNX.
# Kullanım (backend klasöründen): powershell -File models/download-models.ps1
$ErrorActionPreference = 'Stop'
$url = 'https://huggingface.co/onnx-community/nsfw_image_detection-ONNX/resolve/main/onnx/model_quantized.onnx'
$sha256 = 'd9afb1e057104e6cc8616d174f0f6a8b8b0389c839eea7d5efa4bdf1a77efd27'
$target = Join-Path $PSScriptRoot 'nsfw/nsfw-vit-int8.onnx'

if ((Test-Path $target) -and ((Get-FileHash $target -Algorithm SHA256).Hash -eq $sha256)) {
    Write-Host "Model zaten var: $target"
    exit 0
}
New-Item -ItemType Directory -Force (Split-Path $target) | Out-Null
Write-Host "İndiriliyor: $url"
Invoke-WebRequest -Uri $url -OutFile "$target.part" -UseBasicParsing
$hash = (Get-FileHash "$target.part" -Algorithm SHA256).Hash
if ($hash -ne $sha256) {
    Remove-Item "$target.part"
    throw "SHA-256 uyuşmuyor: $hash"
}
Move-Item -Force "$target.part" $target
Write-Host "Hazır: $target"
