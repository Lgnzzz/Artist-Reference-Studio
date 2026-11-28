# Artist Reference Studio

Board di reference offline per lo studio pittorico, per Windows 11 x64, con un pannello per Adobe Photoshop che riceve il colore campionato.

- **App desktop** (`App`, `Core`): WPF su .NET 10. Board con reference, filtri di studio (valori, notan, masse, griglia, ritaglio), contagocce con valore tonale, palette esportabili in `.ase`, modalità pittura sempre in primo piano.
- **Plugin Photoshop** (`Plugin`): pannello UXP che applica il colore come colore di primo piano, collegato con un codice (locale, `localhost`) oppure tramite un file.

La guida completa è in [LEGGIMI.md](LEGGIMI.md). L'architettura è descritta in [ARCHITETTURA.md](ARCHITETTURA.md) e il collaudo in [VERIFICA.md](VERIFICA.md).

## Compilare

1. Installa il [.NET SDK 10](https://dotnet.microsoft.com/download/dotnet/10.0) (x64). Per l'installer serve anche [NSIS](https://nsis.sourceforge.io/Download), facoltativo.
2. Fai doppio clic su `Compila.cmd`.

I file finiti sono nella cartella `out`: eseguibile, versione portable e plugin per Photoshop. Il registro della compilazione è in `out\build.log`.

## Verifiche

```
dotnet run --project Checks -c Release
node Checks/PluginContract.cjs dotnet Checks/bin/Release/net10.0/Checks.dll
```
