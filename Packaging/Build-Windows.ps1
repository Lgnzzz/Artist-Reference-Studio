param(
    [string]$Output = "",
    [string]$MakeNsis = ""
)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
if (-not $Output) { $Output = Join-Path $project 'out' }
$Output = [IO.Path]::GetFullPath($Output)
$publish = Join-Path $Output 'publish'
$portable = Join-Path $Output 'portable'
New-Item -ItemType Directory -Force $Output, $portable | Out-Null
$log = Join-Path $Output 'build.log'

Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
# Compress-Archive in Windows PowerShell 5.1 writes '\' in entry names, which some tools (and CCX installs)
# read wrongly. Entries are written here one by one with '/'.
function New-Zip([string]$Source, [string]$Destination) {
    if (Test-Path $Destination) { Remove-Item $Destination -Force }
    $root = (Get-Item $Source).FullName.TrimEnd('\', '/') + [IO.Path]::DirectorySeparatorChar
    $zip = [IO.Compression.ZipFile]::Open($Destination, [IO.Compression.ZipArchiveMode]::Create)
    try {
        Get-ChildItem $Source -Recurse -File | Sort-Object FullName | ForEach-Object {
            $name = $_.FullName.Substring($root.Length).Replace('\', '/')
            [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $_.FullName, $name,
                [IO.Compression.CompressionLevel]::Optimal)
        }
    } finally { $zip.Dispose() }
}
function Get-ZipEntries([string]$Path) {
    $zip = [IO.Compression.ZipFile]::OpenRead($Path)
    try { return @($zip.Entries | ForEach-Object { $_.FullName }) } finally { $zip.Dispose() }
}
Start-Transcript -Path $log -Force | Out-Null

$code = 1
try {
    Write-Host ''
    Write-Host 'Artist Reference Studio - compilazione' -ForegroundColor Cyan
    Write-Host "Cartella progetto: $project"
    Write-Host ''

    # Requisiti: .NET SDK 10. Senza SDK il comando dotnet non esiste oppure ha solo il runtime.
    $dotnet = Get-Command dotnet -ErrorAction SilentlyContinue
    if (-not $dotnet) {
        throw ('Non trovo il comando dotnet. Installa .NET SDK 10 (x64) da https://dotnet.microsoft.com/download/dotnet/10.0 ' +
               'poi chiudi e riapri questa finestra.')
    }
    # Windows PowerShell 5.1 can turn native stderr into a terminating error under 'Stop'.
    $ErrorActionPreference = 'Continue'
    $sdks = @(& dotnet --list-sdks 2>$null)
    $ErrorActionPreference = 'Stop'
    if (-not ($sdks | Where-Object { $_ -match '^10\.' })) {
        $found = if ($sdks.Count -gt 0) { ($sdks -join '; ') } else { 'nessuno' }
        throw ("Serve .NET SDK 10, ma sono installati solo questi SDK: $found. " +
               'Scaricalo da https://dotnet.microsoft.com/download/dotnet/10.0 (SDK, non solo Runtime).')
    }
    Write-Host "OK  .NET SDK: $(($sdks | Where-Object { $_ -match '^10\.' } | Select-Object -First 1))" -ForegroundColor Green
    Write-Host '    La prima compilazione scarica i pacchetti NuGet: serve la connessione a internet.'
    Write-Host ''

    # Native libraries (SkiaSharp, WPF) stay next to the EXE instead of inside it: a bundled native library is
    # extracted to %TEMP%\.net at every start, which would make the portable app write outside its folder.
    if (Test-Path $publish) { Remove-Item $publish -Recurse -Force }
    dotnet publish (Join-Path $project 'App/ArtistReferenceStudio.csproj') -c Release -r win-x64 --self-contained true `
      -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=false `
      -p:EnableCompressionInSingleFile=true -p:DebugType=None -o $publish
    if ($LASTEXITCODE -ne 0) { throw 'Compilazione non riuscita. Il primo errore in rosso qui sopra indica la causa.' }
    # Debug symbols shipped inside NuGet packages (libSkiaSharp.pdb is about 80 MB) are not needed to run the app.
    $appFiles = @(Get-ChildItem $publish -File | Where-Object { $_.Extension -ne '.pdb' })
    if (-not ($appFiles | Where-Object { $_.Name -eq 'ArtistReferenceStudio.exe' })) { throw 'La compilazione non ha prodotto ArtistReferenceStudio.exe.' }
    if (-not ($appFiles | Where-Object { $_.Name -eq 'libSkiaSharp.dll' })) { throw 'Manca libSkiaSharp.dll accanto all''eseguibile.' }
    # The installer (ArtistReferenceStudio.nsi) installs and removes exactly these files: keep the two lists in step.
    $expected = @('ArtistReferenceStudio.exe', 'libSkiaSharp.dll', 'D3DCompiler_47_cor3.dll', 'PenImc_cor3.dll',
        'PresentationNative_cor3.dll', 'vcruntime140_cor3.dll', 'wpfgfx_cor3.dll')
    $unexpected = @($appFiles | Where-Object { $expected -notcontains $_.Name } | ForEach-Object { $_.Name })
    $missing = @($expected | Where-Object { -not ($appFiles.Name -contains $_) })
    if ($unexpected.Count -gt 0 -or $missing.Count -gt 0) {
        throw ("I file compilati non corrispondono all'elenco dell'installer. In piu': " + ($unexpected -join ', ') +
               ". Mancanti: " + ($missing -join ', ') + ". Aggiorna l'elenco in Build-Windows.ps1 e ArtistReferenceStudio.nsi.")
    }

    # The EXE alone no longer runs without its DLLs, so the old copy in out\ is removed.
    $oldExe = Join-Path $Output 'ArtistReferenceStudio.exe'
    if (Test-Path $oldExe) { Remove-Item $oldExe -Force }

    # Clean copy for the release zip, rebuilt from scratch every time: it can never contain a Data folder.
    $stage = Join-Path $Output 'stage'
    if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
    # out\portable is the copy to run on this PC: files are updated, its Data folder (boards, settings) is kept.
    foreach ($folder in $stage, $portable) {
        New-Item -ItemType Directory -Force $folder, (Join-Path $folder 'Legal') | Out-Null
        Get-ChildItem $folder -Filter '*.pdb' -File | Remove-Item -Force
        $appFiles | Copy-Item -Destination $folder -Force
        Copy-Item (Join-Path $project 'LEGGIMI.md') $folder -Force
        Copy-Item (Join-Path $project 'Legal/*') (Join-Path $folder 'Legal') -Force
        Set-Content (Join-Path $folder 'portable.flag') '' -Encoding ascii
    }
    $exe = Join-Path $stage 'ArtistReferenceStudio.exe'

    # Files from older builds: the zip there may have been made from a portable folder that already had Data.
    foreach ($old in 'ArtistReferenceStudio-Portable-win-x64.zip', 'ArtistReferenceStudio-Photoshop-UXP.zip') {
        $path = Join-Path $Output $old
        if (Test-Path $path) { Remove-Item $path -Force }
    }

    # Release files, named exactly as the download links on GitHub expect them.
    $release = Join-Path $Output 'release'
    if (Test-Path $release) { Remove-Item $release -Recurse -Force }
    New-Item -ItemType Directory -Force $release | Out-Null
    $portableZip = Join-Path $release 'ArtistReferenceStudio-Portable-win-x64_2.zip'
    $pluginCcx = Join-Path $release 'com.artistrefstudio.photoshop.sync_PS.ccx'
    New-Zip $stage $portableZip
    New-Zip (Join-Path $project 'Plugin') $pluginCcx

    $entries = Get-ZipEntries $portableZip
    if ($entries | Where-Object { $_ -match '^Data/' -or $_ -match '(^|/)(settings|pairing|token)[^/]*$' }) {
        throw 'Lo zip portable contiene dati personali (cartella Data). Release annullata.'
    }
    if ($entries | Where-Object { $_ -like '*.pdb' }) { throw 'Lo zip portable contiene file .pdb di debug.' }
    foreach ($required in 'ArtistReferenceStudio.exe', 'libSkiaSharp.dll', 'portable.flag') {
        if ($entries -notcontains $required) { throw "Lo zip portable non contiene $required." }
    }
    if ((Get-ZipEntries $pluginCcx) -notcontains 'manifest.json') { throw 'Il .ccx non contiene manifest.json.' }

    $version = ([xml](Get-Content (Join-Path $project 'App/ArtistReferenceStudio.csproj') -Raw)).Project.PropertyGroup.Version |
        Where-Object { $_ } | Select-Object -First 1
    $pluginVersion = (Get-Content (Join-Path $project 'Plugin/manifest.json') -Raw | ConvertFrom-Json).version
    $exeHash = (Get-FileHash $exe -Algorithm SHA256).Hash.ToLowerInvariant()
    $notes = @"
**Artist Reference Studio $version** - Windows 11, 64-bit

- ``ArtistReferenceStudio-Portable-win-x64_2.zip``: extract the whole folder and run ``ArtistReferenceStudio.exe``. No installation needed.
- ``com.artistrefstudio.photoshop.sync_PS.ccx``: optional Photoshop panel $pluginVersion (Photoshop 25.10+). Double-click to install through Creative Cloud.

SHA-256 of ``ArtistReferenceStudio.exe``: ``$exeHash``

On first launch Windows may show "Windows protected your PC" because the app isn't signed: click **More info**, then **Run anyway**.
"@
    Set-Content (Join-Path $Output 'release-notes.md') $notes -Encoding utf8

    if (-not $MakeNsis) {
        $command = Get-Command makensis.exe -ErrorAction SilentlyContinue
        if ($command) { $MakeNsis = $command.Source }
        else {
            $candidate = Join-Path ${env:ProgramFiles(x86)} 'NSIS/makensis.exe'
            if (Test-Path $candidate) { $MakeNsis = $candidate }
        }
    }
    if ($MakeNsis) {
        $setup = Join-Path $Output 'ArtistReferenceStudio-Setup-win-x64.exe'
        & $MakeNsis "/DAPP_DIR=$publish" "/DOUTPUT_EXE=$setup" (Join-Path $PSScriptRoot 'ArtistReferenceStudio.nsi')
        if ($LASTEXITCODE -ne 0) { throw 'Creazione del setup non riuscita.' }
    } else { Write-Host 'NSIS non trovato: niente installer, ma eseguibile e versione portable sono pronti.' -ForegroundColor Yellow }

    # build.log is still open for the transcript, so it is left out of the checksums.
    @(Get-ChildItem $Output -File) + @(Get-ChildItem $release -File) | Where-Object { $_.Name -ne 'build.log' } |
        Get-FileHash -Algorithm SHA256 | Format-Table -AutoSize
    Write-Host ''
    Write-Host "FATTO. I file sono in: $Output" -ForegroundColor Green
    Write-Host "  Da provare su questo PC: $(Join-Path $portable 'ArtistReferenceStudio.exe')"
    Write-Host ''
    Write-Host "Release per GitHub (zip pulito, senza Data): $release" -ForegroundColor Green
    Write-Host '  Carica i due file della cartella release in una nuova release;'
    Write-Host '  il testo per la descrizione e'' in release-notes.md.'
    $code = 0
}
catch {
    Write-Host ''
    Write-Host 'ERRORE' -ForegroundColor Red
    Write-Host $_.Exception.Message -ForegroundColor Red
    Write-Host ''
    Write-Host "Il registro completo e' in: $log"
    $code = 1
}
finally {
    Stop-Transcript | Out-Null
}
exit $code
