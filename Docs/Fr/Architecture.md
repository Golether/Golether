# Architecture de Golether

## Objectif

Regarder des films et des photos ensemble, avec les caméras des participants :

- la vidéo occupe la majeure partie de la fenêtre, les vignettes des participants sont à droite (jusqu'à 5 personnes,
  l'hôte compris) ;
- la vidéo est synchronisée chez tout le monde ; pause, déplacement et départ par n'importe quel participant
  s'appliquent à tous ;
- au départ, tout le monde commence à la même position au même moment ;
- le fichier n'est pas stocké sur un serveur : l'hôte le sert dans sa qualité d'origine ;
- un ping supérieur à 1000 ms est acceptable, un léger décalage est tolérable ;
- un inconnu ne peut pas se connecter ; quand le chemin direct est bloqué, AmneziaWG est utilisé.

## Décisions

| Question | Décision | Pourquoi |
|---|---|---|
| Comment la vidéo circule | Le fichier d'origine est envoyé par morceaux de 256 Kio, pas sous forme de flux diffusé | Aucune qualité n'est perdue, le ping n'affecte que le temps de synchronisation |
| Lecteur | libmpv (P/Invoke), son propre protocole `golether://` | Le décodeur FFmpeg, comme dans MPC, mais il fonctionne sur tous les systèmes et se pilote précisément |
| Transport | TLS mutuel sur TCP, clés épinglées | `System.Net.Quic` ne fonctionne pas sous Windows 10 ni macOS ; QUIC est une optimisation future |
| Synchronisation | L'état est défini par le temps, l'hôte décide, des horloges dans l'esprit de NTP | Le délai d'acheminement n'affecte pas le résultat |
| Sécurité | Clé d'appareil ECDSA P-256, invitations de courte durée, admission par l'hôte, code de vérification | Sans autorité de certification et sans serveur |
| Tunnels | AmneziaWG « chacun avec l'hôte », les paquets « offre / réponse » sont transmis par les personnes elles-mêmes | Pas de VPS à soi |
| IP grises sans redirection de port | Un serveur de rendez-vous à soi : il présente les côtés et répond au STUN, la connexion est percée en direct (TCP simultaneous open) | Le serveur ne relaie rien et ne voit rien de la séance ; une machine avec une IP publique suffit |
| Caméras et voix | GStreamer `webrtcbin` | LGPL, WebRTC, capture et annulation d'écho dans un seul framework ; SIPSorcery est incompatible avec la GPL |
| Données | SQLite, schéma via FluentMigrator, accès via EF Core | Une exigence du projet |
| Langues | Les textes sont dans des fichiers JSON, un par langue ; le code prend un texte par clé dans le paquet de la langue choisie | Une nouvelle langue est un nouveau fichier, le code n'a pas de branches selon la langue |

## Modules

```
Sources/
  Core/Golether.Core                       PeerId, PlaybackState, DriftCorrector, MediaDescriptor, PeerEndpoint, AppDataPaths
  Core/Golether.Localization               langues : fichiers JSON de textes, choix de la langue, Localizer et Texts
  Core/Golether.Core.Data                  EF Core : contacts, tunnels, réglages
  Core/Golether.Core.Data.Migrations       FluentMigrator : migrations sur scripts SQL et l'exécuteur
  Core/Golether.Core.Data.Migrations.SQLite scripts SQL et versions pour SQLite
  Database/Golether.Dbs.SQLite.DbMigrator  le migrateur en console
  Security/Golether.Security               clé de l'appareil, protection des secrets, invitations, code de vérification,
                                           admission, l'adresse scellée du serveur de rendez-vous
  Security/Golether.Security.Android       les secrets sous une clé de l'Android Keystore
  Components/Golether.Components          catalogue des composants natifs (libmpv, GStreamer, AmneziaWG), recherche et installation
  Tools/Golether.Tools.Components          l'utilitaire golether-components : prépare les composants pour la construction d'un paquet
  Transports/Golether.Transports.Abstractions  PeerStream, connecteur et écouteur, FrameChannel
  Transports/Golether.Transports.Tls       mTLS sur TCP avec une clé épinglée
  Transports/Golether.Transports.PortMapping  redirection de port sur le routeur : NAT-PMP et UPnP IGD, renouvellement du bail
  Transports/Golether.Transports.Relay     le relais TURN de l'hôte pour les caméras et la voix (RFC 5766 sur TCP)
  Transports/Golether.Transports.Rendezvous  protocole du serveur de rendez-vous, client de l'hôte et du participant, TCP hole punching
  Transports/Golether.Transports.WebRtc    séances sur des canaux de données WebRTC : client de signalisation, preuves de clés, salle de l'hôte, invité
  Sync/Golether.Sync                       protocole, estimation du décalage des horloges, PlaybackAuthority, PlaybackFollower
  Media/Golether.Media.Streaming           serveur de morceaux, client parallèle, cache, lecture anticipée, flux pour le lecteur
  Media/Golether.Media.Player              libmpv (P/Invoke, intégration, golether://), un lecteur simulé
  Media/Golether.Media.Player.Android      libmpv sous Android : les décodeurs matériels de FFmpeg
  Media/Golether.Media.Conference          contrat des caméras et de la voix, un bouchon
  Media/Golether.Media.Conference.Browser  caméras et voix d'un navigateur : les décisions, testées sans navigateur
  Media/Golether.Media.Conference.GStreamer  caméras et voix : capture, VP8/Opus, webrtcbin, mixeur, annulation d'écho
  Media/Golether.Media.Conference.GStreamer.Android  le démarrage de GStreamer sous Android
  Tunnels/Golether.Tunnels.AmneziaWG       clés X25519, obfuscation, .conf, paquets signés, pilotage par la CLI
  Session/Golether.Session                 HostSession et ParticipantSession
  Session/Golether.Session.Hosting         une séance animée sur son réseau : écoute, relais TURN, salle du serveur de rendez-vous, ports du routeur, invitations
  Apps/Golether.Client                     couche client commune : services, modèles de vue et contrôles sans fenêtres, couleurs du thème, fonctions propres aux applications (absentes du navigateur)
  Apps/Golether.Mobile                     les écrans du client mobile : Avalonia, une vue au lieu de fenêtres, thème et icônes propres
  Apps/Golether.Mobile.Android             le paquet Android : activité, service de premier plan de la session, composants natifs
  Apps/Golether.Browser                    la version pour navigateur (un prototype) : les séances en WebAssembly sur WebRTC, les écrans du bureau dessinés par Avalonia
  Apps/Golether.UI                         Avalonia : fenêtre, dialogues, composition des dépendances
  Apps/Golether.Web.Server                 le serveur de rendez-vous (une application séparée, voir RendezvousServer.md)
  Apps/Golether.Web.Server.Contracts       ce que partagent le serveur et son moniteur : réglages, noms du service, état, journal
  Apps/Golether.Web.Server.UI              Golether Server Monitor : l'état, le journal, le service et les réglages
  Apps/Golether.Pages                      la page du projet sur GitHub Pages : accueil, invitations par lien, les fichiers
                                           de la dernière version et de l'adresse du serveur de rendez-vous (statiques)
```

Les dépendances pointent vers l'intérieur : Core ne dépend de rien ; l'interface assemble tout dans `AppServices`.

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

## Canaux entre les nœuds

Chaque flux est une connexion TLS séparée avec le préambule `GLTH`, une version et un rôle :

- **Control** : les messages JSON de la séance (accueil, état, horloges, statuts), une connexion par participant.
- **MediaData** : des requêtes binaires de morceaux du fichier. Un participant ouvre jusqu'à 4 connexions parallèles pour
  que, sur des liaisons à forte RTT, le débit ne soit pas limité par un seul flux TCP.
- **Relay** : le trafic TURN des caméras et de la voix vers le relais de l'hôte passe dans un flux TLS de la séance, par
  le même chemin que les autres flux (une adresse directe ou une rencontre via le serveur de rendez-vous). Côté
  participant, `webrtcbin` pointe vers le port local de `RelayTunnel` (`127.0.0.1`) ; toutes les connexions faites vers
  lui partagent un flux `RelayShared` comme canaux de `RelayMultiplexer` (avec un hôte d'une version antérieure, chacune
  reçoit son propre flux `Relay`) ; l'hôte confie chaque canal d'un participant admis à `TurnServer`. C'est pourquoi les
  caméras et la voix fonctionnent partout où la séance fonctionne, même quand l'UDP est bloqué et que le port du relais
  est fermé de l'extérieur. ICE propose toujours aussi l'UDP direct et le prend quand il passe.
  Sur TCP, une route lente ne perd pas les paquets des caméras et de la voix, elle les fait attendre, et l'attente ne
  fait que croître. C'est pourquoi le tunnel du participant et le relais de l'hôte lisent chaque trame TURN aussitôt et
  la gardent dans leur propre file (`RelaySendQueue`) : un datagramme qui y a attendu plus de 150 ms est abandonné (la
  voix comble le trou par sa correction d'erreurs, la vidéo par sa prochaine image clé) ; les requêtes et les réponses,
  jamais. Le tampon d'envoi du système pour les flux du relais est de 64 Kio, pour que l'attente ne s'y cache pas, et
  une réponse du relais à un client lent ne bloque jamais la lecture de ce que ce client envoie.
  Le flux partagé peut ne s'ouvrir qu'après que la première connexion WebRTC a renoncé à chercher le relais (une
  rencontre par le serveur de rendez-vous prend des secondes). C'est pourquoi le côté qui offre refait une connexion
  qui échoue (ICE ou DTLS) ou ne s'établit pas en 20 secondes au bout de 3, 6, 12, 24 puis toutes les 30 secondes ;
  sa nouvelle offre porte un autre identifiant de session sur la ligne `o=` (le certificat DTLS est unique par
  processus) et remplace la connexion du côté qui répond.
- **TURN** (port de la séance + 1) : le relais `Golether.Transports.Relay` pour WebRTC (RFC 5766 sur TCP, relais sur
  UDP). Seuls les participants de versions antérieures ont besoin d'un port à part. Les identifiants du relais sont créés
  pour une séance et n'atteignent un participant que dans l'accueil après l'admission ; le relais ne transmet les paquets
  qu'aux adresses pour lesquelles le client a créé une autorisation. Aucune autorisation n'est donnée pour les adresses
  de l'ordinateur de l'hôte lui-même (loopback), pour les adresses de diffusion et de multidiffusion (l'adresse de
  diffusion d'un réseau de l'hôte comprise) ni pour les blocs réservés `0.0.0.0/8` et `240.0.0.0/4`, et les datagrammes
  vers les ports inférieurs à 1024 ne sont jamais relayés : chaque participant connaît le mot de passe du relais, et il
  ne doit pas ouvrir un chemin vers les services de l'hôte ou de son réseau. Les autres adresses de l'hôte restent
  permises : c'est par elles que les caméras d'un participant atteignent l'hôte. Un participant a au plus 16 clients du
  relais, pour ne pas prendre la place des autres. Une allocation que le client n'a pas renouvelée avant la fin de sa
  durée de vie est fermée avec la connexion, pour que les clients disparus n'occupent pas de place. Les médias restent chiffrés avec DTLS-SRTP ; l'hôte ne peut pas les voir.
- **Rencontre via le serveur de rendez-vous** : si aucune adresse de l'invitation n'a répondu en 4 secondes, le
  participant rencontre l'hôte via le serveur indiqué dans l'invitation : tous deux se connectent au serveur depuis les
  ports à partir desquels ils vont percer, apprennent les adresses publiques l'un de l'autre et se connectent directement
  l'un à l'autre au même moment. La connexion percée porte le même TLS avec la clé épinglée ; l'hôte confie ces connexions
  à son `TlsPeerListener` (`Adopt`). Le chemin choisi est utilisé pour chaque flux de la séance. Détails :
  [RendezvousServer.md](RendezvousServer.md).
- **Modération** : le message `moderate` de l'hôte coupe le micro et/ou la caméra d'un participant ; le protocole n'a pas
  de commande pour les rallumer. Les participants signalent l'état de leurs appareils dans les statuts (`MicrophoneOff`,
  `CameraOff`).

Les formats en détail : [Protocol.md](Protocol.md).

## Synchronisation

L'état de la séance (`PlaybackState`) : « à l'instant `ReferenceTime` selon l'horloge de l'hôte, la position était
`Position` et la vitesse `Rate` ». Chaque nœud calcule lui-même la position nécessaire :
`Position + (now − ReferenceTime) × Rate`.

- **Horloges.** Un participant envoie des sondes `ping/pong` (6 rapides, puis une toutes les 2 s). Le décalage
  `((t1 − t0) + (t2 − t3)) / 2` est pris dans la sonde à la plus petite RTT sur une fenêtre de 16. Tant que le décalage
  est inconnu, l'état n'est pas appliqué au lecteur.
- **Décisions.** `PlaybackAuthority` chez l'hôte prend les demandes de tous les participants dans leur ordre d'arrivée
  (la dernière gagne) et attribue des versions. Les nœuds n'appliquent que les versions plus récentes.
- **Départ.** La lecture est programmée pour `now + max(RTT) + 1,5 s` (8 s au maximum) ; l'interface affiche un compte à
  rebours.
- **Pause.** Celui qui la déclenche se met en pause aussitôt et envoie son image ; les autres s'y déplacent.
- **Pas d'écho des commandes.** Les intentions de l'utilisateur ne viennent que des commandes de l'interface ; les
  événements de mpv ne sont pas transmis. Ainsi, une action appliquée sur ordre de quelqu'un d'autre n'est jamais
  renvoyée.
- **Correction** (`DriftCorrector`) :

| Écart | Action |
|---|---|
| < 150 ms | rien (si une correction est déjà en cours, jusqu'à 50 ms : hystérésis) |
| 150 ms – 2 s | vitesse ± jusqu'à 5 % pendant 8 s, la hauteur du son est conservée |
| > 2 s | un déplacement exact ; pas de correction pendant 1,5 s après un déplacement |

- **Fin du film.** Quand la position attendue atteint la durée, l'hôte fixe une pause sur la dernière image (cause
  `Ended`). Un suiveur n'attend jamais une position au-delà de la durée et, à la fin, ni ne se déplace ni ne lance le
  lecteur (mpv avec `keep-open` se met en pause tout seul). « Lecture » à la fin relance le film depuis le début.
- **Mise en tampon.** La politique `WaitForAll` : si un participant met en tampon et a plus de 2 s de retard, l'hôte met
  tout le monde en pause et reprend quand chacun a ≥ 5 s de données. L'alternative est `LetLaggardsCatchUp`.
- **Préparation avant le départ.** Avec `WaitForAll`, « lecture » met d'abord tout le monde en pause à la position
  nécessaire (cause `WaitingForParticipants`) jusqu'à ce que chaque participant ait ouvert le fichier et chargé ≥ 5 s à
  cette position (près de la fin du film : ce qui reste). Ensuite la séance démarre toute seule (`ParticipantsReady`).
  L'hôte peut sauter l'attente (`PlayNow`), et au bout de 45 secondes l'attente se termine d'elle-même ; les deux donnent
  la cause `StartedWithoutWaiting`.

## Discussion, réactions, le stylo et le retour

- Les messages de discussion, les réactions et les traits du stylo passent par le même canal TLS de la séance que la
  synchronisation : l'hôte vérifie le contenu, limite la fréquence, met l'expéditeur vérifié et l'envoie à tous. Rien
  n'est écrit sur disque.
- Les réactions vivent 3 secondes et sont dessinées dans une fenêtre transparente séparée au-dessus de la vidéo (sinon
  la fenêtre de mpv les cacherait). Sous Windows, cette fenêtre répond `HTTRANSPARENT` au test d'atteinte, donc les clics
  sur la vidéo la traversent. La fenêtre reste ouverte toute la séance : les liaisons d'un popup fermé sont inactives, et
  une réaction déjà partie reviendrait à la prochaine ouverture.
- La même fenêtre couvre toute la zone vidéo et porte `StrokeCanvas`, le canevas du stylo. Tant que le stylo est
  désactivé, la fenêtre reste transparente pour la souris ; quand le bouton est enfoncé,
  `ClickThroughWindow.SetClickThrough` cesse de répondre `HTTRANSPARENT` et le canevas reçoit lui-même les événements du
  pointeur. `DrawingViewModel` rassemble les points et les envoie par lots (~60 ms), et ne dessine que ce que l'hôte a
  renvoyé, ses propres traits compris, pour que l'ordre soit le même pour tous.
- Les coordonnées d'un trait sont des fractions de l'*image*, pas de la fenêtre : `StrokeCanvas` calcule le rectangle de
  l'image à partir du rapport d'aspect signalé par mpv (`video-params/aspect`), pour que l'endroit entouré corresponde
  quelle que soit la forme des fenêtres. La couleur d'un trait est la couleur du participant dans `ParticipantColors`, la
  même que celle de l'avatar.
- À l'admission, un participant reçoit un ticket (`reconnectTicket`) valable jusqu'à la fin de la séance. Après une
  coupure, `ParticipantReconnector` essaie de revenir huit fois avec des pauses de 2, 3, 5, 10, 20 et 30 secondes ; l'hôte
  confirme l'entrée à chaque fois.

## Changement d'hôte

L'hôte est le centre de la séance : tout le monde y est connecté, il sert le fichier et tient le relais, la salle sur
le serveur de rendez-vous et le port du routeur. Un nouvel hôte ne reçoit donc pas que des droits : la séance
déménage chez lui.

- `SuccessionRoster` chez l'hôte garde l'ordre dans lequel les participants ont rejoint (un appareil qui revient garde
  sa place), les participants dont un autre hôte s'est porté garant, et les offres des participants de mener la séance
  (`HostCandidate` : combien de personnes tiennent dans ses séances, les adresses de son port de séance, la salle qu'il
  tiendra sur le serveur de rendez-vous de la séance). `HostSession.GetSuccession` établit le plan (`SuccessionPlan`)
  et l'envoie à tous ceux qui suivent l'hôte. Un candidat mène `n` personnes si `n` ne dépasse pas sa limite (5 sur un
  ordinateur, 3 sur un téléphone).
- **Passation** (`HostSession.HandOverAsync`) : le participant choisi ouvre sa séance (`SessionHosting` avec son port
  de séance, le serveur de rendez-vous et la signalisation de la séance et la salle qu'il a offerte), accueille les
  participants avec `HostSession.Vouch` et répond. Les autres reçoivent `move`, et `ParticipantReconnector.FollowAsync`
  les y mène. L'hôte part (« Terminer » ou la fermeture de la fenêtre) ou rejoint le nouvel hôte comme participant (le
  menu d'une vignette). Ce qui est montré s'arrête pour tous : le fichier était chez l'ancien hôte.
- Le nouvel hôte répond puis attend que l'ancien ferme la connexion (`ParticipantSession.WaitForReleaseAsync`, au plus
  `SessionOptions.ReleaseTimeout`) : fermer en premier pendant que l'autre côté envoie encore réinitialise la
  connexion, et la réponse pourrait se perdre. Un hôte qui garde la connexion n'a pas pris la réponse : le participant
  ferme la séance qu'il a ouverte et reste.
- **Hôte perdu** : `ParticipantReconnector.RunAsync` essaie de retrouver l'hôte pendant 40 secondes, puis suit le plan :
  le participant suivant reprend la séance (`IReconnectionClient.TakeOverAsync`), les autres le rejoignent, et un
  successeur qui ne répond pas trois fois est sauté. Un hôte qui revient ensuite trouve sa séance vide.
- Personne ne compare de nouveau un code : le nouvel hôte laisse entrer les participants dont l'ancien hôte a donné les
  clés par le canal protégé, et les participants épinglent la clé du nouvel hôte que l'ancien a donnée.
- **Tunnels** : un tunnel AmneziaWG ne mène d'un participant qu'à l'hôte, donc un participant venu par lui risque de
  ne pas atteindre le nouvel hôte. L'hôte connaît l'adresse à laquelle chaque participant est venu
  (`ParticipantView.ReachedAt`) ; l'application de bureau y reconnaît l'adresse de `golether0`
  (`TunnelWorkflow.IsHostTunnelAddress`) et nomme ces participants avant une passation (`HandOverWarning`). La
  passation elle-même n'est pas refusée.
- Les téléphones suivent la séance, confient la leur et proposent d'en mener une de 3 personnes au plus (avec une salle
  sur le serveur de rendez-vous de la séance, car un téléphone a rarement un port ouvert). Un téléphone qui reprend la
  séance (`ParticipantConnection`) l'ouvre avec `IHostConnection.OpenForSuccession`, et l'écran passe à la séance qu'il
  mène. Les navigateurs ne proposent rien et ne suivent pas (ils ne se reconnectent pas) : lors d'une passation, on
  leur dit que la séance est terminée.

## Montrer un dossier

- `GalleryFolder` (Media.Streaming) parcourt le dossier choisi sans suivre les liens : d'abord les fichiers du dossier
  dans l'ordre naturel, puis ses sous-dossiers l'un après l'autre, au plus 16 niveaux de profondeur et 100 000 fichiers
  examinés. Il répartit les fichiers en images, images à décoder (HEIC, AVIF, TIFF), vidéos et fichiers RAW laissés de
  côté.
- `GalleryCatalog` prépare les fichiers en parallèle. `PictureLayout` ne lit que les en-têtes et compose les octets
  que reçoivent les participants à partir de morceaux du fichier, sans EXIF/XMP ni commentaires, sans les données
  après la fin d'un JPEG et sans les blocs de métadonnées de PNG, WebP et GIF ; l'orientation revient sous forme d'un
  bloc EXIF minimal. Les images à décoder passent par `IFrameExtractor` : `MpvFrameExtractor` lance un libmpv à
  part, sans fenêtre, avec la sortie vidéo `image` et écrit un JPEG dans `data/gallery/<présentation>` ; de même,
  une image d'une vidéo devient sa miniature. Les clés sont aléatoires à chaque présentation, et le dossier d'une
  présentation est supprimé à sa fin.
- `ChunkServer` sert le film et, via `ISharedFileSet`, les images de la présentation en cours par leurs clés, dans
  les mêmes morceaux avec SHA-256 ; les empreintes des images ne sont pas mises en cache.
- `HostSession` est l'autorité sur l'écran commun : elle numérote chaque choix (`show`), les exécute un par un et fait
  d'une vidéo le film (`media` + `state`) avant de l'annoncer ; une image met le film en pause. Les miniatures sont
  faites une fois par présentation, deux à la fois, via `IThumbnailRenderer` (SkiaSharp dans l'interface).
- Dans l'interface, `GalleryViewModel` tient le bandeau et la grille (lignes d'une liste virtualisée, deux mille
  éléments restent donc légers), décode les images pour l'écran via `IPictureDecoder`, garde les six dernières,
  récupère les voisines à l'avance et redemande une miniature qui n'est pas arrivée (après 5, 15 et 45 secondes).
  `FolderBrowserViewModel` est le navigateur de dossiers de l'hôte : le sélecteur de dossiers du système ne montre pas
  les fichiers.
- Une image est dessinée par Avalonia (`ZoomableImage`), pas par mpv, donc, tant qu'une image est montrée, une seconde
  couche de réactions et de traits sert dans l'image elle-même (un contrôle ne peut pas passer d'une fenêtre à
  l'autre), et là le pointeur atteint l'image sur tous les systèmes. Le zoom est personnel : `StrokeCanvas` place les
  traits selon la même règle `PictureFrame`, un trait reste donc à sa place.

## Servir le fichier

- `MediaDescriptor` : nom, taille, taille de morceau, un identifiant rapide (SHA-256 de la taille et de trois
  échantillons de 1 Mio).
- `ChunkServer` délivre des morceaux avec leur SHA-256 ; le client vérifie le hachage et la longueur.
- `RemoteChunkSource` supprime les requêtes en double et recrée les flux en échec (8 tentatives ; à partir de la
  troisième elles attendent 0,5, 1, 2 puis 4 s, si bien qu'une coupure de la ligne d'une vingtaine de secondes fait
  attendre le lecteur au lieu de faire échouer sa lecture).
- `CachedMediaReader` garde les morceaux en mémoire (LRU, 1 Gio) et lit 32 morceaux d'avance par lots de 4.
- Les morceaux survivent à une connexion rompue : la session qui revient reprend le cache du même film
  (`ChunkCacheKeeper`, même clé, même taille et même taille de morceau) et continue à partir de lui au lieu de
  retélécharger le film. Le cache est rendu quand l'appareil quitte la session ou en rejoint une autre.
- `MediaReadStream` est confié à libmpv via `mpv_stream_cb_add_ro` ; une lecture est annulée via `cancel_fn`.
- Un participant qui a le même fichier (l'identifiant rapide correspond) le lit depuis le disque.
- **Indicateur de chargement.** Le lecteur signale quelles plages sont déjà dans le cache (`demuxer-cache-state` de mpv),
  et la barre de lecture les montre par un remplissage clair : on voit où un déplacement ne demande pas d'attente. Pour
  l'hôte et pour un participant qui a sa propre copie du fichier, toute la barre est marquée.
- **Partage entre spectateurs** (`Media.Streaming.Sharing`) : les participants s'annoncent mutuellement quels morceaux
  ils ont (le cache en mémoire ou une copie locale entière) et se les passent par un canal de données WebRTC.
  `SwarmChunkSource` prend un morceau chez un participant, vérifie son SHA-256 avec le hachage que l'hôte donne sans les
  données (l'opération GetHash) et, en cas d'erreur, télécharge le morceau chez l'hôte. Ainsi l'hôte donne chaque
  morceau une fois, pas à chaque spectateur.
- **Le fichier cède le passage aux caméras et aux voix.** Un transfert qui ne réagit qu'aux pertes remplit d'abord la
  file du routeur, et les paquets de voix arrivés après le tampon de gigue (300 ms) sont jetés : le film avance alors
  que les participants ne se voient ni ne s'entendent. C'est pourquoi chaque morceau qu'un participant demande (à l'hôte
  ou à un autre participant) et chaque morceau qu'il envoie à un autre participant attend `TransferPacer` ; son débit
  est fixé par `TransferRateController` d'après les allers-retours des sondes d'horloge (toutes les 0,5 s), qui garde la
  file de la ligne sous 80 ms. Le participant indique le débit dans son statut, et l'hôte lui écrit les morceaux par
  parties de 16 Kio à ce débit, si bien qu'ils quittent l'ordinateur régulièrement et non par rafales de 256 Kio.
- **Le dernier mot revient aux caméras.** Leur connexion peut prendre un autre chemin que le fichier (par le relais de
  l'hôte, dans une connexion TCP à elle) et attendre dans une file que les sondes d'horloge ne voient pas. C'est
  pourquoi `MediaPathMonitor` juge chacune de ses mesures (toutes les 2 s) : 5 % de pertes, un aller-retour 150 ms
  au-dessus de l'habituel ou de 1,5 s tout court signifient qu'elle souffre. Le fichier est alors limité à la moitié du
  débit auquel il passait réellement (`TransferCap`) ; la limite remonte d'un dixième à chaque bonne mesure et disparaît
  quand elle ne freine plus le fichier. Les deux côtés le font : le participant pour ce qu'il télécharge et partage,
  l'hôte pour ce qu'il envoie à ce participant. L'aller-retour habituel est oublié quand la connexion se rétablit, car
  la nouvelle peut prendre un autre chemin.
- **Le film passe d'abord.** Sur une route longue (un autre continent, un réseau mobile), les allers-retours et les
  caméras semblent mauvais en permanence, quoi que fasse le fichier, et les limites ci-dessus tombaient à leur débit le
  plus bas (1 Mbit/s), bien en dessous du débit d'un film : une seconde de film mettait plusieurs secondes à arriver.
  Les deux côtés gardent donc un plancher (`PlaybackFloor`) : le film n'est jamais freiné en dessous de 1,5 fois son
  débit moyen (la taille divisée par la durée), et un participant dont le lecteur a moins de 10 s d'avance, attend des
  données ou n'a pas encore ouvert le film reçoit les morceaux sans aucune limite. Les caméras prennent ce que le film
  laisse.

## Sécurité

- **Appareil :** ECDSA P-256 et un certificat auto-signé ; `PeerId` = SHA-256 du SubjectPublicKeyInfo. La clé est
  gardée dans `identity/device.key` sous DPAPI (Windows) ou en mode 600 (Linux/macOS, jusqu'au passage à
  libsecret/Keychain).
- **Invitation :** `golether://join/v1/<base64url JSON>` avec l'empreinte de l'hôte, des adresses, un jeton de 128 bits
  et une heure d'expiration ; l'hôte ne garde que le hachage du jeton. Le jeton et l'heure d'expiration sont écrits en
  premier dans le JSON : tout le reste est identique dans chaque invitation d'une séance, donc une nouvelle invitation se
  distingue dès ses premiers caractères.
  - *Deux formes.* La **clé** (`golether://…`) se colle dans l'application, le **lien**
    (`https://golether.github.io/join/#…`) est cliquable dans n'importe quelle messagerie ; le contenu est le
    même. La fenêtre d'invitation les émet comme deux invitations avec leurs propres jetons : le lien vit 15 minutes, la
    clé 15 minutes ou une heure. `InviteRegistry` n'émet rien qui vive plus d'une heure.
  - *Une pour toute la bande.* Tous ceux que l'hôte a appelés rejoignent avec une seule invitation jusqu'à son expiration
    ou jusqu'à ce qu'elle ait apporté 16 demandes (`InviteRegistry.MaxUses`, la limite pour un lien qui a fuité). Ce
    n'est pas l'invitation qui fait entrer les gens, mais l'hôte, qui approuve chacun.
  - *La durée de validité n'est vérifiée qu'à l'entrée* (par le participant avant de se connecter, par l'hôte dans
    `InviteRegistry.TryUse`) : un participant admis reste dans la séance et revient après une coupure avec le ticket, pas
    avec l'invitation.
  - *Retiré et refusé.* L'hôte retient l'appareil avec le numéro de la dernière invitation émise à ce moment
    (`HostSession._turnedAway`). Ces invitations ne laissent plus entrer cet appareil, tout en restant valables pour les
    autres ; une invitation créée plus tard, si. Ce n'est pas un bannissement, et un hôte qui n'a simplement pas répondu
    à temps n'a refusé personne. L'appareil reçoit le motif aussitôt, sans qu'on demande à l'hôte. Un participant admis
    que l'hôte a retiré, ou dont l'hôte a terminé la séance, voit le motif dans un message à part
    (`ISessionService.ClosedByHost`) : le fil des événements disparaît avec la séance.
- **Connexion :** le participant épingle la clé de l'hôte pendant la poignée de main TLS. L'hôte accepte n'importe quel
  certificat, calcule le `PeerId`, vérifie le jeton (les contacts de confiance n'en ont pas besoin) et demande à
  l'utilisateur.
- **Code de vérification :** trois mots et un nombre à partir des deux `PeerId`, du contexte et d'un nombre aléatoire de
  chaque côté ; les côtés le comparent à voix haute. Le participant s'engage sur son nombre avant que l'hôte donne le
  sien et le révèle ensuite (`SasCommitment`), si bien qu'un intermédiaire ne peut pas chercher des clés qui donnent le
  même code aux deux côtés : il a un essai par tentative. Un côté de la version 1 du protocole, qui n'a pas de nombres,
  est refusé. Les mots s'affichent dans la langue de chaque côté (voir « Langues de l'interface »).
- **Le fichier** n'est donné qu'aux participants admis ; quand un participant part, est retiré ou se reconnecte, ses
  flux de données sont fermés.
- **Les caméras et la voix** sont chiffrées avec DTLS-SRTP. `webrtcbin` ne vérifie pas le certificat de l'autre côté
  avec l'empreinte du SDP, donc `WebRtcPeer` le fait lui-même : le SDP n'arrive que par le canal protégé de la séance,
  aucune image ni aucun son n'est envoyé (`valve`) ou accepté tant que le certificat ne correspond pas, et en cas de
  différence la connexion est coupée. Aucun serveur STUN/TURN tiers n'est utilisé ; quand l'invitation indique un
  serveur de rendez-vous, son port UDP sert de serveur STUN de la séance (`IConferenceMedia.SetStunServer`), et les
  caméras traversent elles aussi le NAT en direct.
- **Une caméra ou un micro coupé** est libéré : l'appareil est arrêté, pas seulement rendu muet.
- **Les données entrantes** (JSON, paquets, configurations, noms de fichiers) sont validées et limitées en taille.

## Tunnels AmneziaWG

- L'hôte garde une interface `golether0` avec le sous-réseau `10.64–127.x.0/24` ; chaque participant est un pair `/32`.
- Une offre : la clé publique AWG, des adresses, l'adresse attribuée, les paramètres communs `S1/S2/H1–H4`, une clé
  P-256 éphémère, une heure d'expiration, le certificat de l'appareil, une signature. Une réponse : la même chose côté
  participant.
- PSK = SHA-256(ECDH(clés P-256 éphémères)) ; il ne circule jamais sur le réseau.
- Les clés privées ne quittent pas l'appareil ; les secrets dans la base sont protégés par `ISecretProtector`.
- Un tunnel se monte avec `amneziawg.exe /installtunnelservice` (Windows) ou `awg-quick up` (Linux/macOS). La
  configuration s'exporte dans un format compatible avec AmneziaVPN.
- **Son propre moteur.** Sous Windows, l'application a son propre AmneziaWG : il ne fait pas partie du paquet de
  l'application, mais se télécharge à la demande comme composant `Tunnel` (le bouton « Installer » de la fenêtre des
  tunnels). C'est le paquet officiel `amneziawg-<arch>-3.1.0.msi`, épinglé par SHA-256 et taille, dont `msiexec /a`
  extrait `amneziawg.exe`, `awg.exe` et `wintun.dll` dans `data/components/tunnel/<version>/amneziawg`. Rien n'est
  installé dans le système et la décompression ne demande pas de droits d'administrateur. `ComponentLocator` ne cherche
  volontairement **pas** un AmneziaWG installé par l'utilisateur : Golether n'appelle que sa propre copie, ainsi le
  client du système et ses tunnels ne sont pas touchés. Sans le composant, `AwgCliOptions.WindowsExecutable` se replie
  sur le chemin dans Program Files. L'assistant élevé `--tunnel-helper` calcule le même chemin, donc les deux côtés
  appellent le même programme. Le chemin est recherché **avant chaque appel** (`AwgCliOptions.FindCarriedExecutable`),
  pas une fois au démarrage : le composant peut s'installer sans redémarrer l'application. Il s'installe depuis la
  fenêtre des tunnels, qui affiche la carte du composant ; sans le moteur, `UpAsync` et `DownAsync` donnent aussitôt une
  erreur claire au lieu d'un lancement de processus raté.
- **Avec les droits d'administrateur, seules des copies protégées s'exécutent.** Le service du tunnel tourne en tant que
  SYSTEM, démarre le moteur et lit la configuration à chaque démarrage, alors que tout programme de l'utilisateur peut
  écrire dans le dossier de données. L'assistant (ou l'application elle-même quand elle tourne en administrateur) ne
  démarre donc jamais le moteur depuis là : `ProtectedTunnelFiles` le copie dans `Program Files\Golether Tunnel\engine`,
  que seuls les administrateurs peuvent modifier, et vérifie chaque fichier copié avec le SHA-256 du paquet officiel de
  la version 3.1.0 intégré à l'application (`AmneziaWgBundle.FileHashes`). La configuration est lue, réécrite avec les
  seules clés que Golether connaît (sans commandes à exécuter à la montée du tunnel) et placée à côté dans
  `configurations`, lisible par les administrateurs et le système seulement, car elle contient une clé privée. Un fichier
  différent arrête la modification avec un message indiquant que le moteur a été remplacé. Un AmneziaWG installé par un
  administrateur dans Program Files est démarré tel quel. Quand le dernier tunnel est descendu, le dossier est supprimé :
  rien de Golether ne reste dans Program Files.
- **La même règle sous Linux et macOS.** `awg-quick` exécute en root les commandes d'une configuration (`PostUp` et
  autres), il ne reçoit donc jamais le fichier du dossier de données. `pkexec` ou `osascript` lance un court script fixe
  (`QuickScript`) qui copie la configuration dans `/etc/amnezia/amneziawg`, où seul root écrit, vérifie la copie ligne
  par ligne avec les clés qu'écrit Golether et lance `awg-quick` sur la copie ; une ligne de plus et rien ne s'exécute.
  Ce qui est vérifié est ce qui s'exécute. « Up » descend d'abord un tunnel du même nom, avec une seule demande de mot de
  passe.
- La plage d'adresses des tunnels `10.64–127.x.0/24` est choisie pour ne pas chevaucher les réseaux domestiques typiques
  (`192.168.x`, `10.0.0.x`) ni les tunnels que l'utilisateur a montés lui-même.
- **Adresse publique et traversée du NAT** (`NatTraversal`). Avant de créer une offre et avant d'accepter une réponse, un
  côté ouvre une socket UDP sur le port du futur tunnel et demande à des serveurs STUN publics à quoi ressemble ce port
  de l'extérieur. L'adresse n'entre dans le paquet que lorsque deux serveurs ont indiqué **le même** port : des ports
  différents signifient un NAT symétrique, et une telle adresse est inutile. Ensuite, chaque côté envoie quelques paquets
  aux adresses de l'autre depuis le même port : le premier paquet est rejeté par le routeur d'en face mais ouvre un trou
  dans le sien, et la poignée de main passe. La socket est fermée juste avant le démarrage du tunnel : l'association du
  routeur vit nettement plus longtemps.
- La liste des serveurs STUN est donnée au constructeur de `TunnelWorkflow` ; une liste vide désactive toute requête vers
  l'extérieur (les tests fonctionnent ainsi, et on peut le faire par souci de confidentialité).
- **Un tunnel vit aussi longtemps que l'application.** Les noms des interfaces montées sont écrits dans
  `data/tunnels/raised.txt` ; à la fermeture, `AppServices.DisposeAsync` les descend (deux minutes au maximum ; refuser
  la demande d'administrateur ne retient pas la fermeture). Le fichier survit à un plantage, donc un tunnel oublié est
  retiré au lancement suivant, et la fenêtre des tunnels a un bouton « Descendre le tunnel » pour ne pas attendre la
  fermeture. Les tunnels qui n'ont pas été montés par Golether ne sont pas touchés : le fichier ne liste que les siens.
- Le port de l'interface est choisi entre 40000 et 60000 **en vérifiant qu'il est libre** : la plage chevauche les ports
  que Windows distribue à n'importe quel programme, et un port occupé signifierait à la fois un tunnel raté et aucun
  moyen de connaître l'adresse publique.

## Langues de l'interface

Tout ce que lit l'utilisateur (écrans, dialogues, messages d'erreur, événements de la séance, le rapport de diagnostic)
vient des paquets de langue `Sources/Core/Golether.Localization/Languages/<code>.json` : un objet plat « clé → texte »
dans lequel `Language.Code` et `Language.Name` nomment la langue (`en` est « English », `de` est « Deutsch », `ru` est
« Русский »). L'application embarque l'anglais, l'allemand, l'espagnol, le français, le portugais et le russe. Les
paquets sont intégrés à l'assembly ; `LanguageCatalog` les trouve tout seul. L'anglais est la langue par défaut et la
source des textes qui manquent à une autre langue.

Comment c'est construit :

- `ILanguagePack` est une stratégie : les textes d'une langue. `Localizer` cherche une clé dans le paquet de la langue
  courante, puis dans l'anglais, puis renvoie la clé elle-même (le trou se voit, l'écran ne casse pas). Il ne demande
  jamais quelle langue est active.
- `Texts` (`Texts.Get(key)`, `Texts.Format(key, values)`) est l'accès pour le code sans modèle de vue : exceptions,
  événements de la séance, indications. `Texts.Scope(...)` donne à un flux de travail sa propre langue (les tests en ont
  besoin).
- XAML : `Text="{loc:Loc Main.Title}"`, avec une valeur : `{loc:Loc Key=Main.Device, Arg={Binding Fingerprint}}`. La
  liaison passe par `LocalizationSource`, donc chaque texte change aussitôt avec la langue, sans redémarrage. Les textes
  que les modèles de vue composent eux-mêmes sont relus dans `MainWindowViewModel.RefreshTexts`.
- Les clés qui dépendent d'une énumération sont construites à partir de ses valeurs : `Session.Reject.<RejectReason>`,
  `Session.Playback.<PlaybackCause>`, `Component.Source.<ComponentSource>`, `Component.Stage.<InstallStage>`,
  `Log.Level.<LogLevel>`. Des tests s'assurent que chaque valeur a un texte dans chaque langue.

Le choix de la langue (`LanguageService`, le réglage `ui.language` dans la table `Settings`) :

1. Premier lancement : la base n'a pas de langue, donc la langue du système d'exploitation
   (`CultureInfo.CurrentUICulture`) est prise quand il existe un paquet pour elle, quelle que soit la région (`de-CH`
   reçoit l'allemand, `pt-BR` le portugais), sinon l'anglais. Le résultat est enregistré et apparaît aussitôt dans la
   liste des langues.
2. Lancements suivants : la langue est lue dans la base ; le système n'est plus interrogé.
3. L'utilisateur choisit la langue dans la fenêtre des réglages (le drapeau `Assets/Flags/<code>.png` et le nom de la
   langue dans cette langue) ; le choix est appliqué avec le bouton « Appliquer », aussitôt pour chaque texte, et
   enregistré.

Le moniteur du serveur utilise les mêmes paquets (les clés `Monitor.*`) et les mêmes drapeaux ; il garde son choix dans
`config/monitor.json` du dossier du serveur.

Les mots du code de vérification sont traduits : `VerificationCode` contient trois numéros de mots (0–63) et un nombre,
et chaque paquet nomme les mêmes 64 choses dans le même ordre (`Verification.Word.00` … `Verification.Word.63`). Le code
est donc le même des deux côtés, quelles que soient leurs langues, et deux personnes avec des langues d'interface
différentes voient des traductions des mots de l'autre.

Ce qui ne dépend pas de la langue de l'interface :

- sur le réseau circulent des motifs, pas des textes : `rejected` porte un `RejectReason`, `bye` n'a pas de texte ; le
  lecteur formule le motif dans sa propre langue (l'hôte et un participant peuvent utiliser des langues différentes) ;
- l'assistant des tunnels et du pare-feu (un processus séparé avec des droits d'administrateur) ne connaît aucune
  langue : il rapporte des faits (programme, code de sortie, sortie), et l'application en fait des mots
  (`TunnelHelper.DescribeFailure`) ;
- les messages du système et de .NET (`Win32Exception`, `HttpRequestException`) et la sortie des programmes externes
  s'affichent tels quels ; les messages du journal destinés aux développeurs (`ILogger`) restent en anglais, seule
  l'étiquette du niveau dans une ligne du journal est traduite.

## Page du projet, rejoindre par lien et instance unique

La page `Sources/Apps/Golether.Pages` (GitHub Pages, les adresses sont dans `ProjectSite`) est une commodité, pas une
dépendance : une clé fonctionne sans elle, le serveur de rendez-vous peut être saisi à la main, la source des mises à
jour peut être remplacée.

- **Lien d'invitation.** `join/` lit l'invitation après le `#` (le navigateur n'envoie pas cette partie au serveur),
  affiche le nom de la séance et celui de l'hôte et va vers `golether://join/v1/…`. La page ne charge rien depuis
  d'autres serveurs et n'envoie rien nulle part (`Content-Security-Policy`), et elle retire aussitôt l'invitation de la
  barre d'adresse. Un second lien ouvert dans le même onglet fait recharger la page, ainsi elle ne délivre jamais
  l'invitation précédente.
- **Le schéma `golether://`** est enregistré à l'installation : Windows utilise `Software\Classes\golether`
  (Inno Setup, `HKA`), macOS `CFBundleURLTypes` dans `Info.plist`, Linux `MimeType=x-scheme-handler/golether` dans le
  fichier `.desktop`.
- **Instance unique** (`SingleInstance`) : un mutex nommé par utilisateur et dossier de données décide qui est le
  premier ; un second lancement transmet ses arguments au premier par un tube nommé ouvert au seul utilisateur courant, et
  se termine. Le message est limité en taille et lu comme une courte liste de chaînes. Sous macOS, un lien arrive comme
  un événement (`IActivatableLifetime`).
- **Rejoindre n'est jamais silencieux.** N'importe quelle page peut ouvrir `golether://`, donc
  `MainWindowViewModel.OfferInviteAsync` lit d'abord l'invitation puis demande : « rejoindre la séance ? » ou, quand une
  séance est en cours, « passer à une autre séance ? ». Les noms de la question viennent de l'invitation, c'est-à-dire
  qu'ils ont été écrits par son auteur ; qui est vraiment l'hôte, c'est la clé épinglée et le code de vérification qui
  le confirment.
- **Adresse du serveur de rendez-vous** (`RendezvousMode`) : « Automatiquement » signifie que `RendezvousDirectory` lit
  le `config.json` de la page (jusqu'à 5 secondes, jusqu'à 4 Kio), sinon prend la dernière bonne réponse du réglage
  `network.rendezvousDirectory`, sinon la séance tourne sans serveur et l'hôte voit un événement à ce sujet ; « En
  direct » signifie sans serveur ; « Mon propre serveur » signifie l'adresse du réglage `network.rendezvousServer`.
  L'adresse dans le fichier est scellée par `EndpointSeal` (AES-256-GCM, la clé est intégrée à l'application) : c'est un
  masque contre les scanners, pas un secret, puisque la clé est dans le code ouvert et que l'adresse fait partie de
  chaque invitation. Un fichier falsifié pourrait montrer à un serveur tiers qui rencontre qui et gâcher la rencontre,
  mais ne pourrait ni lire une séance ni se faire passer pour l'hôte : le participant épingle la clé de l'hôte depuis
  l'invitation. Le texte du fichier est produit par l'utilitaire du propriétaire `Golether.AdminSettings` (un dépôt
  séparé) avec sa propre copie de l'algorithme ; `EndpointSealTests` garde un échantillon de sa sortie.

## Mises à jour et rapports

- `UpdateService` lit le manifeste sur la page du projet (`updates.json`) ou à l'adresse des réglages (`updates.url`,
  uniquement `https://` ou une adresse locale) et compare la version. L'application signale une nouvelle version par une
  barre dont le bouton ouvre la page de téléchargement (le champ `page` de la version, sinon `url`) ; la case « Ignorer
  cette version » enregistre la version dans `updates.ignoredVersion`, et la vérification se désactive avec le réglage
  `updates.check`. Rien n'est téléchargé ni installé tout seul. Le téléchargement avec vérification SHA-256
  (`DownloadAsync`) est toujours dans le service, mais l'interface ne l'appelle pas ; sans hachage dans le manifeste, il
  refuse.
- `FileLogProvider` écrit le journal dans `data/logs/golether-<date>.log` (7 jours, jusqu'à 8 Mio par jour), en retirant
  les longues chaînes hexadécimales, les clés et les mots de passe du relais.
- Une exception non gérée sur laquelle l'application s'est arrêtée, et les échecs des tâches d'arrière-plan que personne
  n'attendait, arrivent aussi dans le journal (`App.LogCrashes`) : après un plantage, il y a de quoi joindre à un
  rapport.
- `DiagnosticReport` en fait le rapport : version, système, composants, l'état de la séance (sans le nom du fichier) et
  la fin du journal.
- Le programme d'installation (`Scripts/App/golether.iss`, Inno Setup) demande pour qui installer : « seulement pour
  moi » (par défaut) installe dans `%LOCALAPPDATA%\Programs\Golether` sans droits d'administrateur, avec les données
  dans `data` à l'intérieur de l'installation ; « pour tout le monde » installe dans `C:\Program Files\Golether`, place
  `golether.shared` à côté de `golether.install`, et les données de chaque utilisateur se trouvent dans
  `%LOCALAPPDATA%\Golether`. Le choix est une page de l'assistant : Inno Setup ne peut pas changer ses droits en cours de
  route, donc « pour tout le monde » relance l'installation avec des droits d'administrateur (`/ALLUSERS`). L'assistant
  parle anglais, allemand, espagnol, français, portugais et russe : la langue de Windows est présélectionnée, l'anglais
  quand l'assistant ne la parle pas. Les images avec le logo sont dessinées par
  `Scripts/Assets/generate-installer-art.ps1`. Les données personnelles ne sont jamais écrasées et ne sont supprimées
  qu'avec un accord séparé. Le programme d'installation du serveur de rendez-vous (`Scripts/Server/golether-server.iss`)
  est construit de la même façon, mais installe toujours pour tous les utilisateurs.

## Données

L'application est autonome : `AppDataPaths` cherche le marqueur `golether.install` dans le dossier du programme et
jusqu'à trois dossiers parents (les paquets le placent à la racine de `Golether/`, à côté de `app/` ou de `Golether.app`)
et garde tout dans `data` à côté ; sans le marqueur (une construction depuis `bin`), dans `data` à côté de l'exécutable.
Le profil utilisateur n'est pas utilisé, sauf pour une installation « pour tous les utilisateurs » (le marqueur
`golether.shared`), où un utilisateur ordinaire ne peut pas écrire ; les données des premières versions dans
`%LOCALAPPDATA%\Golether` sont déplacées une fois. `GOLETHER_DATA_DIR` remplace le chemin pour le développement et les
tests.

| Table | Contenu |
|---|---|
| `Contacts` | appareils connus : nom, indicateur de confiance, dernière adresse, heure |
| `HostTunnelInterfaces` | clés protégées et paramètres de l'interface de l'hôte |
| `Tunnels` | offres et tunnels : rôle, statut, adresse, pair, secrets protégés |
| `Settings` | réglages (nom d'utilisateur, langue de l'interface `ui.language`, volume, appareils) |

Le schéma est créé par les migrations au lancement de l'application ou via `Golether.Dbs.SQLite.DbMigrator`.

## Golether dans un navigateur (prototype)

`Sources/Apps/Golether.Browser` fait tourner les mêmes `HostSession` et `ParticipantSession` dans un navigateur : .NET
compilé en WebAssembly, avec les pièces du navigateur en dessous. Rien n'est installé et il n'y a pas de compte : on
ouvre la page, on choisit un fichier et on envoie le lien.

- **Transport.** Un navigateur ne peut ni ouvrir une connexion TCP ni écouter sur un port, donc chaque flux d'une
  séance (Control, MediaData) est un canal de données d'une connexion WebRTC (SCTP sur DTLS). `DataChannelStream` fait
  des messages d'un canal le flux que lisent les séances ; `WebRtcListener` et `WebRtcConnector` prennent la place de
  l'écouteur et du connecteur TLS. Les flux de relais ne servent pas : un navigateur a son propre ICE.
- **Rencontre.** Les côtés se passent les descriptions de la connexion (SDP et candidats ICE) par le WebSocket du
  serveur de rendez-vous ([RendezvousServer.md](RendezvousServer.md)) ; STUN vient du même serveur. Le film, le
  contrôle et la discussion passent directement entre les navigateurs.
- **Qui est en face.** La clé de l'appareil est un ECDSA P-256 de WebCrypto, non exportable et gardé dans IndexedDB du
  site ; le `PeerId` se calcule comme sur le bureau. Après la poignée de main DTLS, chaque côté signe les empreintes des
  deux certificats DTLS et la salle ([Protocol.md](Protocol.md)) : l'invité compare la clé avec l'invitation, l'hôte
  apprend le `PeerId` de l'invité. Un serveur qui échangerait les descriptions apporterait un autre certificat DTLS,
  et la signature ne tiendrait pas. Ensuite tout se passe comme dans l'application : le code de vérification avec
  engagement, l'admission par l'hôte, les limites d'une invitation.
- **Le fichier et le lecteur.** Le fichier de l'hôte est lu sur place (`Blob.slice`) par `OpenedFiles`, comme sur le
  téléphone, et servi dans les mêmes morceaux de 256 Kio avec SHA-256. L'élément `<video>` d'un invité demande
  `stream/<n>` au service worker de la page ; le worker prend les octets dans le cache de la séance : l'équivalent du
  protocole `golether://` de libmpv. L'élément du film est le `<avbridge-video>` d'avbridge (`Vendor/README.md` du
  projet) : le navigateur lit lui-même le MP4 et le WebM, le MKV est réempaqueté pour lui, et l'AVI ainsi que le son que
  les navigateurs ne décodent pas (AC-3, DTS) sont décodés par libav.js en WebAssembly. Chaque page choisit sa piste
  son, comme dans les applications ; un fichier dont la vidéo ne peut pas être décodée est refusé avec un message qui
  renvoie à l'application.
- **Écrans.** La page est dessinée par Avalonia (`Avalonia.Browser`) comme la fenêtre principale du bureau : son thème,
  ses panneaux et sa ligne de temps sont les fichiers de `Golether.UI`, compilés une fois de plus, et la discussion, les
  traits, les pistes, le volume, les tuiles et les langues avec leurs drapeaux sont les modèles de vue de
  `Golether.Client`. L'élément du film est sous le canevas d'Avalonia, qui reste transparent là où aucun contrôle ne
  peint : les boutons, les traits et les réactions sont dessinés par-dessus le film, et un clic sur le film le lance ou
  le met en pause. Les images des caméras sont copiées dans les tuiles environ douze fois par seconde, comme le bureau
  dessine ses images.
- **Caméras, voix et partage.** `Golether.Media.Conference.Browser` est l'`IConferenceMedia` d'un navigateur : les
  décisions (qui offre, quels signaux sont acceptés, quand une connexion échouée est refaite, le flux économe, qui
  parle) sont prises en .NET selon les règles des applications (`SignalRules`, `ConnectionRules`,
  `VideoQualityPolicy`, `VoiceActivityDetector`) et testées sans navigateur ; `conference.js` ne tient que les
  `RTCPeerConnection`, les pistes et les canaux de données. Chaque paire de participants a sa propre connexion, comme
  sur le bureau, avec VP8 et Opus en tête et le canal `golether`, donc les spectateurs se passent des morceaux du film
  comme dans les applications. Le navigateur vérifie le certificat DTLS contre l'empreinte de la description, qui
  n'arrive que par la séance authentifiée. Un navigateur ne peut pas encore utiliser le relais de l'hôte : une paire
  sans chemin direct ne voit pas les caméras, et ses morceaux viennent de l'hôte. La caméra et le micro sont demandés
  au clic sur « Créer » ou « Rejoindre », comme l'exige un téléphone ; la page d'une séance garde l'écran allumé.
- **Invitation.** L'hôte n'a pas d'adresse, donc son invitation ne porte que la salle (`endpoints` est vide). Le lien
  est l'adresse de la page avec l'invitation après `#` ; la page la retire aussitôt de la barre d'adresse.
- **Rencontres mixtes.** Les applications parlent le même transport : `Golether.Transports.WebRtc` garde la salle
  d'un hôte applicatif dans la signalisation (`WebRtcSessionHost`) et rejoint un hôte en invité
  (`WebRtcSessionConnector`) ; `GStreamerDataLink` fait la connexion avec un `webrtcbin` de canaux de données
  seulement et n'ouvre aucun canal avant que le certificat DTLS de l'autre côté corresponde à l'empreinte de sa
  description. Ainsi un hôte sur ordinateur ou téléphone accepte des invités d'un navigateur, une application rejoint un
  hôte dans un navigateur, et deux applications qu'aucun autre chemin n'a reliées essaient celui-ci en dernier.
  L'adresse de la signalisation vient de `config.json` de la page du projet (`signal`, un `hôte:port` scellé), en mode « Automatiquement »
  seulement : avec un serveur de rencontre privé, l'invitation n'a pas de chemin pour navigateurs, et la page le dit.
- **Limites du prototype.** Dessiner, un avatar à soi et les sous-titres sont des fonctions de l'application : le stylo
  reste sur la barre du lecteur, verrouillé, avec l'indication « Utilisez l'application pour cette fonction », les
  pistes disent que les sous-titres ne sont pas disponibles, et il n'y a pas d'avatar à soi (les avatars des autres sont
  montrés). Pas de dossiers montrés ni de « reprendre là où on s'est arrêté » ; un onglet tient une séance, et l'onglet
  de l'hôte doit rester ouvert. La page fait environ 6,5 Mo compressés (.NET, Avalonia avec Skia, les séances ; le JSON
  est généré à la compilation, donc la compilation est élaguée) ; avbridge vient avec le premier film, libav.js
  seulement avec un fichier qui en a besoin. Le code de la page vient du site à chaque visite, donc le site lui-même
  fait partie de la confiance.

Compiler la page demande la charge de travail `wasm-tools` de .NET (`dotnet workload install wasm-tools`) : Avalonia lie
Skia au WebAssembly de .NET.

Un essai sur un ordinateur : le serveur avec la signalisation activée, la page publiée sur `http://localhost:47950`
(les adresses des serveurs sont en clair dans `wwwroot/config.json` ; la page publiée porte `config.json` de la page
du projet et ouvre ses sceaux avec WebCrypto) :

```bash
dotnet run --project Sources/Apps/Golether.Web.Server -- --Signal:Enabled=true
dotnet publish Sources/Apps/Golether.Browser -c Release -o artifacts/browser
# artifacts/browser/wwwroot → http://localhost:47950 (any static server)
```

## Étapes

| Étape | État |
|---|---|
| Fondations : solution, noyau, données, sécurité, transport, synchronisation, service du fichier, lecteur, interface, tests, paquets | **fait** |
| Installation automatique des composants en un clic (libmpv, GStreamer) | **fait** |
| Caméras et voix : GStreamer `webrtcbin`, « chacun avec chacun », annulation d'écho `webrtcdsp` | **fait** |
| Tunnels sans lancer le programme en administrateur (assistant UAC, pkexec, osascript), choix de la caméra et du micro, vérification du certificat DTLS | **fait** |
| Redirection automatique du port de l'hôte (NAT-PMP, UPnP IGD) | **fait** |
| Relais des caméras et de la voix par l'hôte (TURN à soi sur TCP), coupure des appareils d'un participant par l'hôte, volume et clics sur la vidéo | **fait** |
| Partage des morceaux entre spectateurs par des canaux de données WebRTC, vérifiés avec les hachages de l'hôte | **fait** |
| Pistes et sous-titres propres à chacun, reprise là où on s'est arrêté, attente que tous soient prêts avant le départ | **fait** |
| Discussion et réactions par le canal de la séance, volume par participant, indicateur de chargement sur la barre de lecture | **fait** |
| Qualité de caméra adaptative selon les statistiques de connexion, reconnexion automatique, rapport de diagnostic | **fait** |
| Programme d'installation Windows (Inno Setup) et vérification des mises à jour à une adresse configurable | **fait** |
| Écran de démarrage et le stylo : dessiner sur la vidéo, visible par tous les participants | **fait** |
| Règle du pare-feu Windows pour les connexions entrantes (une seule confirmation d'administrateur) | **fait** |
| Moteur AmneziaWG propre intégré à l'application (le composant `Tunnel`), sans toucher au client du système | **fait** |
| Adresse publique via STUN dans les paquets de tunnel et traversée du NAT depuis le port du tunnel | **fait** |
| Un tunnel vit tant que l'application tourne : suivi des tunnels montés et retrait à la fermeture | **fait** |
| Serveur de rendez-vous : l'hôte et le participant se rencontrent sans ports ouverts, TCP hole punching, STUN pour les caméras | **fait** |
| Page du projet, lien d'invitation qui ouvre l'application, instance unique, recherche automatique du serveur de rendez-vous | **fait** |
| Une invitation pour toute la bande, retrait d'un participant par l'hôte | **fait** |
| Six langues (anglais, allemand, espagnol, français, portugais, russe) dans l'application, le moniteur, les programmes d'installation, la page et la documentation ; mots traduits du code de vérification | **fait** |
| Montrer un dossier : images et vidéos avec sous-dossiers, regarder à part, zoom, sans métadonnées | **fait** |
| API de rendu de libmpv pour macOS et Wayland, QUIC pour Windows 11/Linux | prévu |
| Stockage des secrets Keychain / libsecret, programmes d'installation signés | prévu |

## Limitations connues de la version actuelle

- Les caméras et la voix passent en direct et, quand il n'y a pas de chemin direct, par le relais TURN de l'hôte sur les
  flux de la séance (`Relay`). Le son et la vidéo circulent alors dans TCP : avec des pertes sur la ligne, des retards
  sont possibles. Entre deux participants sans chemin direct, le trafic passe par l'ordinateur de l'hôte (chiffré avec
  DTLS-SRTP). Le chemin est choisi à la connexion : si l'UDP disparaît au milieu d'une rencontre, la paire ne passe au
  relais qu'après la reconnexion des caméras.
- Les états ICE de chaque connexion sont écrits dans le journal (`ICE to …: checking / connected / failed`) : ils
  montrent si un chemin réseau a été trouvé pour les caméras.
- Les caméras et les voix signalent leurs pannes au lieu de se taire : une connexion coupée avec un participant est
  marquée sur sa vignette et dans le fil des événements (de même que son retour) ; une sortie audio arrêtée est relancée
  jusqu'à trois fois, puis signalée ; une caméra ou un micro qui ne donne rien pendant 8 secondes est tenu pour
  défaillant (pas sur un téléphone, qui perd la caméra hors de l'écran). La voix porte la FEC intrabande d'Opus : un
  paquet perdu isolé est restitué à partir du suivant.
- Le micro est débarrassé non seulement des voix des autres, mais aussi du film : l'annuleur d'écho (`webrtcdsp`) reçoit
  comme référence tout ce que jouent les haut-parleurs. Sous Windows, c'est la capture en boucle du périphérique de
  sortie par défaut (`wasapi2src loopback=true`), sous Linux le moniteur de la sortie par défaut de
  PulseAudio/PipeWire ; le film et les voix y sont joués, la référence contient donc les deux. Sous macOS, seules les
  voix des autres servent de référence : Core Audio ne laisse pas une application enregistrer la sortie sans
  périphérique virtuel. Un téléphone annule l'écho lui-même (le mode voix du micro). Si la capture de la sortie échoue
  sans cesse (trois fois de suite), les voix redeviennent la seule référence.
- Une voix est jouée au rythme où elle arrive : après un blocage du réseau, les paquets en retard qui arrivent d'un coup
  resteraient devant le mélangeur et la voix traînerait derrière les lèvres jusqu'à la fin de la session. Chaque entrée
  du mélangeur garde au plus 100 ms et lâche le son le plus ancien au-delà.
- La coupure des appareils d'un participant est exécutée par le programme du participant ; un client modifié peut
  l'ignorer.
- Qui parle, chaque participant le détermine lui-même d'après le niveau sonore (`VoiceActivityDetector` : −42 dBFS,
  60 ms pour démarrer, 450 ms de maintien) : sa propre voix d'après une branche séparée de la chaîne du micro, celle des
  autres d'après le son reçu.
- Sous Windows, mpv crée sa fenêtre désactivée (`WS_DISABLED`), donc les clics sur la vidéo sont captés par la fenêtre
  conteneur `VideoHost` (une procédure de fenêtre remplacée) ; sous Linux et macOS, les clics arrivent par les liaisons
  d'entrée de mpv.
- La qualité de la caméra s'adapte à chaque participant : avec des pertes ≥ 5 %, un aller-retour 250 ms au-dessus de
  l'habituel (le plus petit des cinq dernières minutes) ou ≥ 1,5 s tout court (deux sondes de suite, statistiques de
  `webrtcbin`), un participant reçoit un flux économique de 320×180 à 10 images/s, et après cinq bonnes sondes
  (pertes ≤ 1 %, moins de 100 ms au-dessus de l'aller-retour habituel) le 640×360 habituel revient. Un long
  aller-retour seul n'est pas une raison : un participant sur un autre continent en a 300 à 500 ms sur une ligne vide,
  et avec une borne fixe de 0,5 s il recevait le flux économique pour de bon. Le flux économique fait une image clé
  toutes les 3 s : à son faible débit, une par seconde laissait les images intermédiaires en gros blocs, et un récepteur
  qui a perdu un morceau en demande une de toute façon. L'encodeur économique ne travaille que tant que quelqu'un en a
  besoin ; le basculement se fait sur une image clé.
- Un paquet perdu d'une caméra est redemandé (NACK) et renvoyé (RTX) dans les 300 ms du tampon de gigue. S'il
  n'arrive pas à temps, le dépaqueteur ne transmet plus rien jusqu'à une image clé et en demande une à l'émetteur
  (RTCP PLI) ; la demande remonte jusqu'à l'`appsrc` de la connexion, et `WebRtcPeer` la transmet à l'encodeur du
  flux que reçoit ce participant, au plus une fois toutes les 0,5 s par flux. La tuile garde un instant la dernière
  image entière au lieu de dessiner de nouvelles images par-dessus celle qui a été perdue. La cadence du flux
  économique ne fait que supprimer des images : elle ne comble pas les minutes où sa vanne était fermée avec des
  copies de la dernière image d'avant.
- Sous macOS, libmpv ouvre sa propre fenêtre (pas d'intégration sans l'API de rendu).
- Les éléments Avalonia ne peuvent pas être dessinés par-dessus la zone vidéo (airspace), donc les indications
  s'affichent à la place de la vidéo, et les réactions et traits du stylo dans une fenêtre transparente séparée qui
  laisse aussi passer les clics (sauf quand le stylo est actif).
- Pendant que l'application prépare ses données et ses clés, l'écran de démarrage `SplashWindow` est affiché ; la
  fenêtre principale est créée prête, donc on ne voit plus de cadre vide avec une zone transparente.
- Le pare-feu Windows considère un nouvel adaptateur (y compris de tunnel) comme un réseau public et rejette les
  connexions entrantes, donc `WindowsFirewall` lit les règles via l'objet COM `HNetCfg.FwPolicy2` (sans droits) et,
  quand il n'y a pas de règle pour cette copie, propose d'en ajouter une par une courte exécution de
  `Golether.exe --firewall-helper allow` via l'UAC. Il y a une seule règle, liée au programme, pas à un port.
- Les tunnels ne sont modifiés avec des droits d'administrateur que pendant l'opération : Windows lance
  `Golether.exe --tunnel-helper` via l'UAC, Linux utilise `pkexec`, macOS `osascript … with administrator privileges`.
  Il n'y a pas de service permanent, donc chaque modification d'un tunnel demande une confirmation.
- Un dossier montre JPEG, PNG, WebP, GIF et BMP tels quels, HEIC, AVIF et TIFF via le composant vidéo de l'hôte ; les
  fichiers RAW des appareils photo ne sont pas montrés. Le zoom d'une image ne change qu'un écran.
