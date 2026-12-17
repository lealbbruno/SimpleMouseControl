# Builds SimpleMouseControl.exe into the app folder, using the compiler that ships with Windows.
# Usage: powershell -ExecutionPolicy Bypass -File build.ps1
$ErrorActionPreference = 'Stop'
$src = Join-Path $PSScriptRoot 'src'
$app = Join-Path $PSScriptRoot 'app'
New-Item -ItemType Directory -Force $app | Out-Null
$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"

# the WebView2 DLLs (and their license) come from Microsoft's official package, if not in the folder yet
$version = '1.0.4402.50'
$dlls = @{
    'Microsoft.Web.WebView2.Core.dll'     = 'lib/net462/Microsoft.Web.WebView2.Core.dll'
    'Microsoft.Web.WebView2.WinForms.dll' = 'lib/net462/Microsoft.Web.WebView2.WinForms.dll'
    'WebView2-LICENSE.txt'                = 'LICENSE.txt'
    'WebView2Loader.dll'                  = 'runtimes/win-x64/native/WebView2Loader.dll'
}
$missing = @($dlls.Keys | Where-Object { -not (Test-Path "$app\$_") })
if ($missing.Count) {
    Write-Host "Downloading WebView2 $version..."
    [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
    $ProgressPreference = 'SilentlyContinue'
    $package = Join-Path $env:TEMP "webview2-$([guid]::NewGuid()).zip"
    Invoke-WebRequest "https://api.nuget.org/v3-flatcontainer/microsoft.web.webview2/$version/microsoft.web.webview2.$version.nupkg" -OutFile $package -UseBasicParsing
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zip = [IO.Compression.ZipFile]::OpenRead($package)
    try {
        foreach ($name in $missing) {
            $entry = $zip.GetEntry($dlls[$name])
            if (-not $entry) { throw "$name not found in the package" }
            [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, "$app\$name")
        }
    }
    finally { $zip.Dispose(); Remove-Item $package }
}

& "$fw\csc.exe" /nologo /target:winexe /platform:x64 /codepage:65001 /out:"$app\SimpleMouseControl.exe" `
    "/resource:$src\mouse.html,mouse.html" "/resource:$src\icon.ico,icon.ico" "/win32icon:$src\icon.ico" `
    /r:"$app\Microsoft.Web.WebView2.Core.dll" /r:"$app\Microsoft.Web.WebView2.WinForms.dll" `
    /r:"$fw\System.Runtime.dll" /r:"$fw\System.Runtime.WindowsRuntime.dll" `
    /r:"$env:WINDIR\System32\WinMetadata\Windows.Devices.winmd" /r:"$env:WINDIR\System32\WinMetadata\Windows.Foundation.winmd" /r:"$env:WINDIR\System32\WinMetadata\Windows.Media.winmd" /r:"$env:WINDIR\System32\WinMetadata\Windows.Storage.winmd" `
    /r:System.Web.Extensions.dll /r:Microsoft.CSharp.dll /r:System.Core.dll `
    "$src\SimpleMouseControl.cs"
exit $LASTEXITCODE
