# Windows x64, .NET Framework 4.8 and a .NET SDK. Does not install a runtime.
param([Parameter(Mandatory)][string]$OutputDir, [string]$WebViewPackage,
    [ValidatePattern('^[0-9a-fA-F]{40}$')][string]$SigningThumbprint)
$ErrorActionPreference = 'Stop'
if ($SigningThumbprint) {
    $signer = Get-ChildItem -Path Cert:\CurrentUser\My -CodeSigningCert |
        Where-Object { $_.Thumbprint -eq $SigningThumbprint -and $_.HasPrivateKey } | Select-Object -First 1
    if (!$signer -or !$signer.Verify()) { throw 'Trusted code signing certificate not found or not valid' }
}
$root = Split-Path -Parent $PSScriptRoot
$cache = [IO.Directory]::CreateDirectory($OutputDir).FullName
$source = Join-Path $root 'desktop'
$runtime = [IO.Directory]::CreateDirectory((Join-Path $cache 'runtime')).FullName
$version = '1.0.3537.50'
$expected = '5ea526bbd728adda0da4d31219267e96460494a427e4894c4e09d9f320f4b9aa'
if (!$WebViewPackage) {
    $WebViewPackage = Join-Path $cache "microsoft.web.webview2.$version.nupkg"
    if (!(Test-Path -LiteralPath $WebViewPackage)) {
        Invoke-WebRequest -UseBasicParsing -Uri "https://api.nuget.org/v3-flatcontainer/microsoft.web.webview2/$version/microsoft.web.webview2.$version.nupkg" -OutFile $WebViewPackage
    }
}
if ((Get-FileHash -LiteralPath $WebViewPackage -Algorithm SHA256).Hash -ne $expected) { throw 'WebView2 SDK hash mismatch' }
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip = [IO.Compression.ZipFile]::OpenRead((Get-Item -LiteralPath $WebViewPackage).FullName)
try {
    $files = @{
        'lib/net462/Microsoft.Web.WebView2.Core.dll' = 'Microsoft.Web.WebView2.Core.dll'
        'lib/net462/Microsoft.Web.WebView2.WinForms.dll' = 'Microsoft.Web.WebView2.WinForms.dll'
        'runtimes/win-x64/native/WebView2Loader.dll' = 'WebView2Loader.dll'
        'LICENSE.txt' = 'WebView2-LICENSE.txt'
        'NOTICE.txt' = 'WebView2-NOTICE.txt'
    }
    foreach ($path in $files.Keys) {
        [IO.Compression.ZipFileExtensions]::ExtractToFile($zip.GetEntry($path), (Join-Path $runtime $files[$path]), $true)
    }
} finally { $zip.Dispose() }
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$dotnet = (Get-Command dotnet.exe).Source
$compiler = Get-ChildItem -LiteralPath (Join-Path (Split-Path $dotnet) 'sdk') -Directory |
    Where-Object { $_.Name -match '^[0-9.]+$' } | Sort-Object { [version]$_.Name } -Descending |
    ForEach-Object { Join-Path $_.FullName 'Roslyn\bincore\csc.dll' } |
    Where-Object { Test-Path -LiteralPath $_ -PathType Leaf } | Select-Object -First 1
if (!$compiler) { throw 'Install a .NET SDK to compile the Windows launcher' }

# Bundle multiple sizes of the existing public icon. No custom portrait is a build input.
Add-Type -AssemblyName System.Drawing
$png = [Drawing.Image]::FromFile((Join-Path $root 'public\art\pugua.png'))
$ico = Join-Path $cache 'PuguaLive.ico'
$sizes = @(16, 24, 32, 48, 64, 128, 256)
$parts = [Collections.Generic.List[byte[]]]::new()
try {
    foreach ($size in $sizes) {
        $out = [Drawing.Bitmap]::new($size,$size,[Drawing.Imaging.PixelFormat]::Format32bppArgb)
        $g = [Drawing.Graphics]::FromImage($out)
        $data = [IO.MemoryStream]::new()
        try {
            $g.InterpolationMode = [Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
            $g.PixelOffsetMode = [Drawing.Drawing2D.PixelOffsetMode]::HighQuality
            $g.DrawImage($png,0,0,$size,$size)
            $out.Save($data,[Drawing.Imaging.ImageFormat]::Png)
            $parts.Add($data.ToArray())
        } finally { $g.Dispose(); $out.Dispose(); $data.Dispose() }
    }
} finally { $png.Dispose() }
$writer = [IO.BinaryWriter]::new([IO.File]::Create($ico))
try {
    $writer.Write([uint16]0); $writer.Write([uint16]1); $writer.Write([uint16]$parts.Count)
    $offset = 6 + 16 * $parts.Count
    for ($i=0; $i -lt $parts.Count; $i++) {
        $edge = [byte]($sizes[$i] % 256)
        $writer.Write($edge); $writer.Write($edge); $writer.Write([uint16]0)
        $writer.Write([uint16]1); $writer.Write([uint16]32)
        $writer.Write([int]$parts[$i].Length); $writer.Write([int]$offset)
        $offset += $parts[$i].Length
    }
    foreach ($data in $parts) { $writer.Write([byte[]]$data) }
} finally { $writer.Dispose() }

$exe = Join-Path $cache 'Launcher.exe'
$options = @('/nologo','/noconfig','/nostdlib+','/deterministic+','/platform:x64','/optimize+','/debug-','/codepage:65001',
    "/win32icon:$ico","/win32manifest:$source\app.manifest","/pathmap:$root=.")
$options += '/target:winexe'
$options += "/out:$exe"
foreach ($ref in 'mscorlib','System','System.Core','System.Drawing','System.Windows.Forms','System.Net.Http','System.Runtime.Serialization','System.Xml','Microsoft.CSharp','Microsoft.VisualBasic') {
    $options += "/reference:$framework\$ref.dll"
}
$options += @("/reference:$runtime\Microsoft.Web.WebView2.Core.dll","/reference:$runtime\Microsoft.Web.WebView2.WinForms.dll")
$options += @("$source\Launcher.cs","$source\TrayHost.cs","$source\ConsoleWindow.cs","$source\RoomRelay.cs","$source\LocalReset.cs","$source\Resources.cs")
& $dotnet $compiler @options
if ($LASTEXITCODE -ne 0) {exit $LASTEXITCODE}
if ($SigningThumbprint) {
    Set-AuthenticodeSignature -LiteralPath $exe -Certificate $signer -HashAlgorithm SHA256 -TimestampServer 'http://timestamp.digicert.com' | Out-Null
    $signature = Get-AuthenticodeSignature -LiteralPath $exe
    if ($signature.Status -ne 'Valid' -or !$signature.TimeStamperCertificate -or $signature.SignerCertificate.Thumbprint -ne $SigningThumbprint) {
        throw 'Launcher signature or timestamp validation failed'
    }
} else {
    Write-Warning 'Unsigned launcher. Supply -SigningThumbprint for an Authenticode-signed build.'
}
# Generate an unpacked MV3 extension, sharing the original chat reader and
# transport without shipping the browser toolbar popup in the room profile.
$relay = [IO.Directory]::CreateDirectory((Join-Path $cache 'room-bridge')).FullName
foreach ($file in 'rooms.js','faces.js','reader.js','worker.js') {
    Copy-Item -LiteralPath (Join-Path $root "browser-bridge\$file") -Destination $relay -Force
}
Get-ChildItem -LiteralPath "$source\room-bridge" -File | Copy-Item -Destination $relay -Force
Write-Host (Split-Path $exe -Leaf) ((Get-FileHash -LiteralPath $exe).Hash.ToLowerInvariant())
