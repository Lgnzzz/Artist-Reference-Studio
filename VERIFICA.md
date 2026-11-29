# Verifiche

## Eseguite durante lo sviluppo

- Compilazione incrociata per Windows 11 x64 del progetto WPF.
- Controlli del core su luminanza, medie con trasparenza, Lab D50, HSV/HSL, filtri, palette, board, autosalvataggio e recupero.
- Verifica del trasporto HTTP e del file locale con il client JavaScript del plugin e API Photoshop simulata. L’host Adobe effettivo va collaudato su Windows.

## Collaudo Windows e Photoshop

| Caso | Procedura ed esito atteso |
| --- | --- |
| Avvio | Esegui prima la portable da una cartella scrivibile. Dopo la chiusura, `Data/Settings.json` deve contenere la posizione. |
| Formati | Prova JPEG, PNG con trasparenza, WebP, TIFF con ICC, BMP e GIF. Sposta le immagini sorgenti dopo il salvataggio e riapri la board. |
| Recupero | Modifica un filtro o sposta un'immagine, attendi 4 secondi, termina l'app dal Gestore attività e riaprila. Accetta il recupero. |
| Conferma salvataggio | Importa una reference e prova a chiudere la finestra o a creare una nuova board. Verifica lo stile scuro e i pulsanti in inglese. **Cancel** ed Esc mantengono la board, **Don't Save** continua senza salvare, **Save** prosegue dopo il salvataggio. Annulla anche la finestra di scelta del file e verifica che la board resti aperta. |
| DPI e monitor | Prova 100% e 150% di scaling. Sposta la finestra tra due monitor, controlla resize, fullscreen e hit-test del picker. |
| Menu | Apri **Board** e **Window**, poi il menu del tasto destro su due reference selezionate e il sottomenu **Align / Distribute**. Controlla che abbiano lo stesso stile, che le opzioni attive mostrino una spunta e che si possa navigare con frecce e Invio. |
| Rimappatura | In **Window → Shortcuts**, clicca una volta su Ruota e premi un nuovo tasto singolo. Rimappa poi il campionamento premendo Ctrl+Alt+F9, applica e riavvia. Verifica che entrambe le assegnazioni siano salvate. Prova anche il tasto Alt sinistro da solo, la rimozione con ×, due comandi con la stessa combinazione e la chiusura senza premere Applica. |
| Scorciatoie di trasformazione | Seleziona due reference. Premi Shift+R per il flip orizzontale, R quattro volte per una rotazione completa ed Esc dopo un’altra rotazione per tornare a 0°. Usa Ctrl+Z e Ctrl+Y per verificare la cronologia. |
| Scorciatoia Alt | Tieni una reference visibile, punta il cursore sopra l’immagine e premi e rilascia Alt sinistro con Photoshop attivo. Prova Alt+Tab, Alt+altra lettera, AltGr e un tocco fuori canvas. Solo il primo caso deve inviare un nuovo campione. |
| Click-through | Attiva il click-through, verifica che la finestra sottostante riceva il clic. Ripristina con Ctrl+Alt+F10. |
| Abbinamento e prova | Prova Connect with Code con un codice corretto e uno errato. Seleziona poi Color.json con Connect via File, premi **Send Test Color** e controlla che Photoshop mostri `#DF1F96`. Chiudi Photoshop e l’app desktop, riapri prima Photoshop con il pannello chiuso e poi l’app. Prova un nuovo invio con il collegamento già salvato. Ripeti invertendo l’ordine di avvio. |
| Sync SDR | Su un documento Photoshop sRGB, campiona la PNG in `Checks/Images/Patch-sRGB.png` con tacche sRGB rosso `#FF0000`, grigio `#808080` e verde `#00FF00`. Confronta il picker con il colore di primo piano di Photoshop. Tieni il focus sul documento e ripeti con Alt sinistro. |
| Sync HDR | Ripeti attivando Windows HDR e cambiando il cursore Luminosità contenuto SDR. I valori riportati da Artist Reference Studio devono restare gli stessi. Ripeti con contagocce esterno nativo e registra eventuali differenze. |
| ICC | Usa copie di una reference con profilo sRGB e Adobe RGB incorporate, ottenute con **Converti in profilo** in Photoshop. Per le tinte comuni al gamut sRGB, i campioni devono risultare vicini. Ripeti in un documento Adobe RGB e confronta i valori Lab, tenendo conto della quantizzazione. |
| Modalità esclusiva | Con una finestra modale Adobe aperta, invia più colori. Al ritorno al documento, controlla che l'ultimo campione recente sia quello applicato. |
| Plugin installato | Genera il CCX in UXP Developer Tool e prova installazione e riavvio Photoshop. Verifica l'abbinamento e la ripresa della connessione dopo il riavvio dell'app. |
| Porte del codice | Su Windows esegui `netsh int ipv4 show excludedportrange protocol=tcp` e annota se 49231 rientra in un intervallo escluso. Avvia l’app, abilita la comunicazione locale e controlla al passaggio 3 di Photoshop Sync la porta in uso (di norma 38231). Collega il plugin (1.1.1 o successivo) con il codice e invia il colore di prova. Con un codice sbagliato, il passaggio 3 deve segnalarlo. |
| Portable senza scritture esterne (1.1.6) | Estrai lo zip portable in una cartella nuova, avvia l'app, abilita Photoshop Sync con file e codice e invia il colore di prova. Controlla che `Data\PhotoshopSync\Color.json` esista accanto all'EXE e che non siano state create né `%LOCALAPPDATA%\ArtistReferenceStudio` (se non c'era già) né una cartella dell'app in `%TEMP%\.net`. |
| Pagine web bloccate (1.1.6) | Con l'app aperta e la comunicazione locale attiva, apri un sito qualsiasi nel browser, premi F12 e nella console esegui `fetch("http://localhost:38231/v1/color?key=CODICE&session=&after=0").then(r => r.status)` con il codice vero: deve fallire (errore CORS o di rete), senza mai restituire 200. Il pannello di Photoshop deve invece collegarsi con il codice come prima. Se il pannello non si collega e l'app segnala una richiesta rifiutata, usa Connect via File e annota la versione di Photoshop. |
| Codice cifrato (1.1.6) | Dopo l'aggiornamento dalla 1.1.5 apri `Data\Settings.json` (o `%LOCALAPPDATA%\ArtistReferenceStudio\Settings.json`): deve esserci `ProtectedToken` e non più `Token`, e il pannello deve restare abbinato senza incollare di nuovo il codice. |
| Studi rapidi e sezioni | Applica Notan 2, poi Masse: il secondo sostituisce il primo senza toccare Colore e luce. Un secondo clic sullo studio attivo lo toglie. Chiudi Ritaglio e Analisi, riavvia e controlla che restino chiuse. Prova **Ripristina** su ogni sezione e Ctrl+Z. |
| Selezione multipla | Seleziona tre reference, sposta Esposizione e attiva Scala di grigi: tutte e tre cambiano e un solo Ctrl+Z annulla la modifica. Premi G con la selezione multipla. Copia le regolazioni da una reference e incollale su altre due. |
| Confronta | Tocca O: compare l’etichetta Originale e resta. Tieni premuto O per un secondo e rilascia: torna la vista regolata. Con Campiona su Come vedi, il contagocce durante il confronto legge l’originale; con Originale lo legge sempre. |
| Pallino regolazioni | Una reference con solo l’opacità griglia cambiata non deve mostrare il pallino; con un riflesso o un filtro sì. Il pallino sparisce durante Confronta e in modalità compatta. |
| Blocca e disponi | Blocca una reference: non si sposta con il trascinamento, non mostra maniglie e resta ferma con Allinea e Disponi. Disponi in griglia una board con un gruppo: il gruppo mantiene la forma. Ctrl+Z ripristina le posizioni. |
| Modalità pittura | Con il pannello aperto e la finestra non in primo piano, premi Ctrl+M: finestra compatta e sopra Photoshop. Premi di nuovo: dimensioni, primo piano e pannello tornano com’erano. Attiva il click-through durante la modalità pittura e disattivalo: la finestra deve restare in primo piano. |
| Sfondo e valore | Cambia Sfondo board in Grigio medio, riavvia e controlla che resti. Campiona un grigio #777777: il valore deve risultare circa 5,0. |
| Esporta .ase | Esporta una palette di quattro colori e importala in Photoshop da Campioni → Importa campioni. Nomi e colori devono corrispondere. |
| Scorciatoie 1.1 | Partendo da Settings.json di una versione precedente con Ctrl+M assegnato a un altro comando, avvia: Modalità pittura deve risultare Non assegnata. Nella finestra Scorciatoie cerca “zoom” e assegna a Fit una combinazione già usata: la precedente perde la scorciatoia. |
| Sempre in primo piano | Con Photoshop attivo, premi Ctrl+Alt+T e verifica che Artist Reference Studio resti sopra Photoshop. Premi di nuovo e controlla la spunta in **Window**. Rimappa il comando da **Shortcuts → View and Window**. Ripeti durante Pittura e click-through per verificare che la preferenza si applichi dopo l’uscita. |
