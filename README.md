# Artist Reference Studio

> **Source available for review only.** This code is published for transparency and security review. All rights reserved: no license is granted to use, copy, modify or redistribute it. Download the app from [Artist-Reference-Studio-download](https://github.com/Lgnzzz/Artist-Reference-Studio-download).
>
> **Codice pubblicato solo per consultazione.** Il codice è visibile per trasparenza e verifica della sicurezza. Tutti i diritti riservati: non è concessa alcuna licenza d'uso, copia, modifica o ridistribuzione.

Board di reference offline per lo studio pittorico, per Windows 11 x64, con un pannello per Adobe Photoshop che riceve il colore campionato.

- **App desktop** (`App`, `Core`): WPF su .NET 10. Board con reference, filtri di studio (valori, notan, masse, griglia, ritaglio), contagocce con valore tonale, palette esportabili in `.ase`, modalità pittura sempre in primo piano.
- **Plugin Photoshop** (`Plugin`): pannello UXP che applica il colore come colore di primo piano, collegato con un codice (locale, `localhost`) oppure tramite un file.

La guida completa è in [LEGGIMI.md](LEGGIMI.md). L'architettura è descritta in [ARCHITETTURA.md](ARCHITETTURA.md) e il collaudo in [VERIFICA.md](VERIFICA.md).

## Compilare

1. Installa il [.NET SDK 10](https://dotnet.microsoft.com/download/dotnet/10.0) (x64). Per l'installer serve anche [NSIS](https://nsis.sourceforge.io/Download), facoltativo.
2. Fai doppio clic su `Compila.cmd`.

I file finiti sono nella cartella `out`: in `out\release` lo zip portable e il plugin per Photoshop da pubblicare, in `out\portable` la versione da provare sul PC, più l'installer se NSIS è presente. Il registro della compilazione è in `out\build.log`.

## Verifiche

```
dotnet run --project Checks -c Release
node Checks/PluginContract.cjs dotnet Checks/bin/Release/net10.0/Checks.dll
```
