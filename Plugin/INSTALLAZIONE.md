# Photoshop Sync 1.1.3

Il pannello richiede Photoshop 25.10 o successivo. Il collegamento tramite file e il pulsante **Send Test Color** richiedono Artist Reference Studio 1.0.2 o successivo.

Dalla versione 1.1.2 i testi del pannello sono in inglese, come quelli dell’app. La 1.1.3 limita i permessi di rete alle sole tre porte dell’app su `localhost` e `127.0.0.1`.

## Aggiornare il plugin in UXP Developer Tool

1. Fai **Unload** della versione precedente.
2. Estrai lo ZIP. Usa **Add Plugin** e seleziona il nuovo `manifest.json`. Se UXP Developer Tool mostra ancora la vecchia cartella con lo stesso ID, rimuovi quella voce dalla lista prima di aggiungere il nuovo percorso. In alternativa sostituisci tutti i file nella cartella del plugin già registrato.
3. Con Photoshop aperto, fai **Load** e apri **Plugin → Artist Reference Studio**. Il pulsante **Connect via File** è il primo controllo del pannello aggiornato.

## Creare il CCX e ridimensionare il pannello

- Dopo aver aggiunto il manifest aggiornato a UXP Developer Tool, usa **⋯ → Package** per creare il CCX. Conserva la cartella `icons` accanto al manifest. Sull’altro PC apri il CCX con Creative Cloud Desktop e rifai il collegamento al file locale.
- In Photoshop, trascina la scheda **Artist Reference Studio** fuori dal dock. A pannello flottante, trascina un bordo per regolare larghezza e altezza. Quando lo spazio è ridotto, il contenuto scorre.

## Collegamento tramite file

1. Nell’app desktop apri **Photoshop Sync → Prepare File and Copy Path**.
2. Nel pannello Photoshop premi **Connect via File**, oppure usa **Plugin → Artist Reference Studio → Connect Photoshop Sync via File**. Incolla nel campo del nome file il percorso appena copiato. Seleziona `Color.json`. Photoshop autorizza soltanto quel file.
3. Dopo la conferma di collegamento, premi **Send Test Color** nell’app desktop. Il pannello Photoshop deve mostrare `#DF1F96` e aggiornare il colore di primo piano.
4. Chiudi la finestra di configurazione. Lascia una reference visibile, porta il cursore sull’immagine e premi la scorciatoia configurata. Dalla versione desktop 1.0.3 il valore predefinito è **Alt sinistro**, da premere e rilasciare. La scorciatoia è configurabile da **Finestra → Scorciatoie**.

Se il test funziona ma il tasto rapido resta inattivo, puoi verificare innanzitutto un clic con il contagocce interno e controllare in **Photoshop Sync** che la scorciatoia risulti registrata.

## Riavviare Photoshop e Artist Reference Studio

Dopo avere collegato il plugin una volta, puoi aprire i due programmi in qualsiasi ordine. Il plugin parte in background con Photoshop e riapre l’ultimo collegamento salvato. Se Photoshop parte per primo, il pannello segnala che attende l’app desktop. Se l’accesso al file resta indisponibile dopo avere avviato l’app, seleziona nuovamente `Color.json`.

## Collegamento con codice

Abilita **Photoshop Sync** nell’app desktop, copia il codice e premi **Connect with Code** nel pannello. Questa modalità resta sul computer locale (`localhost`), sulla prima porta libera fra 38231, 42231 e 49231. Dalla versione 1.1.1 il plugin prova le tre porte, perché Windows può riservare la 49231 per Hyper-V, WSL o Docker, e usa `localhost` invece di `127.0.0.1`, perché Photoshop nega l’accesso agli indirizzi numerici con porta anche se sono dichiarati nel manifest. Se il pannello segnala che l’app non è raggiungibile, apri **Photoshop Sync** nell’app: il passaggio 3 indica su quale porta ascolta l’app oppure perché non è disponibile. Entrambe le modalità applicano il campione in Lab D50 tramite le API Adobe.
