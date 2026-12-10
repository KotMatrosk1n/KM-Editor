# SPDX-License-Identifier: GPL-3.0-only
[CmdletBinding()]
param([string]$LlvmBin = $env:KM_LLVM_BIN)
$ErrorActionPreference = 'Stop'
$runtimeRoot = $PSScriptRoot
$sharedRoot = Join-Path $runtimeRoot '../km-native-settings'
$outputRoot = Join-Path $runtimeRoot 'out'
$repository = (Resolve-Path (Join-Path $runtimeRoot '../..')).Path
New-Item -ItemType Directory -Force -Path $outputRoot | Out-Null
# Use the editor's exact Held Item Chance padding reservations in the guest guard.
$layouts = Get-Content -Raw (Join-Path $repository 'src/KM.SwSh/HeldItemChance/SwShHeldItemChancePatcher.Layouts.cs')
$header = foreach ($edition in @('Sword', 'Shield')) {
    $layout = [regex]::Match($layouts, ('(?s)new\(ProjectGame\.' + $edition + ', \[(.*?)\], \[(.*?)\]\)'))
    if (!$layout.Success) { throw "Missing Held Item Chance layout for $edition." }
    $padding = @{}
    foreach ($span in [regex]::Matches($layout.Groups[1].Value, 'new\(0x([0-9A-F]+), Convert.FromHexString\("([0-9A-F]+)"\), Convert.FromHexString\("([0-9A-F]+)"\)\)')) {
        $offset = [Convert]::ToUInt32($span.Groups[1].Value, 16)
        if ($offset -lt 0xFE0000 -or $offset -ge 0x1020000) { continue }
        if ($span.Groups[2].Value -ne ('0' * 24) -or $span.Groups[3].Value.Length -ne 24) {
            throw "Unexpected Held Item Chance padding at $offset."
        }
        $hook = [regex]::Matches($span.Groups[3].Value, '..') | ForEach-Object { '0x' + $_.Value }
        $padding.Add($offset, ('{ ' + ($hook -join ', ') + ' }'))
    }
    if (!$padding.Count) { throw "Missing Held Item Chance hooks for $edition." }
    foreach ($slot in [regex]::Matches($layout.Groups[2].Value, '0x([0-9A-F]+)')) {
        $offset = [Convert]::ToUInt32($slot.Groups[1].Value, 16)
        if ($offset -ge 0xFE0000 -and $offset -lt 0x1020000) { $padding.Add($offset, '{}') }
    }
    "constexpr ReceiverPadding ${edition}Padding[] = {"
    $previousEnd = 0xFE0000
    foreach ($offset in ($padding.Keys | Sort-Object)) {
        if ($offset -lt $previousEnd -or $offset + 12 -gt 0x1020000) { throw "Invalid receiver padding at $offset." }
        "    { 0x$($offset.ToString('X')), $($padding[$offset]) },"
        $previousEnd = $offset + 12
    }
    '};'
}
$header | Set-Content -Encoding ascii (Join-Path $outputRoot 'receiver_padding.hpp')
function Resolve-Tool([string]$Name) {
    $suffix = if ($env:OS -eq 'Windows_NT') { '.exe' } else { '' }
    if ($LlvmBin) { return Join-Path $LlvmBin ($Name + $suffix) }
    return (Get-Command ($Name + $suffix) -ErrorAction Stop).Source
}
$cpp = Resolve-Tool 'clang++'
$assembler = Resolve-Tool 'clang'
$linker = Resolve-Tool 'ld.lld'
$common = @('--target=aarch64-none-elf', '-march=armv8-a', '-ffreestanding', '-fPIC',
    '-fvisibility=hidden', '-ffunction-sections', '-fdata-sections', '-fno-stack-protector',
    '-fno-unwind-tables', '-fno-asynchronous-unwind-tables', '-Wall', '-Wextra', '-Werror',
    '-I', (Join-Path $sharedRoot 'include'), '-I', $outputRoot)
$cppOptions = $common + @('-std=c++20', '-fno-exceptions', '-fno-rtti', '-fno-threadsafe-statics', '-O2')
$objects = @()
foreach ($source in @((Join-Path $runtimeRoot 'runtime.cpp'), (Join-Path $sharedRoot 'src/runtime_base.cpp'),
    (Join-Path $sharedRoot 'src/svc.S'), (Join-Path $sharedRoot 'src/crt0.S'))) {
    $object = Join-Path $outputRoot (([IO.Path]::GetFileNameWithoutExtension($source)) + '.o')
    if ($source.EndsWith('.cpp')) { & $cpp @cppOptions -c $source -o $object }
    else { & $assembler @common -c $source -o $object }
    if ($LASTEXITCODE -ne 0) { throw 'Custom gift runtime compilation failed.' }
    $objects += $object
}
$elf = Join-Path $outputRoot 'km-custom-gifts.elf'
& $linker -shared --init=km_runtime_initialize --build-id=sha1 --gc-sections --no-undefined -T (Join-Path $sharedRoot 'linker.ld') @objects -o $elf
if ($LASTEXITCODE -ne 0) { throw 'Custom gift runtime linking failed.' }
$resource = Join-Path $repository 'src/KM.SwSh/Resources/km-custom-gifts.nso'
$packer = Join-Path $sharedRoot 'tools/KM.NativeSettings.Pack/KM.NativeSettings.Pack.csproj'
& dotnet run --project $packer --configuration Release -- $elf $resource
if ($LASTEXITCODE -ne 0) { throw 'Custom gift runtime packing failed.' }
& dotnet run --project $packer --configuration Release -- --verify $elf $resource
if ($LASTEXITCODE -ne 0) { throw 'Custom gift runtime verification failed.' }
