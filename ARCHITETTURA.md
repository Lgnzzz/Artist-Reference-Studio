# Architettura e fattibilità

Artist Reference Studio usa WPF su .NET per Windows 11 x64. La scelta privilegia rendering mantenuto dal compositor, accesso a WIC, supporto Per-Monitor V2 e API Win32 per le scorciatoie globali. Il core per filtri, board e trasporto è indipendente da WPF. SkiaSharp interviene per WebP. L'applicazione può essere distribuita con il runtime incluso.

- **App**. Canvas WPF con coordinate mondo, disegno delle sole reference visibili, cache delle bitmap e filtri in background. WIC legge i profili incorporati e applica la conversione in sRGB. Skia decodifica WebP in sRGB. Il colore campionato proviene dalla bitmap, con conversione sRGB → Lab D50 prima dell'invio.
- **Core**. Board ZIP autonoma con JSON e immagini originali incorporate. Una cache di lavoro su disco evita di tenere tutti gli originali in memoria. Scritture atomiche, recupero locale e cronologia delle trasformazioni non distruttive.
- **Plugin UXP**. Client HTTP su `127.0.0.1` con codice casuale di abbinamento. Una richiesta in attesa consegna l'ultimo colore con latenza ridotta. Si usa la proprietà documentata `app.foregroundColor` con `SolidColor.lab` dentro `executeAsModal`. Il plugin non usa automazione della tastiera o del mouse. Il pannello offre anche un canale tramite file JSON locale. L’utente autorizza il singolo file tramite il selettore UXP e il plugin usa un token persistente. Solo l’ultimo campione resta nel file durante la sessione. Entrambi i canali condividono il percorso Adobe di applicazione del colore.
- **Modalità nativa Photoshop**. La finestra topmost rimane visibile mentre Photoshop campiona il desktop con il proprio contagocce. La resa e il prelievo nativi seguono la pipeline video di Photoshop e Windows. La modalità Sync lavora sui pixel dell'immagine, indipendentemente dalla luminosità SDR impostata in Windows HDR.
- **Colori**. Importazione e studio in sRGB SDR, anche su desktop HDR. Conversione ICC in ingresso, trattamento lineare di luminanza e medie pesate per alfa, invio Lab D50 verso Photoshop. Il gamut del documento e le impostazioni colore Adobe determinano la rappresentazione finale. I valori del picker non sono valori HDR della superficie del monitor.

## Fonti ufficiali

- [Adobe UXP · connessioni di rete](https://developer.adobe.com/uxp/guides/how-to/recipes/network/)
- [Adobe UXP · manifest v5](https://developer.adobe.com/photoshop/uxp/2022/guides/uxp_guide/uxp-misc/manifest-v5/)
- [Adobe UXP · SolidColor](https://developer.adobe.com/photoshop/uxp/2022/ps-reference/classes/solidcolor/)
- [Adobe UXP · executeAsModal](https://developer.adobe.com/photoshop/uxp/2022/ps-reference/media/executeasmodal)
- [Adobe UXP · pacchetti CCX](https://developer.adobe.com/uxp/guides/how-to/distribution/package/)
- [Microsoft · ColorConvertedBitmap](https://learn.microsoft.com/dotnet/api/system.windows.media.imaging.colorconvertedbitmap)
