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

    dotnet publish (Join-Path $project 'App/ArtistReferenceStudio.csproj') -c Release -r win-x64 --self-contained true `
      -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
      -p:EnableCompressionInSingleFile=true -p:DebugType=None -o $publish
    if ($LASTEXITCODE -ne 0) { throw 'Compilazione non riuscita. Il primo errore in rosso qui sopra indica la causa.' }

    $exe = Join-Path $Output 'ArtistReferenceStudio.exe'
    Copy-Item (Join-Path $publish 'ArtistReferenceStudio.exe') $exe -Force
    Copy-Item $exe $portable -Force
    Copy-Item (Join-Path $project 'LEGGIMI.md') $portable -Force
    $legal = Join-Path $portable 'Legal'
    New-Item -ItemType Directory -Force $legal | Out-Null
    Copy-Item (Join-Path $project 'Legal/*') $legal -Force
    Set-Content (Join-Path $portable 'portable.flag') '' -Encoding ascii
    Compress-Archive -Path (Join-Path $portable '*') -DestinationPath (Join-Path $Output 'ArtistReferenceStudio-Portable-win-x64.zip') -Force
    Compress-Archive -Path (Join-Path $project 'Plugin/*') -DestinationPath (Join-Path $Output 'ArtistReferenceStudio-Photoshop-UXP.zip') -Force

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
        & $MakeNsis "/DAPP_EXE=$exe" "/DOUTPUT_EXE=$setup" (Join-Path $PSScriptRoot 'ArtistReferenceStudio.nsi')
        if ($LASTEXITCODE -ne 0) { throw 'Creazione del setup non riuscita.' }
    } else { Write-Host 'NSIS non trovato: niente installer, ma eseguibile e versione portable sono pronti.' -ForegroundColor Yellow }

    # build.log is still open for the transcript, so it is left out of the checksums.
    Get-ChildItem $Output -File | Where-Object { $_.Name -ne 'build.log' } | Get-FileHash -Algorithm SHA256 | Format-Table -AutoSize
    Write-Host ''
    Write-Host "FATTO. I file sono in: $Output" -ForegroundColor Green
    Write-Host "  Eseguibile: $exe"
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
