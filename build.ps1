param([switch]$Package)

$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $compiler)) { throw 'The Windows .NET Framework C# compiler was not found.' }

Push-Location -LiteralPath $PSScriptRoot
try {
    $output = Join-Path $PSScriptRoot 'dist'
    [void][IO.Directory]::CreateDirectory($output)
    $exe = Join-Path $output 'DualScreenCursorAlignment.exe'
    & $compiler /nologo /warnaserror /target:winexe /platform:x64 /optimize+ /codepage:65001 /win32manifest:app.manifest /win32icon:app.ico "/out:$exe" /reference:System.Drawing.dll /reference:System.Windows.Forms.dll Alignment.cs Program.cs
    if ($LASTEXITCODE -ne 0) { throw "Build failed with exit code $LASTEXITCODE." }
    Get-Item -LiteralPath $exe

    if ($Package) {
        $version = [Diagnostics.FileVersionInfo]::GetVersionInfo($exe).ProductVersion
        $archiveName = "DualScreenCursorAlignment-v$version-win-x64.zip"
        $archive = Join-Path $output $archiveName
        Compress-Archive -LiteralPath @($exe, 'README.md', 'LICENSE') -DestinationPath $archive -Force
        $hash = (Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash.ToLowerInvariant()
        [IO.File]::WriteAllText("$archive.sha256", "$hash  $archiveName`n", [Text.Encoding]::ASCII)
        Get-Item -LiteralPath $archive, "$archive.sha256"
    }
}
finally {
    Pop-Location
}
