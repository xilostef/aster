# Optional fresh install on another PC. The original installation already has Local.
$ErrorActionPreference = 'Stop'
$dest = Join-Path (Split-Path $PSScriptRoot) 'Local'
New-Item -ItemType Directory -Path $dest -Force | Out-Null
function Get-VerifiedAsset([string]$Address,[string]$Filename,[string]$Hash) {
    $path = Join-Path $dest $Filename
    $Filename = Split-Path $Filename -Leaf
    if (!(Test-Path -LiteralPath $path)) {
        curl.exe -fL --retry 4 -C - $Address -o "$path.part"
        if ($LASTEXITCODE) { throw "Download failed for $Filename" }
        if ((Get-FileHash "$path.part").Hash -ne $Hash) { throw "Unexpected hash for $Filename" }
        Rename-Item -LiteralPath "$path.part" -NewName $Filename
    } elseif ((Get-FileHash $path).Hash -ne $Hash) {
        throw "Different file already present at $path"
    }
    if ($Filename.EndsWith('.zip')) {
        tar.exe -xf $path -C $dest
        if ($LASTEXITCODE) { throw "Extraction failed for $Filename" }
    }
}
$release='https://github.com/ggml-org/llama.cpp/releases/download/b13368'
$repo='https://huggingface.co/unsloth/Qwen3.5-27B-GGUF/resolve/main'
$voice='https://huggingface.co/rhasspy/piper-voices/resolve/main/en/en_GB/northern_english_male/medium/en_GB-northern_english_male-medium.onnx'
Get-VerifiedAsset "$release/llama-b13368-bin-win-cuda-12.4-x64.zip" 'llama.zip' '3295675782A69300436556F588FC56C3BD09200C6C9A259ACA1114C0BCD56654'
Get-VerifiedAsset "$release/cudart-llama-bin-win-cuda-12.4-x64.zip" 'cudart.zip' '8C79A9B226DE4B3CACFD1F83D24F962D0773BE79F1E7B75C6AF4DED7E32AE1D6'
Get-VerifiedAsset $voice 'british.onnx' '41199D55776C142C151E018CF77BEA80CA5F01B7B834F81CD781DF5B751BF2FB'
Get-VerifiedAsset "$voice.json" 'british.onnx.json' '0159D481609238E47E31114496D004B86D7B49D1F95A81ADFB6E5FF758D99013'
python -m pip install --only-binary=:all: --target (Join-Path $dest 'speech') piper-tts==1.9.2
if ($LASTEXITCODE) { throw 'Python package installation failed' }
Get-VerifiedAsset "$repo/mmproj-F16.gguf" 'mmproj.gguf' '458bc46d8f275866fde5d88c9c554d9d462a6e8e3a028090d9850e17ab6a1217'
Get-VerifiedAsset "$repo/Qwen3.5-27B-Q4_K_M.gguf" 'vision.gguf' '84b5f7f112156d63836a01a69dc3f11a6ba63b10a23b8ca7a7efaf52d5a2d806'
# Voice input: whisper.cpp CUDA server with large-v3-turbo, and openWakeWord "Hey Jarvis" with Silero VAD.
$whisper = Join-Path $dest 'whisper'
New-Item -ItemType Directory -Path $whisper -Force | Out-Null
if (!(Test-Path (Join-Path $whisper 'whisper-server.exe'))) {
    $zip = Join-Path $dest 'whisper.zip'
    if (!(Test-Path $zip)) {
        curl.exe -fL --retry 4 -C - 'https://github.com/ggml-org/whisper.cpp/releases/download/b5907/whisper-bin-win-cuda-12.4.0-x64.zip' -o "$zip.part"
        if ($LASTEXITCODE) { throw 'Download failed for whisper.zip' }
        Rename-Item "$zip.part" 'whisper.zip'
    }
    if ((Get-FileHash $zip).Hash -ne '34F872CE724CA1FF0A4AFCA481853E5EE74250F8CB22153E499F953562846039') { throw 'Unexpected hash for whisper.zip' }
    $unpack = Join-Path $dest 'whisper-unpack'
    New-Item -ItemType Directory -Path $unpack -Force | Out-Null
    tar.exe -xf $zip -C $unpack
    if ($LASTEXITCODE) { throw 'Extraction failed for whisper.zip' }
    Get-ChildItem (Join-Path $unpack 'Release') -Exclude 'test-*' | Move-Item -Destination $whisper -Force
    Remove-Item $unpack -Recurse -Force
    Remove-Item $zip
}
Get-VerifiedAsset 'https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-large-v3-turbo-q5_0.bin' 'whisper\ggml-large-v3-turbo-q5_0.bin' '394221709CD5AD1F40C46E6031CA61BCE88931E6E088C188294C6D5A55FFA7E2'
New-Item -ItemType Directory -Path (Join-Path $dest 'wake') -Force | Out-Null
$wake = 'https://github.com/dscripka/openWakeWord/releases/download/v0.5.1'
Get-VerifiedAsset "$wake/melspectrogram.onnx" 'wake\melspectrogram.onnx' 'BA2B0E0F8B7B875369A2C89CB13360FF53BAC436F2895CCED9F479FA65EB176F'
Get-VerifiedAsset "$wake/embedding_model.onnx" 'wake\embedding_model.onnx' '70D164290C1D095D1D4EE149BC5E00543250A7316B59F31D056CFF7BD3075C1F'
Get-VerifiedAsset "$wake/hey_jarvis_v0.1.onnx" 'wake\hey_jarvis_v0.1.onnx' '94A13CFE60075B132F6A472E7E462E8123EE70861BC3FB58434A73712EE0D2CB'
Get-VerifiedAsset "$wake/silero_vad.onnx" 'wake\silero_vad.onnx' 'A35EBF52FD3CE5F1469B2A36158DBA761BC47B973EA3382B3186CA15B1F5AF28'
Write-Host 'Ready. Start Aster.exe.'
