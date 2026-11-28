# Artist Reference Studio 1.1.5

Board offline per lo studio pittorico, con applicazione Windows 11 x64 e pannello Adobe Photoshop. L'app contiene il runtime .NET richiesto. Il setup e l’eseguibile sono distribuiti senza firma Authenticode.

## Installazione

| File | Avvio |
| --- | --- |
| `ArtistReferenceStudio-Setup-win-x64.exe` | Installa per l'utente corrente e aggiunge il collegamento a Start. La disinstallazione conserva le board e i dati utente. |
| `ArtistReferenceStudio-Portable-win-x64.zip` | Estrai l'intera cartella in una posizione scrivibile e avvia l'EXE. `portable.flag` mantiene preferenze e recupero nella sottocartella `Data`. |
| `ArtistReferenceStudio.exe` | Avvio diretto. Senza il file `portable.flag` le impostazioni e il recupero sono in `%LOCALAPPDATA%\ArtistReferenceStudio`. |

## Uso durante la pittura

- Trascina o incolla le reference sul canvas. La rotella zooma attorno al cursore. Trascina con tasto centrale oppure con Spazio e tasto sinistro per spostare la vista. Con `Ctrl+V` puoi incollare anche le immagini copiate dal browser con **Copia immagine**, in qualunque formato (JPG, PNG, WebP, AVIF, GIF).
- Trascina una reference per spostarla, la maniglia quadrata per ridimensionarla e il cerchio per ruotarla. Tieni premuto Shift durante la rotazione per passi di 15°. Un trascinamento sullo sfondo crea una selezione rettangolare. Ctrl+clic aggiunge o rimuove una reference o un gruppo.
- Il menu contestuale contiene raggruppamento, allineamento ai bordi/centri, distribuzione, **Arrange in Grid** (`Ctrl+Shift+A`), **Lock Position** (`Ctrl+L`), copia e incolla delle regolazioni (`Ctrl+Shift+C` / `Ctrl+Shift+V`), ordinamento davanti/dietro, duplicazione ed eliminazione. Per modificare un singolo elemento di un gruppo usa **Select Single Reference**. **Arrange in Grid** agisce sulla selezione oppure, senza selezione multipla, su tutta la board; i gruppi si spostano come un blocco e le reference bloccate restano ferme. Una reference bloccata mostra un lucchetto quando è selezionata e non si sposta, non si ridimensiona e non si ruota con le maniglie; le regolazioni restano modificabili.
- Il pannello **Study** si apre con i **Quick Studies** (Values, Notan 2, Notan 3, Masses, Squint): un clic applica lo studio, un secondo clic lo toglie. Le sezioni **Value and Detail**, **Color and Light**, **Composition**, **Grid**, **Crop** e **Analysis** si chiudono con un clic sul titolo. Il pulsante **Reset** è disponibile nelle sezioni con regolazioni. Lo stato aperto/chiuso viene ricordato. La griglia ha preset (2 × 2, terzi, 4 × 4) e linee chiare o scure.
- Con più reference selezionate, le regolazioni del pannello e le scorciatoie di studio (`G`, `P`, `Q`, `V`) si applicano a tutte. Valori mostrati, istogramma e colori dominanti si riferiscono alla reference in primo piano, indicata in testa al pannello. Un pallino azzurro nell’angolo segnala le reference con regolazioni, riflessi o griglia attivi.
- **Compare** (`O`) mostra l’originale con inquadratura e trasformazioni della board, senza regolazioni, riflessi e griglia. Un tocco di `O` blocca il confronto, mentre tenendo premuto `O` l’originale resta visibile solo finché il tasto è giù. In alto a sinistra sulla board compare l’etichetta **Original**.
- **Eyedropper** mostra un ingrandimento dei pixel, RGB/HEX/HSV/HSL, il **valore** su scala 0–10 (L* / 10) con il grigio equivalente, cronologia e palette con nome. I pulsanti HEX/RGB/HSV/HSL copiano il formato scelto. Le medie sono in luce lineare, pesate per alfa e delimitate dal ritaglio. **Adjustments → Color → Area** vale sia per il clic sia per `Alt`. Il valore iniziale è **5 × 5 px** e la scelta viene salvata tra le sessioni. L’opzione **As Shown** segue le regolazioni e **Compare**; **Original** ignora sempre filtri e riflessi. **Export .ase** salva la palette per Photoshop (pannello Campioni → Importa campioni).
- **Painting** (`Ctrl+M`) porta la finestra in primo piano e in modalità compatta con una barra ridotta: Eyedropper, Compare, Painting, Window e Photoshop Sync. Un secondo clic ripristina la finestra com’era. **Window → Board Background** offre sfondo scuro, grigio medio (L* ≈ 50, utile per giudicare i valori) o chiaro. Con il click-through attivo la finestra ha un bordo azzurro e l’indicazione della scorciatoia per uscire.
- Il livello di zoom nella barra di stato apre un menu con **Fit**, 50–400% e zoom avanti/indietro. Se un’importazione non riesce del tutto, **Details** elenca i file e il motivo. La schermata iniziale e il menu **Board** mostrano le board recenti.
- Salva le board come `.arsboard`. Se ci sono modifiche in sospeso, la finestra di conferma offre **Save**, **Don't Save** e **Cancel**. `Esc` annulla e mantiene aperta la board. I file includono gli originali e possono essere spostati tra computer. Il recupero locale viene aggiornato durante la sessione con un intervallo di circa tre secondi per le modifiche già registrate.
- Sulle reference selezionate, `Shift+R` applica il ribaltamento orizzontale, `R` ruota di 90° in senso orario e `Esc` riporta l’angolo a 0°. Se è attiva una modalità come il contagocce o il fullscreen, il primo `Esc` chiude quella modalità.
- Per cambiare le scorciatoie, apri **Window → Shortcuts**, cerca il comando o scorri i gruppi e clicca una volta sulla casella del comando. Se la combinazione è già usata, passa al nuovo comando e quello precedente resta senza scorciatoia. Quando compare **Remap Mode**, premi il tasto o la combinazione da assegnare. Premi **Apply** per attivare e salvare le modifiche. Il pulsante × rimuove un’assegnazione. **Restore Defaults** ricarica i valori iniziali da confermare con **Apply**. Per impostazione iniziale `Alt` sinistro campiona sotto il cursore, `Ctrl+Alt+T` alterna **Always on Top** e `Ctrl+Alt+F10` controlla il click-through. Queste tre scorciatoie funzionano anche con un’altra applicazione attiva. In modalità senza menu, `Alt+F4` chiude la finestra.

## Photoshop Sync

Il pannello richiede Photoshop 25.10 o successivo. L’app e il plugin possono comunicare con un codice su `localhost` (solo su questo computer) oppure tramite un singolo file locale autorizzato da Photoshop. Scegli un metodo nel pannello. Con il codice, l’app usa la prima porta libera fra 38231, 42231 e 49231 e il plugin le prova nello stesso ordine: Windows può riservare la 49231 per Hyper-V, WSL o Docker. Il plugin si collega a `localhost` perché Photoshop rifiuta gli indirizzi numerici con porta (“Permission denied to the url… Manifest entry not found”). Il collegamento con codice richiede l’app 1.1.1 o successiva e il plugin 1.1.1 o successivo (il 1.1.2 ha i testi in inglese): aggiorna anche il plugin in UXP Developer Tool.

1. Fai doppio clic su `com.artistrefstudio.photoshop.sync_PS.ccx` per installare il pannello tramite Creative Cloud Desktop. In alternativa, in **UXP Developer Tool** usa **Add Plugin** sul `manifest.json` della cartella `Plugin`, dopo aver fatto **Unload** delle versioni precedenti.
2. Apri **Photoshop Sync** nell’app desktop. La finestra segue tre passaggi: scelta del collegamento (codice consigliato o file), prova e stato. Apri **Plugin → Artist Reference Studio** in Photoshop. Per la connessione con codice, attiva **Enable local communication** nell’app e usa **Connect with Code** nel pannello. Per il file, premi **Prepare File and Copy Path** nell’app e **Connect via File** nella prima riga del pannello o usa il comando **Connect Photoshop Sync via File** nel menu **Plugin**. Incolla il percorso nella finestra di selezione e apri `Color.json`.
3. Attendi la conferma di collegamento e premi **Send Test Color** nell’app. Il pannello mostra `#DF1F96` dopo l’applicazione. Chiudi la finestra di configurazione e lascia la reference visibile. Punta il cursore sulla reference, premi e rilascia `Alt` sinistro senza cliccare. I tasti premuti in combinazione con Alt annullano il campionamento e mantengono il loro normale comportamento in Photoshop e Windows. Puoi attivare **Always on Top** per tenere la reference sopra Photoshop, e usare `Ctrl+Alt+F10` per il click-through.
4. `Compila.cmd` crea già il CCX in `out\release`, accanto allo zip portable.

### Contagocce nativo di Photoshop

Tieni la reference visibile con **Always on Top**. Seleziona il contagocce in Photoshop, premi nel documento e prova a trascinare il cursore fino alla reference mantenendo premuto il pulsante del mouse. Rilascia quando hai trovato il colore. La disponibilità e la resa del campionamento esterno dipendono dalla versione di Photoshop e dalla pipeline del display.

### SDR, HDR e profili

La reference viene normalizzata in sRGB SDR. Le immagini senza profilo sono trattate come sRGB. Il picker interno legge il raster dell’immagine in sRGB, anche su un desktop Windows HDR. L’invio usa Lab D50 perché Photoshop possa interpretare il colore tramite la propria gestione colore. Il valore RGB per un documento Adobe RGB o Display P3 può quindi essere diverso dal valore sRGB del picker. La conversione può limitare i colori fuori gamut. L'app usa una superficie desktop SDR composta da Windows e non gestisce immagini HDR in uno spazio colore esteso.

## Compilazione

- Installa [.NET SDK 10](https://dotnet.microsoft.com/download/dotnet/10.0). Il setup richiede anche [NSIS](https://nsis.sourceforge.io/Download).
- Fai doppio clic su `Compila.cmd` nella cartella del progetto: la finestra resta aperta alla fine e mostra l’esito o l’errore, che viene salvato anche in `out\build.log`. In alternativa, da PowerShell nella cartella del progetto esegui `powershell -NoProfile -ExecutionPolicy Bypass -File .\Packaging\Build-Windows.ps1`. Questa opzione vale per il singolo processo PowerShell. I risultati vengono scritti in `out`.
- **Pubblicare una versione su GitHub.** Dopo la compilazione, la cartella `out\release` contiene i due file da caricare, già con i nomi che usano i link di download: `ArtistReferenceStudio-Portable-win-x64_2.zip` e `com.artistrefstudio.photoshop.sync_PS.ccx`. Lo zip viene rifatto ogni volta da una cartella pulita, quindi non contiene mai la cartella `Data` con impostazioni, codice di abbinamento e immagini; se la trovasse, la compilazione si ferma. Il testo per la descrizione della release è in `out\release-notes.md`.
- La prima compilazione ripristina i pacchetti NuGet. I binari e l’applicazione già installata funzionano offline. Il plugin è JavaScript UXP e può essere caricato direttamente da Adobe.
- Verifiche del core: `dotnet run --project Checks -c Release`. Il test della comunicazione con client UXP simulato è in `Checks/PluginContract.cjs`. Vedi [VERIFICA.md](VERIFICA.md) per i passaggi di collaudo sul PC.

## Limiti della versione

- Fino a 64 megapixel o 256 MB per file, 5.000 reference per board.
- Le GIF e le TIFF multipagina vengono mostrate usando il primo fotogramma o la prima pagina. Il file originale viene comunque conservato nella board.
- L'anteprima usa una risoluzione adattiva. Il campione confermato usa i pixel a risoluzione originale. Il primo campione di una reference grande o molto elaborata può richiedere tempo di decodifica. L’ingrandimento del picker prima del primo campione può usare i pixel dell’anteprima.
- Il plugin può attendere brevemente quando Photoshop sta lavorando in una modalità esclusiva. Se resta occupato, campiona nuovamente.
