# #378: the Game Bar widget and its helper (Atlas Broker) are no longer part of Game Atlas. Fails the build if a package
# still has their files or manifest entries, or a dll that needs the app-container C++ runtime (VCLibs), which the package
# no longer asks Windows for.
param([Parameter(Mandatory)] [string[]] $Paths)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$bannedFiles = '(^|/)GameAtlas\.(Widget|Broker)\.|XboxGameBar|^Assets/Widget/|^Widget/'
$bannedManifest = 'gameBarUIExtension', 'ms-gamebarwidget', 'windows.fullTrustProcess', 'windows.appService', 'XboxGameBar', 'Microsoft.VCLibs'
$script:found = @()
$script:packages = 0

function Read-Entry($entry) {
    $stream = $entry.Open()
    $memory = New-Object System.IO.MemoryStream
    try { $stream.CopyTo($memory); return , $memory.ToArray() } finally { $stream.Dispose(); $memory.Dispose() }
}

function Test-Archive($zip, [string] $name) {
    $manifest = $zip.Entries | Where-Object FullName -eq 'AppxManifest.xml'
    if ($manifest) {
        $script:packages++
        $text = [Text.Encoding]::UTF8.GetString((Read-Entry $manifest))
        foreach ($b in $bannedManifest) { if ($text.Contains($b)) { $script:found += "${name}: the manifest has $b" } }
    }
    foreach ($entry in $zip.Entries) {
        $path = [Uri]::UnescapeDataString($entry.FullName).Replace('\', '/')
        if ($path -match '\.(msix|appx|msixbundle|appxbundle)$') {
            $inner = New-Object System.IO.Compression.ZipArchive((New-Object System.IO.MemoryStream(, (Read-Entry $entry))))
            try { Test-Archive $inner "$name!$path" } finally { $inner.Dispose() }
        }
        elseif ($path -match $bannedFiles) { $script:found += "${name}: $path" }
        elseif ($path -match '\.(dll|exe)$' -and $manifest) {
            # An import table names its dlls in plain ASCII: vcruntime140_app.dll, msvcp140_app.dll, concrt140_app.dll.
            $ascii = [Text.Encoding]::Latin1.GetString((Read-Entry $entry))
            if ($ascii.IndexOf('140_app.dll', [StringComparison]::OrdinalIgnoreCase) -ge 0) { $script:found += "${name}: $path needs VCLibs" }
        }
    }
}

foreach ($file in Get-ChildItem $Paths -Recurse -File -Include *.msix, *.msixbundle, *.msixupload) {
    $zip = [System.IO.Compression.ZipFile]::OpenRead($file.FullName)
    try { Test-Archive $zip $file.Name } finally { $zip.Dispose() }
}
if ($script:packages -eq 0) { throw 'No package to check' }
if ($script:found) {
    $script:found | ForEach-Object { Write-Host "::error::$_" }
    throw 'The Game Bar widget is still in the package (#378)'
}
Write-Host "No Game Bar widget in $($script:packages) package(s)"
