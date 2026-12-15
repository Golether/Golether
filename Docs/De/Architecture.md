# Architektur von Golether

## Ziel

Gemeinsam Filme und Fotos ansehen, mit den Kameras der Teilnehmer:

- das Video nimmt den größten Teil des Fensters ein, rechts sind die Kacheln der Teilnehmer (bis zu 5 Personen
  einschließlich des Gastgebers);
- das Video läuft bei allen synchron; Pause, Spulen und Start von jedem Teilnehmer wirken bei allen;
- beim Start beginnen alle an derselben Position im selben Moment;
- die Datei wird nicht auf einem Server gespeichert: Der Gastgeber stellt sie in Originalqualität bereit;
- ein Ping über 1000 ms ist zulässig, eine leichte Abweichung ist hinnehmbar;
- ein Fremder kann sich nicht verbinden; ist der direkte Weg blockiert, wird AmneziaWG verwendet.

## Entscheidungen

| Frage | Entscheidung | Warum |
|---|---|---|
| Wie das Video übertragen wird | Die Originaldatei wird in Stücken von 256 KiB übertragen, kein Sendestrom | Keine Qualität geht verloren, der Ping beeinflusst nur die Synchronisationszeit |
| Player | libmpv (P/Invoke), eigenes Protokoll `golether://` | Der FFmpeg-Decoder wie bei MPC, aber er läuft auf jedem Betriebssystem und lässt sich genau steuern |
| Transport | Gegenseitiges TLS über TCP, fixierte Schlüssel | `System.Net.Quic` funktioniert unter Windows 10 und macOS nicht; QUIC ist eine künftige Optimierung |
| Synchronisation | Der Zustand wird durch die Zeit bestimmt, der Gastgeber entscheidet, Uhren im Geist von NTP | Die Übertragungsverzögerung beeinflusst das Ergebnis nicht |
| Sicherheit | Geräteschlüssel ECDSA P-256, kurzlebige Einladungen, Einlass durch den Gastgeber, Prüfcode | Ohne Zertifizierungsstelle und ohne Server |
| Tunnel | AmneziaWG „jeder mit dem Gastgeber“, die Pakete „Angebot / Antwort“ geben die Menschen selbst weiter | Kein eigener VPS |
| Graue IPs ohne Portweiterleitung | Eigener Vermittlungsserver: Er stellt die Seiten einander vor und beantwortet STUN, die Verbindung wird direkt durchgeschlagen (TCP simultaneous open) | Der Server leitet nichts weiter und sieht nichts von der Sitzung; ein Rechner mit öffentlicher IP genügt |
| Kameras und Sprache | GStreamer `webrtcbin` | LGPL, WebRTC, Aufnahme und Echounterdrückung in einem Framework; SIPSorcery ist mit der GPL unvereinbar |
| Daten | SQLite, Schema über FluentMigrator, Zugriff über EF Core | Eine Projektvorgabe |
| Sprachen | Texte liegen in JSON-Dateien, eine pro Sprache; der Code holt einen Text per Schlüssel aus dem Paket der gewählten Sprache | Eine neue Sprache ist eine neue Datei, der Code hat keine Verzweigungen nach Sprache |

## Module

```
Sources/
  Core/Golether.Core                       PeerId, PlaybackState, DriftCorrector, MediaDescriptor, PeerEndpoint, AppDataPaths
  Core/Golether.Localization               Sprachen: JSON-Dateien mit Texten, Sprachwahl, Localizer und Texts
  Core/Golether.Core.Data                  EF Core: Kontakte, Tunnel, Einstellungen
  Core/Golether.Core.Data.Migrations       FluentMigrator: Migrationen auf SQL-Skripten und der Runner
  Core/Golether.Core.Data.Migrations.SQLite SQL-Skripte und Versionen für SQLite
  Database/Golether.Dbs.SQLite.DbMigrator  der Konsolen-Migrator
  Security/Golether.Security               Geräteschlüssel, Schutz von Geheimnissen, Einladungen, Prüfcode, Einlass,
                                           die versiegelte Adresse des Vermittlungsservers
  Security/Golether.Security.Android       Geheimnisse unter einem Schlüssel des Android Keystore
  Components/Golether.Components          Katalog der nativen Komponenten (libmpv, GStreamer, AmneziaWG), Suche und Installation
  Tools/Golether.Tools.Components          das Werkzeug golether-components: bereitet die Komponenten für einen Paketbau vor
  Transports/Golether.Transports.Abstractions  PeerStream, Connector und Listener, FrameChannel
  Transports/Golether.Transports.Tls       mTLS über TCP mit fixiertem Schlüssel
  Transports/Golether.Transports.PortMapping  Portweiterleitung am Router: NAT-PMP und UPnP IGD, Verlängerung der Lease
  Transports/Golether.Transports.Relay     das TURN-Relay des Gastgebers für Kameras und Sprache (RFC 5766 über TCP)
  Transports/Golether.Transports.Rendezvous  Protokoll des Vermittlungsservers, Client für Gastgeber und Teilnehmer, TCP hole punching
  Transports/Golether.Transports.WebRtc    Sitzungen über WebRTC-Datenkanäle: Signalisierungsclient, Schlüsselnachweise, Raum des Gastgebers, Gast
  Sync/Golether.Sync                       Protokoll, Schätzung des Uhrenversatzes, PlaybackAuthority, PlaybackFollower
  Media/Golether.Media.Streaming           Stück-Server, paralleler Client, Cache, Vorauslesen, Stream für den Player
  Media/Golether.Media.Player              libmpv (P/Invoke, Einbettung, golether://), ein simulierter Player
  Media/Golether.Media.Player.Android      libmpv unter Android: die Hardware-Decoder von FFmpeg
  Media/Golether.Media.Conference          Vertrag für Kameras und Sprache, ein Platzhalter
  Media/Golether.Media.Conference.Browser  Kameras und Sprache eines Browsers: die Entscheidungen, ohne Browser getestet
  Media/Golether.Media.Conference.GStreamer  Kameras und Sprache: Aufnahme, VP8/Opus, webrtcbin, Mischer, Echounterdrückung
  Media/Golether.Media.Conference.GStreamer.Android  der Start von GStreamer unter Android
  Tunnels/Golether.Tunnels.AmneziaWG       X25519-Schlüssel, Verschleierung, .conf, signierte Pakete, Steuerung über die CLI
  Session/Golether.Session                 HostSession und ParticipantSession
  Session/Golether.Session.Hosting         eine geleitete Sitzung in ihrem Netz: Listener, TURN-Relay, Raum am Rendezvous-Server, Router-Ports, Einladungen
  Apps/Golether.Client                     gemeinsame Client-Schicht: Dienste, View-Models und Steuerelemente ohne Fenster, die Farben des Designs, Funktionen nur der Anwendungen (nicht im Browser)
  Apps/Golether.Mobile                     die Bildschirme des mobilen Clients: Avalonia, eine Ansicht statt Fenster, eigenes Design und eigene Symbole
  Apps/Golether.Mobile.Android             das Android-Paket: Activity, Vordergrunddienst der Sitzung, native Komponenten
  Apps/Golether.Browser                    die Browserversion (ein Prototyp): die Sitzungen in WebAssembly über WebRTC, die Bildschirme der Desktop-Anwendung, gezeichnet von Avalonia
  Apps/Golether.UI                         Avalonia: Fenster, Dialoge, Zusammensetzung der Abhängigkeiten
  Apps/Golether.Web.Server                 der Vermittlungsserver (eine eigene Anwendung, siehe RendezvousServer.md)
  Apps/Golether.Web.Server.Contracts       was Server und Monitor teilen: Einstellungen, Dienstnamen, Zustand, Journal
  Apps/Golether.Web.Server.UI              Golether Server Monitor: Zustand, Journal, Dienst und Einstellungen
  Apps/Golether.Pages                      die Projektseite auf GitHub Pages: Startseite, Einladungen per Link, die
                                           Dateien mit der neuesten Version und der Adresse des Vermittlungsservers (statisch)
```

Abhängigkeiten zeigen nach innen: Core hängt von nichts ab; die Oberfläche setzt alles in `AppServices` zusammen.

```mermaid
flowchart LR
  UI[Golether.UI] --> Session
  UI --> Player[Media.Player]
  UI --> Tunnels[Tunnels.AmneziaWG]
  UI --> Tls[Transports.Tls]
  Session --> Sync
  Session --> Streaming[Media.Streaming]
  Session --> Security
  Session --> Data[Core.Data]
  Tls --> Security
  Tls --> Abstractions[Transports.Abstractions]
  Sync --> Abstractions
  Tunnels --> Security
  Player --> Streaming
  Sync --> Core
  Streaming --> Core
  Security --> Core
  Data --> Core
```

## Kanäle zwischen den Knoten

Jeder Stream ist eine eigene TLS-Verbindung mit der Präambel `GLTH`, einer Version und einem Zweck:

- **Control**: JSON-Nachrichten der Sitzung (Willkommen, Zustand, Uhren, Status), eine Verbindung pro Teilnehmer.
- **MediaData**: binäre Anfragen nach Stücken der Datei. Ein Teilnehmer öffnet bis zu 4 parallele Verbindungen, damit
  auf Strecken mit großer RTT die Geschwindigkeit nicht durch einen TCP-Stream begrenzt wird.
- **Relay**: Der TURN-Verkehr von Kameras und Sprache zum Relay des Gastgebers läuft in einem TLS-Stream der Sitzung,
  auf demselben Weg wie die anderen Streams (eine direkte Adresse oder ein Treffen über den Vermittlungsserver). Auf der
  Seite des Teilnehmers zeigt `webrtcbin` auf den lokalen Port von `RelayTunnel` (`127.0.0.1`); alle Verbindungen dorthin
  teilen sich einen Stream `RelayShared` als Kanäle von `RelayMultiplexer` (bei einem Gastgeber einer früheren Version
  bekommt jede einen eigenen `Relay`-Stream); der Gastgeber übergibt jeden Kanal eines eingelassenen Teilnehmers an
  `TurnServer`. Deshalb funktionieren Kameras und Sprache überall, wo die Sitzung funktioniert, auch wenn UDP blockiert
  und der Relay-Port von außen geschlossen ist. ICE bietet trotzdem auch direktes UDP an und nimmt es, wenn es
  durchkommt.
  Über TCP verliert eine langsame Strecke die Pakete von Kameras und Sprache nicht, sondern lässt sie warten, und das
  Warten wächst nur. Deshalb lesen der Tunnel des Teilnehmers und das Relay des Gastgebers jeden TURN-Rahmen sofort und
  halten ihn in einer eigenen Warteschlange (`RelaySendQueue`): Ein Datagramm, das dort länger als 150 ms gewartet hat,
  wird verworfen (die Sprache überbrückt die Lücke mit ihrer Fehlerkorrektur, das Video mit dem nächsten Schlüsselbild);
  Anfragen und Antworten nie. Der Sendepuffer des Systems für Relay-Streams beträgt 64 KiB, damit sich das Warten dort
  nicht versteckt, und eine Antwort des Relays an einen langsamen Client hält das Lesen dessen, was er sendet, nie auf.
  Der gemeinsame Stream kann erst stehen, nachdem die erste WebRTC-Verbindung die Suche nach dem Relay aufgegeben hat
  (ein Treffen über den Rendezvous-Server dauert Sekunden). Deshalb baut die anbietende Seite eine Verbindung, die
  scheitert (ICE oder DTLS) oder nicht binnen 20 Sekunden zustande kommt, nach 3, 6, 12, 24 und dann alle 30 Sekunden
  neu auf; ihr neues Angebot trägt eine andere Sitzungskennung in der `o=`-Zeile (das DTLS-Zertifikat gibt es einmal
  pro Prozess) und ersetzt die Verbindung der antwortenden Seite.
- **TURN** (Sitzungsport + 1): das Relay `Golether.Transports.Relay` für WebRTC (RFC 5766 über TCP, Weiterleitung über
  UDP). Einen eigenen Port brauchen nur Teilnehmer früherer Versionen. Die Zugangsdaten des Relays werden für eine
  Sitzung erzeugt und erreichen einen Teilnehmer erst im Willkommen nach dem Einlass; das Relay leitet Pakete nur an
  Adressen weiter, für die der Client eine Berechtigung angelegt hat. Für die Adressen des Gastgeber-Computers selbst
  (Loopback), für Broadcast- und Multicast-Adressen (die Broadcast-Adresse eines Netzes des Gastgebers eingeschlossen)
  und für die reservierten Blöcke `0.0.0.0/8` und `240.0.0.0/4` gibt es keine Berechtigung, und Datagramme an Ports
  unter 1024 werden gar nicht weitergeleitet: Jeder Teilnehmer kennt das Relay-Passwort, und es darf keinen Weg zu den
  Diensten des Gastgebers oder seines Netzes öffnen. Die übrigen Adressen des Gastgebers bleiben erlaubt: Über sie
  erreichen die Kameras eines Teilnehmers den Gastgeber. Ein Teilnehmer hat höchstens 16 Relay-Clients, damit er den
  anderen die Plätze nicht wegnimmt. Eine Zuweisung, die der Client vor
  Ablauf nicht erneuert hat, wird zusammen mit der Verbindung geschlossen, damit verschwundene Clients keinen Platz
  belegen. Die Medien bleiben mit DTLS-SRTP verschlüsselt; der Gastgeber kann sie nicht sehen.
- **Treffen über den Vermittlungsserver**: Hat keine Adresse der Einladung innerhalb von 4 Sekunden geantwortet, trifft
  der Teilnehmer den Gastgeber über den in der Einladung genannten Server: Beide verbinden sich mit dem Server von den
  Ports aus, von denen sie durchschlagen wollen, erfahren die öffentlichen Adressen des jeweils anderen und verbinden
  sich im selben Moment direkt miteinander. Die durchgeschlagene Verbindung trägt dasselbe TLS mit dem fixierten
  Schlüssel; der Gastgeber übergibt solche Verbindungen an seinen `TlsPeerListener` (`Adopt`). Der gewählte Weg wird für
  jeden Stream der Sitzung verwendet. Details: [RendezvousServer.md](RendezvousServer.md).
- **Moderation**: Die Nachricht `moderate` vom Gastgeber schaltet Mikrofon und/oder Kamera eines Teilnehmers aus; das
  Protokoll hat keinen Befehl zum Einschalten. Teilnehmer melden den Zustand ihrer Geräte im Status (`MicrophoneOff`,
  `CameraOff`).

Formate im Detail: [Protocol.md](Protocol.md).

## Synchronisation

Der Zustand der Sitzung (`PlaybackState`): „Im Moment `ReferenceTime` nach der Uhr des Gastgebers war die Position
`Position` und die Geschwindigkeit `Rate`“. Jeder Knoten berechnet die nötige Position selbst:
`Position + (now − ReferenceTime) × Rate`.

- **Uhren.** Ein Teilnehmer schickt `ping/pong`-Proben (6 schnelle, dann eine alle 2 s). Der Versatz
  `((t1 − t0) + (t2 − t3)) / 2` wird aus der Probe mit der kleinsten RTT in einem Fenster von 16 genommen. Solange der
  Versatz unbekannt ist, wird der Zustand nicht auf den Player angewendet.
- **Entscheidungen.** `PlaybackAuthority` beim Gastgeber nimmt die Anfragen aller Teilnehmer in der Reihenfolge ihres
  Eintreffens an (die letzte gewinnt) und vergibt Versionen. Knoten wenden nur neuere Versionen an.
- **Start.** Das Abspielen wird für `now + max(RTT) + 1,5 s` geplant (höchstens 8 s); die Oberfläche zeigt einen
  Countdown.
- **Pause.** Der Auslöser pausiert sofort und schickt sein Bild; die anderen springen dorthin.
- **Kein Befehlsecho.** Die Absichten des Benutzers kommen nur aus Befehlen der Oberfläche; mpv-Ereignisse werden nicht
  weitergeleitet. So wird eine Aktion, die auf fremden Befehl ausgeführt wurde, nie erneut verschickt.
- **Korrektur** (`DriftCorrector`):

| Abweichung | Aktion |
|---|---|
| < 150 ms | nichts (läuft bereits eine Korrektur, bis 50 ms: Hysterese) |
| 150 ms – 2 s | Geschwindigkeit ± bis zu 5 % für 8 s, die Tonhöhe bleibt erhalten |
| > 2 s | ein exakter Sprung; 1,5 s nach einem Sprung keine Korrektur |

- **Filmende.** Erreicht die erwartete Position die Dauer, legt der Gastgeber eine Pause auf dem letzten Bild fest
  (Ursache `Ended`). Ein Follower erwartet nie eine Position jenseits der Dauer und springt oder startet am Ende den
  Player nicht (mpv mit `keep-open` pausiert von selbst). „Abspielen“ am Ende startet den Film von vorn.
- **Puffern.** Die Strategie `WaitForAll`: Puffert ein Teilnehmer und liegt mehr als 2 s zurück, pausiert der
  Gastgeber alle und macht weiter, wenn jeder ≥ 5 s Daten hat. Die Alternative ist `LetLaggardsCatchUp`.
- **Bereitschaft vor dem Start.** Unter `WaitForAll` setzt „Abspielen“ zunächst alle in eine Pause an der nötigen
  Position (Ursache `WaitingForParticipants`), bis jeder Teilnehmer die Datei geöffnet und ≥ 5 s an dieser Position
  geladen hat (nahe dem Filmende: was übrig ist). Dann beginnt die Vorstellung von selbst (`ParticipantsReady`). Der
  Gastgeber kann das Warten überspringen (`PlayNow`), und nach 45 Sekunden endet das Warten von selbst; beides ergibt
  die Ursache `StartedWithoutWaiting`.

## Chat, Reaktionen, der Stift und die Rückkehr

- Chatnachrichten, Reaktionen und Stiftstriche laufen über denselben TLS-Kanal der Sitzung wie die Synchronisation: Der
  Gastgeber prüft den Inhalt, begrenzt die Rate, setzt den geprüften Absender ein und schickt sie an alle. Nichts wird
  auf die Festplatte geschrieben.
- Reaktionen leben 3 Sekunden und werden in einem eigenen transparenten Fenster über dem Video gezeichnet (das
  mpv-Fenster würde sie sonst verdecken). Unter Windows antwortet dieses Fenster beim Hit-Testing mit `HTTRANSPARENT`,
  sodass Klicks auf das Video hindurchgehen. Das Fenster bleibt die ganze Sitzung offen: Die Bindungen eines
  geschlossenen Popups sind inaktiv, und eine verschwundene Reaktion käme beim nächsten Öffnen zurück.
- Dasselbe Fenster bedeckt die ganze Videofläche und trägt `StrokeCanvas`, die Leinwand des Stifts. Solange der Stift
  aus ist, bleibt das Fenster für die Maus durchlässig; wird die Schaltfläche gedrückt, hört
  `ClickThroughWindow.SetClickThrough` auf, `HTTRANSPARENT` zu antworten, und die Leinwand erhält die Zeigerereignisse
  selbst. `DrawingViewModel` sammelt Punkte und schickt sie in Paketen (~60 ms) und zeichnet nur, was der Gastgeber
  zurückgegeben hat, die eigenen Striche eingeschlossen, damit die Reihenfolge bei allen gleich ist.
- Die Koordinaten eines Strichs sind Anteile des *Bildes*, nicht des Fensters: `StrokeCanvas` berechnet das Bildrechteck
  aus dem von mpv gemeldeten Seitenverhältnis (`video-params/aspect`), sodass die eingekreiste Stelle unabhängig von der
  Form der Fenster passt. Die Farbe eines Strichs ist die Teilnehmerfarbe aus `ParticipantColors`, dieselbe wie die des
  Avatars.
- Beim Einlass erhält ein Teilnehmer ein Ticket (`reconnectTicket`), das bis zum Ende der Sitzung gilt. Nach einer
  Unterbrechung versucht `ParticipantReconnector` acht Mal zurückzukommen, mit Pausen von 2, 3, 5, 10, 20 und 30 Sekunden; der
  Gastgeber bestätigt den Eintritt jedes Mal.

## Wechsel des Gastgebers

Der Gastgeber ist die Mitte der Sitzung: Alle sind mit ihm verbunden, er stellt die Datei bereit und hält das Relay,
den Raum am Rendezvous-Server und den Port am Router. Ein neuer Gastgeber übernimmt deshalb nicht nur Rechte: Die
Sitzung zieht zu ihm um.

- `SuccessionRoster` beim Gastgeber hält die Reihenfolge, in der die Teilnehmer beigetreten sind (ein Gerät, das
  zurückkommt, behält seinen Platz), die Teilnehmer, für die ein anderer Gastgeber gebürgt hat, und die Angebote der
  Teilnehmer, die Sitzung zu führen (`HostCandidate`: wie viele Personen seine Sitzungen fassen, die Adressen seines
  Sitzungsports, der Raum, den es am Rendezvous-Server der Sitzung halten wird). `HostSession.GetSuccession` stellt
  den Plan auf (`SuccessionPlan`) und schickt ihn an alle, die dem Gastgeber folgen. Ein Kandidat führt `n` Personen,
  wenn `n` höchstens sein Limit ist (5 auf einem Computer, 3 auf einem Telefon).
- **Übergabe** (`HostSession.HandOverAsync`): Der gewählte Teilnehmer öffnet seine Sitzung (`SessionHosting` mit
  seinem Sitzungsport, dem Rendezvous-Server und der Signalisierung der Sitzung und dem angebotenen Raum), übernimmt
  die Teilnehmer mit `HostSession.Vouch` und antwortet. Die anderen bekommen `move`, und
  `ParticipantReconnector.FollowAsync` bringt sie dorthin. Der Gastgeber geht („Beenden“ oder Schließen des Fensters)
  oder kommt als Teilnehmer zum neuen Gastgeber (Menü einer Kachel). Was gezeigt wird, endet für alle: Die Datei lag
  beim früheren Gastgeber.
- Der neue Gastgeber antwortet und wartet dann, bis der bisherige die Verbindung schließt
  (`ParticipantSession.WaitForReleaseAsync`, höchstens `SessionOptions.ReleaseTimeout`): Wer zuerst schließt, während
  die andere Seite noch sendet, setzt die Verbindung zurück, und die Antwort könnte verloren gehen. Ein Gastgeber, der
  die Verbindung behält, hat die Antwort nicht angenommen: Der Teilnehmer schließt die geöffnete Sitzung und bleibt.
- **Verschwundener Gastgeber**: `ParticipantReconnector.RunAsync` versucht es 40 Sekunden beim Gastgeber und geht dann
  den Plan durch: Der nächste Teilnehmer übernimmt die Sitzung (`IReconnectionClient.TakeOverAsync`), die anderen
  treten ihm bei, und ein Nachfolger, der dreimal nicht antwortet, wird übersprungen. Ein Gastgeber, der danach
  zurückkommt, findet seine Sitzung leer.
- Niemand vergleicht erneut einen Code: Der neue Gastgeber lässt die Teilnehmer ein, deren Schlüssel der frühere
  Gastgeber über den geschützten Kanal genannt hat, und die Teilnehmer fixieren den Schlüssel des neuen Gastgebers,
  den der frühere genannt hat.
- **Tunnel**: Ein AmneziaWG-Tunnel führt von einem Teilnehmer nur zum Gastgeber, daher erreicht ein Teilnehmer, der
  über ihn kam, den neuen Gastgeber womöglich nicht. Der Gastgeber kennt die Adresse, zu der jeder Teilnehmer kam
  (`ParticipantView.ReachedAt`); die Desktop-Anwendung erkennt darunter die Adresse von `golether0`
  (`TunnelWorkflow.IsHostTunnelAddress`) und nennt diese Teilnehmer vor einer Übergabe (`HandOverWarning`). Die
  Übergabe selbst wird nicht verweigert.
- Telefone folgen der Sitzung, übergeben ihre eigene und bieten an, eine mit bis zu 3 Personen zu führen (mit einem Raum
  auf dem Rendezvous-Server der Sitzung, denn ein Telefon hat selten einen offenen Port). Ein Telefon, das die Sitzung
  übernimmt (`ParticipantConnection`), öffnet sie mit `IHostConnection.OpenForSuccession`, und der Bildschirm wechselt
  zur geführten Sitzung. Browser bieten nichts an und folgen nicht (sie verbinden sich nicht neu): Bei einer Übergabe
  erfahren sie, dass die Sitzung endete.

## Einen Ordner zeigen

- `GalleryFolder` (Media.Streaming) durchläuft den gewählten Ordner, ohne Verknüpfungen zu folgen: zuerst die Dateien
  des Ordners in natürlicher Reihenfolge, dann seine Unterordner nacheinander, höchstens 16 Ebenen tief und 100.000
  angesehene Dateien. Er teilt die Dateien in Bilder, zu dekodierende Bilder (HEIC, AVIF, TIFF), Videos und
  RAW-Dateien, die ausgelassen werden.
- `GalleryCatalog` bereitet die Dateien parallel vor. `PictureLayout` liest nur die Kopfdaten und setzt die Bytes,
  die die Teilnehmer erhalten, aus Stücken der Datei zusammen, ohne EXIF/XMP und Kommentare, ohne die Daten nach dem
  Ende eines JPEG und ohne die Metadatenblöcke von PNG, WebP und GIF; die Ausrichtung kommt als minimaler EXIF-Block
  zurück. Zu dekodierende Bilder gehen durch `IFrameExtractor`: `MpvFrameExtractor` startet ein eigenes libmpv ohne
  Fenster mit der Videoausgabe `image` und schreibt ein JPEG nach `data/gallery/<Zeigen>`; ebenso wird ein Bild
  eines Videos zu seinem kleinen Bild. Die Schlüssel sind für jedes Zeigen zufällig, und der Ordner eines Zeigens wird
  an seinem Ende gelöscht.
- `ChunkServer` stellt den Film und über `ISharedFileSet` die Bilder des aktuellen Zeigens nach ihren Schlüsseln
  bereit, in denselben Stücken mit SHA-256; die Hashes der Bilder werden nicht zwischengespeichert.
- `HostSession` ist die Autorität über den gemeinsamen Bildschirm: Sie nummeriert jede Wahl (`show`), führt sie
  nacheinander aus und macht ein Video vor der Ankündigung zum Film (`media` + `state`); ein Bild pausiert den Film.
  Die kleinen Bilder entstehen einmal pro Zeigen, zwei gleichzeitig, über `IThumbnailRenderer` (SkiaSharp in der
  Oberfläche).
- In der Oberfläche hält `GalleryViewModel` den Streifen und das Raster (Zeilen einer virtualisierten Liste, damit
  zweitausend Elemente leicht bleiben), dekodiert Bilder für den Bildschirm über `IPictureDecoder`, behält die letzten
  sechs, holt die Nachbarn im Voraus und fragt ein kleines Bild, das nicht ankam, erneut an (nach 5, 15 und 45
  Sekunden). `FolderBrowserViewModel` ist der Ordnerbrowser des Gastgebers: Die Ordnerauswahl des Systems zeigt keine
  Dateien.
- Ein Bild zeichnet Avalonia (`ZoomableImage`), nicht mpv, daher dient, solange ein Bild gezeigt wird, eine zweite
  Ebene der Reaktionen und Linien im Bild selbst (ein Element kann nicht zwischen Fenstern wechseln), und dort
  erreicht der Zeiger das Bild auf jedem System. Der Zoom ist persönlich: `StrokeCanvas` setzt die Linien nach
  derselben Regel `PictureFrame`, eine Linie bleibt also an ihrem Platz.

## Bereitstellung der Datei

- `MediaDescriptor`: Name, Größe, Stückgröße, eine schnelle Kennung (SHA-256 der Größe und dreier Proben zu 1 MiB).
- `ChunkServer` gibt Stücke mit ihrem SHA-256 aus; der Client prüft Hash und Länge.
- `RemoteChunkSource` entfernt doppelte Anfragen und baut fehlgeschlagene Streams neu auf (8 Versuche; ab dem dritten
  warten sie 0,5, 1, 2 und dann 4 s, sodass eine Unterbrechung der Leitung von etwa zwanzig Sekunden den Player warten
  lässt, statt sein Lesen scheitern zu lassen).
- `CachedMediaReader` hält Stücke im Speicher (LRU, 1 GiB) und liest 32 Stücke im Voraus in Paketen zu 4.
- Die Stücke überdauern eine abgerissene Verbindung: Die Sitzung, die zurückkommt, übernimmt den Cache desselben Films
  (`ChunkCacheKeeper`, derselbe Schlüssel, dieselbe Größe und Stückgröße) und macht damit weiter, statt den Film neu
  zu laden. Der Cache wird freigegeben, wenn das Gerät die Sitzung verlässt oder einer anderen beitritt.
- `MediaReadStream` wird libmpv über `mpv_stream_cb_add_ro` übergeben; ein Lesevorgang wird über `cancel_fn`
  abgebrochen.
- Ein Teilnehmer mit derselben Datei (die schnelle Kennung stimmt überein) spielt sie von der Festplatte.
- **Ladeanzeige.** Der Player meldet, welche Bereiche bereits im Cache sind (`demuxer-cache-state` von mpv), und die
  Zeitleiste zeigt sie mit einer hellen Füllung: Man sieht, wo ein Sprung kein Warten braucht. Für den Gastgeber und
  für einen Teilnehmer mit eigener Kopie der Datei ist die ganze Zeitleiste markiert.
- **Teilen zwischen Zuschauern** (`Media.Streaming.Sharing`): Teilnehmer melden einander, welche Stücke sie haben (den
  Cache im Speicher oder eine ganze lokale Kopie), und geben sie über einen WebRTC-Datenkanal weiter.
  `SwarmChunkSource` nimmt ein Stück von einem Teilnehmer, prüft sein SHA-256 gegen den Hash, den der Gastgeber ohne
  Daten liefert (die Operation GetHash), und lädt das Stück bei jedem Fehler vom Gastgeber. So gibt der Gastgeber jedes
  Stück einmal aus, nicht an jeden Zuschauer.
- **Die Datei lässt Kameras und Stimmen den Vortritt.** Eine Übertragung, die nur auf Verluste reagiert, füllt zuerst
  die Warteschlange des Routers, und Sprachpakete, die später als der Jitterpuffer (300 ms) ankommen, werden verworfen:
  Der Film läuft, während sich die Teilnehmer weder sehen noch hören. Deshalb wartet jedes Stück, das ein Teilnehmer
  anfordert (beim Gastgeber oder bei einem anderen Teilnehmer) oder einem anderen Teilnehmer sendet, auf
  `TransferPacer`; dessen Rate setzt `TransferRateController` nach den Umlaufzeiten der Uhrproben (alle 0,5 s) und hält
  die Warteschlange auf der Leitung unter 80 ms. Der Teilnehmer meldet die Rate in seinem Status, und der Gastgeber
  schreibt ihm die Stücke in Teilen von 16 KiB mit dieser Rate, sodass sie den Computer gleichmäßig verlassen statt in
  Schüben von 256 KiB.
- **Das letzte Wort haben die Kameras.** Ihre Verbindung kann einen anderen Weg nehmen als die Datei (über das Relay des
  Gastgebers, in einer eigenen TCP-Verbindung) und in einer Warteschlange stehen, die die Uhrproben nicht sehen. Deshalb
  bewertet `MediaPathMonitor` jede ihrer Messungen (alle 2 s): 5 % Verluste, eine Umlaufzeit 150 ms über der üblichen
  oder überhaupt 1,5 s bedeuten, dass sie leidet. Dann wird die Datei auf die Hälfte der Rate begrenzt, mit der sie
  tatsächlich lief (`TransferCap`); die Grenze wächst mit jeder guten Messung um ein Zehntel und fällt weg, sobald sie
  die Datei nicht mehr bremst. Beide Seiten tun das: der Teilnehmer für das, was er lädt und weitergibt, der Gastgeber
  für das, was er diesem Teilnehmer sendet. Die übliche Umlaufzeit wird vergessen, wenn die Verbindung neu aufgebaut
  wird, denn die neue kann einen anderen Weg nehmen.
- **Der Film geht vor.** Auf einem langen Weg (ein anderer Kontinent, ein Mobilfunknetz) sehen die Umlaufzeiten und
  die Kameras ständig schlecht aus, was auch immer die Datei tut, und die Grenzen oben sanken auf ihre niedrigste Rate
  (1 Mbit/s), weit unter der Bitrate eines Films: Eine Sekunde Film brauchte mehrere Sekunden. Darum halten beide
  Seiten eine Untergrenze (`PlaybackFloor`): Der Film wird nie unter das 1,5-Fache seiner mittleren Bitrate (Größe
  durch Dauer) gebremst, und ein Teilnehmer, dessen Player weniger als 10 s voraus hat, auf Daten wartet oder den Film
  noch nicht geöffnet hat, bekommt die Stücke ganz ohne Grenze. Die Kameras nehmen, was der Film übrig lässt.

## Sicherheit

- **Gerät:** ECDSA P-256 und ein selbstsigniertes Zertifikat; `PeerId` = SHA-256 der SubjectPublicKeyInfo. Der
  Schlüssel liegt in `identity/device.key` unter DPAPI (Windows) oder mit Modus 600 (Linux/macOS, bis zum Umzug nach
  libsecret/Keychain).
- **Einladung:** `golether://join/v1/<base64url JSON>` mit dem Fingerabdruck des Gastgebers, Adressen, einem
  128-Bit-Token und einer Ablaufzeit; der Gastgeber behält nur den Hash des Tokens. Token und Ablaufzeit stehen im JSON
  zuerst: Alles andere ist in jeder Einladung einer Sitzung gleich, so unterscheidet sich eine neue Einladung ab den
  ersten Zeichen.
  - *Zwei Schreibweisen.* Der **Schlüssel** (`golether://…`) wird in die Anwendung eingefügt, der **Link**
    (`https://golether.github.io/join/#…`) ist in jedem Messenger anklickbar; der Inhalt ist derselbe. Das
    Einladungsfenster gibt sie als zwei Einladungen mit eigenen Token aus: Der Link lebt 15 Minuten, der Schlüssel
    15 Minuten oder eine Stunde. `InviteRegistry` gibt nichts aus, was länger als eine Stunde lebt.
  - *Eine für die ganze Runde.* Alle, die der Gastgeber eingeladen hat, treten mit einer Einladung bei, bis sie abläuft
    oder 16 Anfragen gebracht hat (`InviteRegistry.MaxUses`, die Grenze für einen durchgesickerten Link). Nicht die
    Einladung lässt Menschen herein, sondern der Gastgeber, der jeden bestätigt.
  - *Die Gültigkeit wird nur beim Eintritt geprüft* (vom Teilnehmer vor dem Verbinden, vom Gastgeber in
    `InviteRegistry.TryUse`): Ein eingelassener Teilnehmer bleibt in der Sitzung und kommt nach einer Unterbrechung mit
    dem Ticket zurück, nicht mit der Einladung.
  - *Entfernt und abgelehnt.* Der Gastgeber merkt sich das Gerät zusammen mit der Nummer der letzten bis dahin
    ausgegebenen Einladung (`HostSession._turnedAway`). Diese Einladungen lassen dieses Gerät nicht mehr herein,
    funktionieren aber für die anderen weiter; eine später erstellte Einladung schon. Das ist keine Sperre, und ein
    Gastgeber, der einfach nicht rechtzeitig geantwortet hat, hat niemanden abgelehnt. Das Gerät bekommt den Grund
    sofort, ohne dass der Gastgeber gefragt wird. Ein eingelassener Teilnehmer, den der Gastgeber entfernt hat oder
    dessen Sitzung der Gastgeber beendet hat, bekommt den Grund in einer eigenen Meldung angezeigt
    (`ISessionService.ClosedByHost`): Die Ereignisliste verschwindet zusammen mit der Sitzung.
- **Verbindung:** Der Teilnehmer fixiert den Schlüssel des Gastgebers während des TLS-Handshakes. Der Gastgeber nimmt
  jedes Zertifikat an, berechnet die `PeerId`, prüft das Token (vertraute Kontakte brauchen keines) und fragt den
  Benutzer.
- **Prüfcode:** drei Wörter und eine Zahl aus beiden `PeerId`, dem Kontext und einer Zufallszahl jeder Seite; die
  Seiten vergleichen ihn per Sprache. Der Teilnehmer legt sich auf seine Zahl fest, bevor der Gastgeber seine nennt,
  und gibt sie danach preis (`SasCommitment`), sodass ein Mann in der Mitte nicht nach Schlüsseln suchen kann, die
  beiden Seiten denselben Code geben: Er hat einen Versuch pro Anlauf. Eine Seite der Protokollversion 1, die keine
  Zahlen hat, wird abgewiesen. Die Wörter werden in der Sprache jeder Seite angezeigt (siehe „Sprachen der
  Oberfläche“).
- **Die Datei** wird nur eingelassenen Teilnehmern gegeben; verlässt ein Teilnehmer die Sitzung, wird er entfernt oder
  verbindet er sich neu, werden seine Datenstreams geschlossen.
- **Kameras und Sprache** werden mit DTLS-SRTP verschlüsselt. `webrtcbin` prüft das Zertifikat der Gegenseite nicht
  gegen den Fingerabdruck aus dem SDP, daher tut `WebRtcPeer` das selbst: Das SDP kommt nur über den geschützten Kanal
  der Sitzung, keine Bilder und kein Ton werden gesendet (`valve`) oder angenommen, bis das Zertifikat passt, und bei
  einer Abweichung wird die Verbindung getrennt. Fremde STUN/TURN-Server werden nicht verwendet; nennt die Einladung
  einen Vermittlungsserver, dient sein UDP-Port als STUN-Server der Sitzung (`IConferenceMedia.SetStunServer`), und die
  Kameras gehen ebenfalls direkt durch das NAT.
- **Eine ausgeschaltete Kamera oder ein ausgeschaltetes Mikrofon** wird freigegeben: Das Gerät wird gestoppt, nicht nur
  stummgeschaltet.
- **Eingehende Daten** (JSON, Pakete, Konfigurationen, Dateinamen) werden geprüft und in der Größe begrenzt.

## AmneziaWG-Tunnel

- Der Gastgeber hält eine Schnittstelle `golether0` mit dem Subnetz `10.64–127.x.0/24`; jeder Teilnehmer ist ein
  `/32`-Peer.
- Ein Angebot: der öffentliche AWG-Schlüssel, Adressen, die zugewiesene Adresse, die gemeinsamen Parameter
  `S1/S2/H1–H4`, ein ephemerer P-256-Schlüssel, eine Ablaufzeit, das Gerätezertifikat, eine Signatur. Eine Antwort:
  dasselbe von der Seite des Teilnehmers.
- PSK = SHA-256(ECDH(ephemere P-256-Schlüssel)); er geht nie über das Netz.
- Private Schlüssel verlassen das Gerät nicht; Geheimnisse in der Datenbank schützt `ISecretProtector`.
- Ein Tunnel wird mit `amneziawg.exe /installtunnelservice` (Windows) oder `awg-quick up` (Linux/macOS) aufgebaut. Die
  Konfiguration wird in einem mit AmneziaVPN kompatiblen Format exportiert.
- **Eigene Engine.** Unter Windows hat die Anwendung ihr eigenes AmneziaWG: Es ist nicht Teil des Anwendungspakets,
  sondern wird bei Bedarf als Komponente `Tunnel` heruntergeladen (die Schaltfläche „Installieren“ im Tunnelfenster).
  Es ist das offizielle Paket `amneziawg-<arch>-3.1.0.msi`, fixiert durch SHA-256 und Größe, aus dem `msiexec /a`
  `amneziawg.exe`, `awg.exe` und `wintun.dll` nach `data/components/tunnel/<version>/amneziawg` extrahiert. Nichts wird
  ins System installiert, und das Entpacken braucht keine Administratorrechte. `ComponentLocator` sucht absichtlich
  **nicht** nach einem vom Benutzer installierten AmneziaWG: Golether ruft nur seine eigene Kopie auf, sodass der
  Systemclient und seine Tunnel unberührt bleiben. Ohne die Komponente fällt `AwgCliOptions.WindowsExecutable` auf den
  Pfad in Program Files zurück. Das erhöhte Hilfsprogramm `--tunnel-helper` berechnet denselben Pfad, sodass beide
  Seiten dasselbe Programm aufrufen. Der Pfad wird **vor jedem Aufruf** ermittelt
  (`AwgCliOptions.FindCarriedExecutable`), nicht einmal beim Start: Die Komponente lässt sich ohne Neustart der
  Anwendung installieren. Installiert wird sie aus dem Tunnelfenster, das die Komponentenkarte zeigt; ohne die Engine
  geben `UpAsync` und `DownAsync` sofort einen klaren Fehler statt eines gescheiterten Prozessstarts.
- **Mit Administratorrechten laufen nur geschützte Kopien.** Der Tunneldienst läuft als SYSTEM, startet die Engine und
  liest die Konfiguration bei jedem Start, während jedes Programm des Benutzers in den Datenordner schreiben kann.
  Deshalb startet das Hilfsprogramm (oder die Anwendung selbst, wenn sie als Administrator läuft) die Engine nie von
  dort: `ProtectedTunnelFiles` kopiert sie nach `Program Files\Golether Tunnel\engine`, das nur Administratoren ändern
  können, und prüft jede kopierte Datei gegen das in die Anwendung eingebaute SHA-256 des offiziellen Pakets der
  Version 3.1.0 (`AmneziaWgBundle.FileHashes`). Die Konfiguration wird gelesen, nur mit den Schlüsseln neu geschrieben,
  die Golether kennt (keine Befehle beim Hochfahren), und daneben in `configurations` abgelegt, lesbar nur für
  Administratoren und das System, denn sie enthält einen privaten Schlüssel. Eine abweichende Datei stoppt die Änderung
  mit der Meldung, dass die Engine ersetzt wurde. Ein von einem Administrator nach Program Files installiertes
  AmneziaWG wird so gestartet, wie es ist. Wenn der letzte Tunnel abgebaut wird, wird der Ordner entfernt: Nichts von
  Golether bleibt in Program Files.
- **Dieselbe Regel unter Linux und macOS.** `awg-quick` führt die Befehle einer Konfiguration (`PostUp` und Ähnliches)
  als root aus, daher bekommt es nie die Datei des Datenordners. `pkexec` oder `osascript` startet ein kurzes festes
  Skript (`QuickScript`), das die Konfiguration nach `/etc/amnezia/amneziawg` kopiert, wohin nur root schreibt, die
  Kopie Zeile für Zeile gegen die Schlüssel prüft, die Golether schreibt, und `awg-quick` mit der Kopie startet; eine
  Zeile mehr, und nichts läuft. Was geprüft wird, ist das, was läuft. „Up“ baut zuerst einen Tunnel gleichen Namens
  ab, mit einer einzigen Passwortabfrage.
- Der Adressbereich der Tunnel `10.64–127.x.0/24` ist so gewählt, dass er sich nicht mit typischen Heimnetzen
  (`192.168.x`, `10.0.0.x`) und vom Benutzer selbst aufgebauten Tunneln überschneidet.
- **Öffentliche Adresse und NAT-Traversal** (`NatTraversal`). Vor dem Erstellen eines Angebots und vor dem Annehmen
  einer Antwort öffnet eine Seite einen UDP-Socket auf dem Port des künftigen Tunnels und fragt öffentliche STUN-Server,
  wie dieser Port von außen aussieht. Die Adresse kommt nur in das Paket, wenn zwei Server **denselben** Port genannt
  haben: Verschiedene bedeuten ein symmetrisches NAT, und eine solche Adresse ist nutzlos. Dann schickt jede Seite
  einige Pakete von demselben Port an die Adressen der anderen: Das erste Paket wird vom anderen Router verworfen,
  öffnet aber ein Loch im eigenen, und der Handshake kommt durch. Der Socket wird direkt vor dem Start des Tunnels
  geschlossen: Die Zuordnung im Router lebt merklich länger.
- Die Liste der STUN-Server wird im Konstruktor von `TunnelWorkflow` übergeben; eine leere Liste schaltet jede Anfrage
  nach außen ab (die Tests arbeiten so, und es lässt sich für die Privatsphäre tun).
- **Ein Tunnel lebt so lange wie die Anwendung.** Die Namen der aufgebauten Schnittstellen werden in
  `data/tunnels/raised.txt` geschrieben; beim Beenden baut `AppServices.DisposeAsync` sie ab (höchstens zwei Minuten;
  das Ablehnen der Administratorabfrage hält das Beenden nicht auf). Die Datei übersteht einen Absturz, sodass ein
  vergessener Tunnel beim nächsten Start entfernt wird, und das Tunnelfenster hat die Schaltfläche „Tunnel abbauen“, um
  nicht bis zum Beenden zu warten. Tunnel, die Golether nicht aufgebaut hat, bleiben unberührt: Die Datei listet nur die
  eigenen.
- Der Port der Schnittstelle wird aus 40000–60000 **mit einer Prüfung, ob er frei ist,** gewählt: Der Bereich
  überschneidet sich mit den Ports, die Windows an beliebige Programme vergibt, und ein belegter Port bedeutete sowohl
  einen gescheiterten Tunnel als auch keine Möglichkeit, die öffentliche Adresse zu erfahren.

## Sprachen der Oberfläche

Alles, was der Benutzer liest (Bildschirme, Dialoge, Fehlermeldungen, Sitzungsereignisse, der Diagnosebericht), kommt
aus den Sprachpaketen `Sources/Core/Golether.Localization/Languages/<code>.json`: ein flaches Objekt „Schlüssel → Text“,
in dem `Language.Code` und `Language.Name` die Sprache benennen (`en` ist „English“, `de` ist „Deutsch“, `ru` ist
„Русский“). Die Anwendung bringt Englisch, Deutsch, Spanisch, Französisch, Portugiesisch und Russisch mit. Die Pakete
sind in die Assembly eingebettet; `LanguageCatalog` findet sie selbst. Englisch ist die Standardsprache und die Quelle
der Texte, die einer anderen Sprache fehlen.

Wie es gebaut ist:

- `ILanguagePack` ist eine Strategie: die Texte einer Sprache. `Localizer` sucht einen Schlüssel im Paket der aktuellen
  Sprache, dann im englischen, dann gibt er den Schlüssel selbst zurück (die Lücke ist sichtbar, der Bildschirm bricht
  nicht). Er fragt nie, welche Sprache aktiv ist.
- `Texts` (`Texts.Get(key)`, `Texts.Format(key, values)`) ist der Zugang für Code ohne View-Model: Ausnahmen,
  Sitzungsereignisse, Hinweise. `Texts.Scope(...)` gibt einem Arbeitsfluss eine eigene Sprache (die Tests brauchen das).
- XAML: `Text="{loc:Loc Main.Title}"`, mit Wert: `{loc:Loc Key=Main.Device, Arg={Binding Fingerprint}}`. Die Bindung
  geht über `LocalizationSource`, sodass sich jeder Text beim Sprachwechsel sofort ändert, ohne Neustart. Texte, die
  View-Models selbst zusammensetzen, werden in `MainWindowViewModel.RefreshTexts` neu gelesen.
- Schlüssel, die von einer Aufzählung abhängen, werden aus ihren Werten gebildet: `Session.Reject.<RejectReason>`,
  `Session.Playback.<PlaybackCause>`, `Component.Source.<ComponentSource>`, `Component.Stage.<InstallStage>`,
  `Log.Level.<LogLevel>`. Tests stellen sicher, dass jeder Wert in jeder Sprache einen Text hat.

Die Wahl der Sprache (`LanguageService`, die Einstellung `ui.language` in der Tabelle `Settings`):

1. Erster Start: Die Datenbank hat keine Sprache, daher wird die Sprache des Betriebssystems
   (`CultureInfo.CurrentUICulture`) genommen, wenn es ein Paket dafür gibt, unabhängig von der Region (`de-CH` bekommt
   Deutsch, `pt-BR` Portugiesisch), sonst Englisch. Das Ergebnis wird gespeichert und sofort in der Liste der Sprachen
   angezeigt.
2. Spätere Starts: Die Sprache wird aus der Datenbank gelesen; das System wird nicht mehr gefragt.
3. Der Benutzer wählt die Sprache im Einstellungsfenster (die Flagge `Assets/Flags/<code>.png` und der Name der Sprache
   in dieser Sprache); die Wahl wird mit der Schaltfläche „Übernehmen“ angewendet, sofort für jeden Text, und gespeichert.

Der Monitor des Servers verwendet dieselben Pakete (die Schlüssel `Monitor.*`) und dieselben Flaggen; er speichert seine
Wahl in `config/monitor.json` des Serverordners.

Die Wörter des Prüfcodes werden übersetzt: `VerificationCode` hält drei Wortnummern (0–63) und eine Zahl, und jedes
Paket benennt dieselben 64 Dinge in derselben Reihenfolge (`Verification.Word.00` … `Verification.Word.63`). Der Code
ist daher auf beiden Seiten derselbe, welche Sprachen sie auch haben, und zwei Menschen mit verschiedenen
Oberflächensprachen sehen Übersetzungen der Wörter des anderen.

Was nicht von der Sprache der Oberfläche abhängt:

- über das Netz gehen Gründe, keine Texte: `rejected` trägt einen `RejectReason`, `bye` hat keinen Text; der Leser
  formuliert den Grund in seiner eigenen Sprache (Gastgeber und Teilnehmer können verschiedene Sprachen verwenden);
- das Hilfsprogramm für Tunnel und Firewall (ein eigener Prozess mit Administratorrechten) kennt keine Sprache: Es
  meldet Fakten (Programm, Exitcode, Ausgabe), und die Anwendung macht daraus Worte (`TunnelHelper.DescribeFailure`);
- Meldungen des Betriebssystems und von .NET (`Win32Exception`, `HttpRequestException`) und die Ausgabe externer
  Programme werden so gezeigt, wie sie sind; Protokollmeldungen für Entwickler (`ILogger`) bleiben englisch, nur die
  Kennzeichnung der Ebene in einer Protokollzeile wird übersetzt.

## Projektseite, Beitritt per Link und eine einzige Instanz

Die Seite `Sources/Apps/Golether.Pages` (GitHub Pages, die Adressen stehen in `ProjectSite`) ist eine Bequemlichkeit,
keine Abhängigkeit: Ein Schlüssel funktioniert ohne sie, der Vermittlungsserver lässt sich von Hand eintragen, die
Update-Quelle lässt sich ersetzen.

- **Einladungslink.** `join/` liest die Einladung nach dem `#` (der Browser schickt diesen Teil nicht an den Server),
  zeigt den Namen der Sitzung und den des Gastgebers und geht zu `golether://join/v1/…`. Die Seite lädt nichts von
  anderen Servern und schickt nichts irgendwohin (`Content-Security-Policy`), und sie entfernt die Einladung sofort aus
  der Adressleiste. Ein zweiter Link im selben Tab lässt die Seite neu laden, sodass sie nie die vorige Einladung
  weitergibt.
- **Das Schema `golether://`** wird bei der Installation registriert: Windows nutzt `Software\Classes\golether`
  (Inno Setup, `HKA`), macOS `CFBundleURLTypes` in `Info.plist`, Linux `MimeType=x-scheme-handler/golether` in der
  `.desktop`-Datei.
- **Eine einzige Instanz** (`SingleInstance`): Ein benannter Mutex pro Benutzer und Datenordner entscheidet, wer zuerst
  da ist; ein zweiter Start übergibt seine Argumente dem ersten über eine benannte Pipe, die nur dem aktuellen Benutzer
  offensteht, und endet. Die Nachricht ist in der Größe begrenzt und wird als kurze Liste von Zeichenketten gelesen.
  Unter macOS kommt ein Link als Ereignis (`IActivatableLifetime`).
- **Ein Beitritt ist nie stillschweigend.** Jede Seite kann `golether://` öffnen, daher liest
  `MainWindowViewModel.OfferInviteAsync` zuerst die Einladung und fragt dann: „Der Sitzung beitreten?“ oder, wenn eine
  Sitzung läuft, „Zu einer anderen Sitzung wechseln?“. Die Namen in der Frage stammen aus der Einladung, also von ihrem
  Ersteller; wer der Gastgeber wirklich ist, bestätigen der fixierte Schlüssel und der Prüfcode.
- **Adresse des Vermittlungsservers** (`RendezvousMode`): „Automatisch“ heißt, `RendezvousDirectory` liest
  `config.json` der Seite (bis zu 5 Sekunden, bis zu 4 KiB), sonst nimmt es die letzte gute Antwort aus der Einstellung
  `network.rendezvousDirectory`, sonst läuft die Sitzung ohne Server, und der Gastgeber sieht ein Ereignis dazu;
  „Direkt“ heißt kein Server; „Eigener Server“ heißt die Adresse aus der Einstellung `network.rendezvousServer`. Die
  Adresse in der Datei ist mit `EndpointSeal` versiegelt (AES-256-GCM, der Schlüssel ist in die Anwendung eingebaut):
  Das ist eine Maske gegen Scanner, kein Geheimnis, denn der Schlüssel steht im offenen Quellcode, und die Adresse ist
  Teil jeder Einladung. Eine gefälschte Datei könnte einem fremden Server zeigen, wer wen trifft, und das Treffen
  verderben, aber keine Sitzung lesen und sich nicht als Gastgeber ausgeben: Der Teilnehmer fixiert den Schlüssel des
  Gastgebers aus der Einladung. Den Text für die Datei erzeugt das Werkzeug des Eigentümers `Golether.AdminSettings`
  (ein eigenes Repository) mit einer eigenen Kopie des Algorithmus; `EndpointSealTests` bewahrt ein Muster seiner
  Ausgabe.

## Updates und Berichte

- `UpdateService` liest das Manifest von der Projektseite (`updates.json`) oder von der Adresse in den Einstellungen
  (`updates.url`, nur `https://` oder eine lokale Adresse) und vergleicht die Version. Die Anwendung meldet eine neue
  Version mit einer Leiste, deren Schaltfläche die Downloadseite öffnet (das Feld `page` der Version, sonst `url`); das
  Häkchen „Diese Version ignorieren“ speichert die Version in `updates.ignoredVersion`, und die Prüfung wird mit der
  Einstellung `updates.check` abgeschaltet. Nichts wird von selbst heruntergeladen oder installiert. Das Herunterladen
  mit SHA-256-Prüfung (`DownloadAsync`) ist noch im Dienst, aber die Oberfläche ruft es nicht auf; ohne Hash im
  Manifest verweigert es.
- `FileLogProvider` schreibt das Protokoll nach `data/logs/golether-<date>.log` (7 Tage, bis zu 8 MiB pro Tag) und
  schneidet lange hexadezimale Zeichenketten, Schlüssel und Relay-Passwörter heraus.
- Eine unbehandelte Ausnahme, an der die Anwendung gestoppt hat, und Fehler von Hintergrundaufgaben, auf die niemand
  gewartet hat, erreichen ebenfalls das Protokoll (`App.LogCrashes`): Nach einem Absturz gibt es etwas, das man einem
  Bericht beilegen kann.
- `DiagnosticReport` baut daraus den Bericht: Version, System, Komponenten, der Zustand der Sitzung (ohne den Dateinamen)
  und das Ende des Protokolls.
- Das Installationsprogramm (`Scripts/App/golether.iss`, Inno Setup) fragt, für wen installiert wird: „nur für mich“
  (Standard) installiert nach `%LOCALAPPDATA%\Programs\Golether` ohne Administratorrechte, mit den Daten in `data`
  innerhalb der Installation; „für alle“ installiert nach `C:\Program Files\Golether`, legt `golether.shared` neben
  `golether.install`, und die Daten jedes Benutzers liegen in `%LOCALAPPDATA%\Golether`. Die Wahl ist eine Seite des
  Assistenten: Inno Setup kann seine Rechte nicht auf halbem Weg ändern, daher startet „für alle“ die Installation mit
  Administratorrechten neu (`/ALLUSERS`). Der Assistent spricht Englisch, Deutsch, Spanisch, Französisch, Portugiesisch
  und Russisch: Die Sprache von Windows ist vorausgewählt, Englisch, wenn der Assistent sie nicht spricht. Die Bilder
  mit dem Logo zeichnet `Scripts/Assets/generate-installer-art.ps1`. Persönliche Daten werden nie überschrieben und nur
  mit gesonderter Zustimmung entfernt. Das Installationsprogramm des Vermittlungsservers
  (`Scripts/Server/golether-server.iss`) ist genauso gebaut, installiert aber immer für alle Benutzer.

## Daten

Die Anwendung ist eigenständig: `AppDataPaths` sucht die Markierung `golether.install` im Programmordner und bis zu drei
übergeordneten Ordnern (die Pakete legen sie in die Wurzel von `Golether/`, neben `app/` oder `Golether.app`) und hält
alles in `data` daneben; ohne die Markierung (ein Build aus `bin`) in `data` neben der ausführbaren Datei. Das
Benutzerprofil wird nicht verwendet, außer bei einer Installation „für alle Benutzer“ (die Markierung
`golether.shared`), wo ein gewöhnlicher Benutzer nicht schreiben darf; die Daten früher Builds aus
`%LOCALAPPDATA%\Golether` werden einmal verschoben. `GOLETHER_DATA_DIR` überschreibt den Pfad für Entwicklung und Tests.

| Tabelle | Inhalt |
|---|---|
| `Contacts` | bekannte Geräte: Name, Vertrauensflag, letzte Adresse, Zeit |
| `HostTunnelInterfaces` | geschützte Schlüssel und Parameter der Schnittstelle des Gastgebers |
| `Tunnels` | Angebote und Tunnel: Rolle, Status, Adresse, Peer, geschützte Geheimnisse |
| `Settings` | Einstellungen (Benutzername, Sprache der Oberfläche `ui.language`, Lautstärke, Geräte) |

Das Schema wird durch Migrationen beim Start der Anwendung oder über `Golether.Dbs.SQLite.DbMigrator` erstellt.

## Golether im Browser (Prototyp)

`Sources/Apps/Golether.Browser` führt dieselben `HostSession` und `ParticipantSession` im Browser aus: .NET, nach
WebAssembly übersetzt, mit den Teilen des Browsers darunter. Nichts wird installiert, und es gibt kein Konto: Man
öffnet die Seite, wählt eine Datei und schickt den Link.

- **Transport.** Ein Browser kann weder eine TCP-Verbindung öffnen noch auf einem Port lauschen, daher ist jeder Strom
  einer Sitzung (Control, MediaData) ein Datenkanal einer WebRTC-Verbindung (SCTP über DTLS). `DataChannelStream`
  macht aus den Nachrichten eines Kanals den Strom, den die Sitzungen lesen; `WebRtcListener` und `WebRtcConnector`
  ersetzen Listener und Connector von TLS. Relay-Ströme werden nicht verwendet: Ein Browser hat ein eigenes ICE.
- **Treffen.** Die Seiten reichen einander die Beschreibungen der Verbindung (SDP und ICE-Kandidaten) über den
  WebSocket des Rendezvous-Servers weiter ([RendezvousServer.md](RendezvousServer.md)); STUN kommt vom selben Server.
  Film, Steuerung und Chat gehen direkt zwischen den Browsern.
- **Wer am anderen Ende ist.** Der Geräteschlüssel ist ECDSA P-256 von WebCrypto, nicht exportierbar und in IndexedDB
  der Seite abgelegt; die `PeerId` wird wie auf dem Desktop berechnet. Nach dem DTLS-Handshake signiert jede Seite die
  Fingerabdrücke beider DTLS-Zertifikate und den Raum ([Protocol.md](Protocol.md)): Der Gast vergleicht den Schlüssel
  mit der Einladung, der Gastgeber erfährt die `PeerId` des Gastes. Ein Server, der die Beschreibungen vertauscht,
  brächte ein anderes DTLS-Zertifikat, und die Signatur hielte nicht. Danach ist alles wie in der Anwendung: der
  Bestätigungscode mit Festlegung, die Zulassung durch den Gastgeber, die Grenzen einer Einladung.
- **Datei und Player.** Die Datei des Gastgebers wird an Ort und Stelle gelesen (`Blob.slice`), über `OpenedFiles` wie
  auf dem Telefon, und in denselben Stücken von 256 KiB mit SHA-256 ausgeliefert. Das `<video>`-Element eines Gastes
  fragt den Service Worker der Seite nach `stream/<n>`; der Worker nimmt die Bytes aus dem Cache der Sitzung: das
  Gegenstück zum Protokoll `golether://` von libmpv. Das Filmelement ist das `<avbridge-video>` von avbridge
  (`Vendor/README.md` des Projekts): MP4 und WebM spielt der Browser selbst ab, MKV wird für ihn umverpackt, und AVI
  sowie Ton, den Browser nicht dekodieren (AC-3, DTS), dekodiert libav.js in WebAssembly. Die Tonspur wählt jede Seite
  für sich, wie in den Anwendungen; eine Datei, deren Video nicht dekodiert werden kann, wird mit einer Meldung
  abgelehnt, die auf die Anwendung verweist.
- **Bildschirme.** Die Seite zeichnet Avalonia (`Avalonia.Browser`) wie das Hauptfenster der Desktop-Anwendung: Thema,
  Leisten und Zeitleiste sind die Dateien von `Golether.UI`, ein zweites Mal kompiliert, und Chat, Striche, Tonspuren,
  Lautstärke, Kacheln und die Sprachen mit ihren Flaggen sind die View-Modelle von `Golether.Client`. Das Filmelement
  liegt unter der Leinwand von Avalonia, die überall durchsichtig bleibt, wo kein Steuerelement malt: Knöpfe, Striche
  und Reaktionen werden über den Film gezeichnet, und ein Klick auf den Film startet oder pausiert ihn. Die Bilder der
  Kameras werden etwa zwölfmal pro Sekunde in die Kacheln kopiert, so wie der Desktop seine Bilder zeichnet.
- **Kameras, Stimme und Austausch.** `Golether.Media.Conference.Browser` ist das `IConferenceMedia` eines Browsers:
  Die Entscheidungen (wer anbietet, welche Signale angenommen werden, wann eine gescheiterte Verbindung neu aufgebaut
  wird, der Sparstrom, wer spricht) trifft .NET nach den Regeln der Anwendungen (`SignalRules`, `ConnectionRules`,
  `VideoQualityPolicy`, `VoiceActivityDetector`), getestet ohne Browser; `conference.js` hält nur die
  `RTCPeerConnection`s, die Spuren und die Datenkanäle. Je zwei Teilnehmer haben eine eigene Verbindung, wie auf dem
  Desktop, mit VP8 und Opus vorn und dem Kanal `golether`, daher tauschen die Zuschauer Stücke des Films wie in den
  Anwendungen aus. Der Browser prüft das DTLS-Zertifikat gegen den Fingerabdruck der Beschreibung, die nur über die
  authentifizierte Sitzung ankommt. Das Relay des Gastgebers kann ein Browser noch nicht nutzen: Ein Paar ohne direkten
  Weg sieht keine Kameras, und seine Stücke kommen vom Gastgeber. Kamera und Mikrofon werden beim Klick auf
  „Erstellen“ oder „Beitreten“ angefragt, wie es ein Telefon verlangt; die Seite einer Sitzung hält den Bildschirm an.
- **Einladung.** Der Gastgeber hat keine Adresse, daher trägt seine Einladung nur den Raum (`endpoints` ist leer). Der
  Link ist die Adresse der Seite mit der Einladung nach `#`; die Seite nimmt sie sofort aus der Adresszeile.
- **Gemischte Treffen.** Die Anwendungen sprechen denselben Transport: `Golether.Transports.WebRtc` hält den Raum
  eines Anwendungs-Gastgebers in der Signalisierung (`WebRtcSessionHost`) und trifft einen Gastgeber als Gast
  (`WebRtcSessionConnector`); `GStreamerDataLink` baut die Verbindung mit einem `webrtcbin` nur aus Datenkanälen
  und öffnet keinen Kanal, bevor das DTLS-Zertifikat der Gegenseite zum Fingerabdruck ihrer Beschreibung passt. So
  nimmt ein Gastgeber auf dem Computer oder Telefon Gäste aus dem Browser an, eine Anwendung tritt einem
  Browser-Gastgeber bei, und zwei Anwendungen, die kein anderer Weg verbunden hat, versuchen zuletzt diesen. Die Adresse
  der Signalisierung kommt aus `config.json` der Projektseite (`signal`, ein verschlüsseltes `host:port`), nur im Modus „Automatisch“: Mit einem
  privaten Treffpunkt-Server hat die Einladung keinen Browser-Weg, und die Seite sagt das.
- **Grenzen des Prototyps.** Zeichnen, ein eigener Avatar und Untertitel sind Funktionen der Anwendung: Der Stift bleibt
  gesperrt auf der Player-Leiste, mit dem Hinweis „Nutzen Sie für diese Funktion die Anwendung“, die Tonspuren sagen,
  dass Untertitel nicht verfügbar sind, und einen eigenen Avatar gibt es nicht (die Avatare der anderen werden gezeigt).
  Kein Zeigen von Ordnern und kein „Weiter, wo es aufgehört hat“; ein Tab hält eine Sitzung, und der Tab des Gastgebers
  muss offen bleiben. Die Seite ist komprimiert etwa 6,5 MB groß (.NET, Avalonia mit Skia, die Sitzungen; das JSON
  entsteht beim Bauen, daher wird der Build gekürzt); avbridge kommt mit dem ersten Film, libav.js nur mit einer Datei,
  die es braucht. Der Code der Seite kommt bei jedem Besuch von der Website, also gehört die Website selbst zum
  Vertrauen.

Zum Bauen der Seite braucht .NET den Workload `wasm-tools` (`dotnet workload install wasm-tools`): Avalonia bindet Skia
in das WebAssembly von .NET ein.

Ein Versuch auf einem Computer: der Server mit eingeschalteter Signalisierung, die veröffentlichte Seite auf
`http://localhost:47950` (die Adressen der Server stehen offen in `wwwroot/config.json`; die veröffentlichte Seite trägt `config.json` der
Projektseite und öffnet dessen Verschlüsselung mit WebCrypto):

```bash
dotnet run --project Sources/Apps/Golether.Web.Server -- --Signal:Enabled=true
dotnet publish Sources/Apps/Golether.Browser -c Release -o artifacts/browser
# artifacts/browser/wwwroot → http://localhost:47950 (any static server)
```

## Etappen

| Etappe | Stand |
|---|---|
| Grundlage: Solution, Kern, Daten, Sicherheit, Transport, Synchronisation, Dateibereitstellung, Player, Oberfläche, Tests, Pakete | **fertig** |
| Automatische Installation der Komponenten (libmpv, GStreamer) mit einem Klick | **fertig** |
| Kameras und Sprache: GStreamer `webrtcbin`, „jeder mit jedem“, Echounterdrückung `webrtcdsp` | **fertig** |
| Tunnel ohne Start des Programms als Administrator (UAC-Hilfsprogramm, pkexec, osascript), Wahl von Kamera und Mikrofon, Prüfung des DTLS-Zertifikats | **fertig** |
| Automatische Weiterleitung des Ports des Gastgebers (NAT-PMP, UPnP IGD) | **fertig** |
| Weiterleitung von Kameras und Sprache über den Gastgeber (eigenes TURN über TCP), Ausschalten der Geräte eines Teilnehmers durch den Gastgeber, Lautstärke und Klicks auf das Video | **fertig** |
| Teilen von Stücken zwischen Zuschauern über WebRTC-Datenkanäle, geprüft gegen die Hashes des Gastgebers | **fertig** |
| Eigene Spuren und Untertitel für jeden, Fortsetzen an der Stelle des Aufhörens, Warten auf Bereitschaft vor dem Start | **fertig** |
| Chat und Reaktionen über den Sitzungskanal, Lautstärke pro Teilnehmer, Ladeanzeige auf der Zeitleiste | **fertig** |
| Anpassung der Kameraqualität nach Verbindungsstatistik, automatische Wiederverbindung, Diagnosebericht | **fertig** |
| Windows-Installationsprogramm (Inno Setup) und Update-Prüfung an einer einstellbaren Adresse | **fertig** |
| Startbildschirm beim Start und der Stift: Zeichnen über dem Video, sichtbar für alle Teilnehmer | **fertig** |
| Windows-Firewallregel für eingehende Verbindungen (eine einzige Administratorbestätigung) | **fertig** |
| Eigene AmneziaWG-Engine als Teil der Anwendung (die Komponente `Tunnel`), ohne den Systemclient zu berühren | **fertig** |
| Öffentliche Adresse über STUN in Tunnelpaketen und NAT-Traversal vom Tunnelport | **fertig** |
| Ein Tunnel lebt, solange die Anwendung läuft: Verfolgen der aufgebauten und Entfernen beim Beenden | **fertig** |
| Vermittlungsserver: Gastgeber und Teilnehmer treffen sich ohne offene Ports, TCP hole punching, STUN für Kameras | **fertig** |
| Projektseite, Einladungslink, der die Anwendung öffnet, eine einzige Instanz, automatische Suche des Vermittlungsservers | **fertig** |
| Eine Einladung für die ganze Runde, Entfernen eines Teilnehmers durch den Gastgeber | **fertig** |
| Sechs Sprachen (Englisch, Deutsch, Spanisch, Französisch, Portugiesisch, Russisch) in Anwendung, Monitor, Installationsprogrammen, Seite und Dokumentation; übersetzte Wörter des Prüfcodes | **fertig** |
| Einen Ordner zeigen: Bilder und Videos mit Unterordnern, allein ansehen, Zoom, ohne Metadaten | **fertig** |
| libmpv-Render-API für macOS und Wayland, QUIC für Windows 11/Linux | geplant |
| Geheimnisspeicher Keychain / libsecret, signierte Installationsprogramme | geplant |

## Bekannte Einschränkungen des aktuellen Builds

- Kameras und Sprache gehen direkt und, wenn es keinen direkten Weg gibt, über das TURN-Relay des Gastgebers über die
  Sitzungsstreams (`Relay`). Ton und Video laufen dann innerhalb von TCP: Bei Verlusten auf der Leitung sind
  Verzögerungen möglich. Zwischen zwei Teilnehmern ohne direkten Weg geht der Verkehr über den Computer des Gastgebers
  (verschlüsselt mit DTLS-SRTP). Der Weg wird beim Verbindungsaufbau gewählt: Verschwindet UDP mitten in einem Treffen,
  wechselt das Paar erst nach einer Neuverbindung der Kameras zum Relay.
- Die ICE-Zustände jeder Verbindung werden ins Protokoll geschrieben (`ICE to …: checking / connected / failed`): Sie
  zeigen, ob ein Netzwerkweg für die Kameras gefunden wurde.
- Kameras und Stimmen melden Störungen, statt zu verstummen: Eine abgebrochene Verbindung zu einem Teilnehmer wird auf
  seiner Kachel und in der Ereignisliste markiert (ebenso ihre Rückkehr); eine stehen gebliebene Tonausgabe wird bis zu
  dreimal neu gestartet und danach gemeldet; eine Kamera oder ein Mikrofon, die 8 Sekunden lang nichts liefern, gelten
  als ausgefallen (nicht auf einem Telefon, das die Kamera außerhalb des Bildschirms verliert). Die Stimme trägt
  Opus-In-Band-FEC, sodass ein einzelnes verlorenes Paket aus dem nächsten wiederhergestellt wird.
- Aus dem Mikrofon wird nicht nur die Stimme der anderen herausgerechnet, sondern auch der Film: Der Echounterdrücker
  (`webrtcdsp`) erhält alles, was die Lautsprecher abspielen, als Referenz. Unter Windows ist das die Loopback-Aufnahme
  des Standard-Ausgabegeräts (`wasapi2src loopback=true`), unter Linux der Monitor der Standardausgabe von
  PulseAudio/PipeWire; Film und Stimmen laufen dort, die Referenz enthält also beides. Unter macOS sind nur die Stimmen
  der anderen die Referenz: Core Audio lässt eine Anwendung die Ausgabe ohne virtuelles Gerät nicht aufnehmen. Ein
  Telefon unterdrückt das Echo selbst (der Sprachmodus des Mikrofons). Schlägt die Aufnahme der Ausgabe immer wieder
  fehl (dreimal in Folge), sind wieder nur die Stimmen die Referenz.
- Eine Stimme wird im Tempo ihres Eintreffens abgespielt; nach einem Stocken des Netzes blieben die verspäteten Pakete,
  die auf einmal kommen, vor dem Mischer liegen, und die Stimme hinkte den Lippen bis zum Ende der Sitzung hinterher.
  Jeder Eingang des Mischers hält höchstens 100 ms und lässt den ältesten Ton darüber hinaus fallen.
- Das Ausschalten der Geräte eines Teilnehmers führt das Programm des Teilnehmers aus; ein veränderter Client kann es
  ignorieren.
- Wer spricht, bestimmt jeder Teilnehmer selbst aus dem Pegel (`VoiceActivityDetector`: −42 dBFS, 60 ms bis zum Beginn,
  450 ms Haltezeit): die eigene Stimme aus einem eigenen Zweig der Mikrofon-Pipeline, die der anderen aus dem
  empfangenen Ton.
- Unter Windows erstellt mpv sein Fenster deaktiviert (`WS_DISABLED`), daher fängt das Containerfenster `VideoHost`
  (eine ersetzte Fensterprozedur) die Klicks auf das Video; unter Linux und macOS kommen Klicks über mpv-Eingabebindungen.
- Die Kameraqualität passt sich jedem Teilnehmer an: Bei Verlusten ≥ 5 %, einer Umlaufzeit 250 ms über der üblichen
  (der kleinsten der letzten fünf Minuten) oder überhaupt ≥ 1,5 s (zwei Proben hintereinander, Statistik von
  `webrtcbin`) bekommt ein Teilnehmer einen Sparstrom mit 320×180 bei 10 Bildern/s, und nach fünf guten Proben
  (Verluste ≤ 1 %, weniger als 100 ms über der üblichen Umlaufzeit) kehren die üblichen 640×360 zurück. Eine lange
  Umlaufzeit allein ist kein Grund: Ein Teilnehmer auf einem anderen Kontinent hat 300–500 ms davon auf einer leeren
  Leitung, und mit einer festen Grenze von 0,5 s bekam er den Sparstrom für immer. Der Sparstrom macht alle 3 s ein
  Schlüsselbild: Bei seiner niedrigen Bitrate ließ eines pro Sekunde die Bilder dazwischen in groben Blöcken, und ein
  Empfänger, der ein Stück verlor, fordert ohnehin eines an. Der Spar-Encoder arbeitet nur, solange ihn jemand braucht;
  der Wechsel geschieht auf einem Schlüsselbild.
- Ein verlorenes Paket einer Kamera wird erneut angefordert (NACK) und erneut gesendet (RTX), innerhalb der 300 ms des
  Jitter-Puffers. Kommt es nicht rechtzeitig, gibt der Depayloader bis zu einem Schlüsselbild nichts weiter und bittet
  den Sender um eines (RTCP PLI); die Bitte kommt stromaufwärts am `appsrc` der Verbindung an, und `WebRtcPeer`
  reicht sie an den Encoder des Stroms weiter, den dieser Teilnehmer bekommt, höchstens einmal alle 0,5 s je Strom. Die
  Kachel behält einen Moment lang das letzte ganze Bild, statt neue Bilder über das verlorene zu zeichnen. Die
  Bildrate des Sparstroms verwirft nur Bilder: Sie füllt die Minuten, in denen sein Ventil zu war, nicht mit Kopien
  des letzten Bildes von davor auf.
- Unter macOS öffnet libmpv ein eigenes Fenster (keine Einbettung ohne die Render-API).
- Avalonia-Elemente lassen sich nicht über die Videofläche zeichnen (Airspace), daher werden Hinweise statt des Videos
  gezeigt, und Reaktionen und Stiftstriche in einem eigenen transparenten Fenster, das auch Klicks durchlässt (außer
  bei aktivem Stift).
- Während die Anwendung ihre Daten und Schlüssel vorbereitet, wird der Startbildschirm `SplashWindow` gezeigt; das
  Hauptfenster wird fertig erstellt, sodass kein leerer Rahmen mit durchsichtiger Fläche mehr zu sehen ist.
- Die Windows-Firewall behandelt einen neuen Adapter (auch einen Tunneladapter) als öffentliches Netzwerk und verwirft
  eingehende Verbindungen, daher liest `WindowsFirewall` die Regeln über das COM-Objekt `HNetCfg.FwPolicy2` (keine
  Rechte nötig) und bietet, wenn es für diese Kopie keine Regel gibt, an, eine mit einem kurzen Lauf von
  `Golether.exe --firewall-helper allow` über UAC hinzuzufügen. Es gibt eine Regel, an das Programm gebunden, nicht an
  einen Port.
- Tunnel werden mit Administratorrechten nur für die Dauer des Vorgangs geändert: Windows startet
  `Golether.exe --tunnel-helper` über UAC, Linux verwendet `pkexec`, macOS `osascript … with administrator privileges`.
  Es gibt keinen dauerhaften Dienst, daher braucht jede Änderung eines Tunnels eine Bestätigung.
- Ein Ordner zeigt JPEG, PNG, WebP, GIF und BMP so, wie sie sind, HEIC, AVIF und TIFF über die Videokomponente des
  Gastgebers; RAW-Dateien von Kameras werden nicht gezeigt. Der Zoom eines Bildes ändert nur einen Bildschirm.
