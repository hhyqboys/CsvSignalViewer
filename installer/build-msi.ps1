param(
    [string]$Configuration = "Release",
    [string]$Version = "1.0.0"
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$outDir = Join-Path $PSScriptRoot "Output"

# 优先用 WiX 5（免 OSMF 授权登记）；本机 WiX 7 需要额外接受 OSMF EULA，脚本不自动接受
$wix5 = Join-Path $env:USERPROFILE ".dotnet\tools\wix.exe"
if (Test-Path $wix5) {
    $wixExe = $wix5
}
else {
    $wixExe = "wix"
}

Write-Host "[1/3] 编译程序 ($Configuration)"
dotnet build (Join-Path $root "CsvSignalViewer.csproj") -c $Configuration

Write-Host "[2/3] 生成 MSI（$(& $wixExe --version)）"
New-Item -ItemType Directory -Force -Path $outDir | Out-Null

$wxs = Join-Path $PSScriptRoot "Product.wxs"
$msi = Join-Path $outDir "CsvSignalViewer-$Version-x64.msi"

# Product.wxs 里的 Source 是相对 installer 目录写的，必须在该目录下执行
Push-Location $PSScriptRoot
try {
    & $wixExe build $wxs `
        -arch x64 `
        -d "ProductVersion=$Version" `
        -out $msi
}
finally {
    Pop-Location
}

if (-not (Test-Path $msi)) {
    throw "MSI 未生成：$msi"
}

Write-Host "[3/3] 完成：$msi"
