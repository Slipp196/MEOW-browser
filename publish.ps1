param([switch]$FrameworkDependent)
$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    & (Join-Path $PSScriptRoot 'tools/prepare-meow-banner.ps1')
    $dotnet = Get-Command dotnet -ErrorAction SilentlyContinue
    if ($dotnet) {
        $dotnetPath = $dotnet.Source
    } else {
        $dotnetPath = Join-Path $env:LOCALAPPDATA 'HypeBrowserBuildTools\dotnet\dotnet.exe'
        if (-not (Test-Path -LiteralPath $dotnetPath)) {
            throw 'Для сборки нужен .NET 10 SDK. Готовый Hype.exe работает без установленного .NET.'
        }
    }
    $arguments = @('publish', 'native/Hype.csproj', '-c', 'Release', '-o', 'release-MEOW-v1', '-r', 'win-x64', '-p:BaseOutputPath=obj/build-meow-v1/', '-p:PublishSingleFile=true', '-p:IncludeNativeLibrariesForSelfExtract=true')
    if ($FrameworkDependent) {
        $arguments += @('--self-contained', 'false')
    } else {
        $arguments += @('--self-contained', 'true')
    }
    & $dotnetPath @arguments
    if ($LASTEXITCODE -ne 0) { throw 'Не удалось собрать приложение.' }
    foreach ($name in @('Microsoft.Web.WebView2.Core.xml', 'Microsoft.Web.WebView2.WinForms.xml')) {
        $doc = Join-Path $PSScriptRoot "release-MEOW-v1/$name"
        if (Test-Path -LiteralPath $doc) { Remove-Item -LiteralPath $doc }
    }
} finally {
    Pop-Location
}
