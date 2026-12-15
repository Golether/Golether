# Arquitetura do Golether

## Objetivo

Ver filmes e fotografias em conjunto, com as câmaras dos participantes:

- o vídeo ocupa a maior parte da janela, os quadros dos participantes ficam à direita (até 5 pessoas, incluindo o
  anfitrião);
- o vídeo está sincronizado para todos; pausa, salto e início feitos por qualquer participante aplicam-se a todos;
- no início, todos começam na mesma posição no mesmo momento;
- o ficheiro não fica guardado num servidor: o anfitrião serve-o na qualidade original;
- um ping acima de 1000 ms é aceitável, uma ligeira dessincronização é tolerável;
- um estranho não se consegue ligar; quando o caminho direto está bloqueado, usa-se o AmneziaWG.

## Decisões

| Questão | Decisão | Porquê |
|---|---|---|
| Como o vídeo viaja | O ficheiro original é enviado em partes de 256 KiB, não um fluxo de transmissão | Não se perde qualidade, o ping só afeta o tempo de sincronização |
| Leitor | libmpv (P/Invoke), o seu próprio protocolo `golether://` | O descodificador do FFmpeg, como no MPC, mas funciona em todos os sistemas e é controlado com precisão |
| Transporte | TLS mútuo sobre TCP, chaves fixadas | `System.Net.Quic` não funciona no Windows 10 nem no macOS; o QUIC é uma otimização futura |
| Sincronização | O estado é definido pelo tempo, o anfitrião decide, relógios ao estilo do NTP | O atraso de entrega não afeta o resultado |
| Segurança | Chave de dispositivo ECDSA P-256, convites de curta duração, admissão pelo anfitrião, código de verificação | Sem autoridade de certificação e sem servidor |
| Túneis | AmneziaWG “cada um com o anfitrião”, os pacotes “oferta / resposta” são passados pelas próprias pessoas | Sem VPS próprio |
| IP cinzentos sem reencaminhamento de portas | Servidor de encontro próprio: apresenta os lados e responde a STUN, a ligação é aberta diretamente (TCP simultaneous open) | O servidor não retransmite nada e não vê nada da sessão; basta uma máquina com IP público |
| Câmaras e voz | GStreamer `webrtcbin` | LGPL, WebRTC, captura e cancelamento de eco num só framework; o SIPSorcery é incompatível com a GPL |
| Dados | SQLite, esquema através do FluentMigrator, acesso através do EF Core | Um requisito do projeto |
| Idiomas | Os textos estão em ficheiros JSON, um por idioma; o código obtém um texto por chave do pacote do idioma escolhido | Um idioma novo é um ficheiro novo, o código não tem ramificações por idioma |

## Módulos

```
Sources/
  Core/Golether.Core                       PeerId, PlaybackState, DriftCorrector, MediaDescriptor, PeerEndpoint, AppDataPaths
  Core/Golether.Localization               idiomas: ficheiros JSON com textos, escolha do idioma, Localizer e Texts
  Core/Golether.Core.Data                  EF Core: contactos, túneis, definições
  Core/Golether.Core.Data.Migrations       FluentMigrator: migrações com scripts SQL e o executor
  Core/Golether.Core.Data.Migrations.SQLite scripts SQL e versões para SQLite
  Database/Golether.Dbs.SQLite.DbMigrator  o migrador de consola
  Security/Golether.Security               chave do dispositivo, proteção de segredos, convites, código de verificação,
                                           admissão, o endereço selado do servidor de encontro
  Security/Golether.Security.Android       segredos sob uma chave do Android Keystore
  Components/Golether.Components          catálogo de componentes nativos (libmpv, GStreamer, AmneziaWG), procura e instalação
  Tools/Golether.Tools.Components          o utilitário golether-components: prepara os componentes para compilar um pacote
  Transports/Golether.Transports.Abstractions  PeerStream, conector e escuta, FrameChannel
  Transports/Golether.Transports.Tls       mTLS sobre TCP com uma chave fixada
  Transports/Golether.Transports.PortMapping  reencaminhamento de portas no router: NAT-PMP e UPnP IGD, renovação da concessão
  Transports/Golether.Transports.Relay     o relé TURN do anfitrião para câmaras e voz (RFC 5766 sobre TCP)
  Transports/Golether.Transports.Rendezvous  protocolo do servidor de encontro, cliente do anfitrião e do participante, TCP hole punching
  Transports/Golether.Transports.WebRtc    sessões sobre canais de dados WebRTC: cliente de sinalização, provas de chaves, sala do anfitrião, convidado
  Sync/Golether.Sync                       protocolo, estimativa do desvio dos relógios, PlaybackAuthority, PlaybackFollower
  Media/Golether.Media.Streaming           servidor de partes, cliente paralelo, cache, leitura antecipada, fluxo para o leitor
  Media/Golether.Media.Player              libmpv (P/Invoke, incorporação, golether://), um leitor simulado
  Media/Golether.Media.Player.Android      libmpv no Android: os descodificadores por hardware do FFmpeg
  Media/Golether.Media.Conference          contrato de câmaras e voz, um substituto
  Media/Golether.Media.Conference.Browser  câmaras e voz de um navegador: as decisões, testadas sem navegador
  Media/Golether.Media.Conference.GStreamer  câmaras e voz: captura, VP8/Opus, webrtcbin, misturador, cancelamento de eco
  Media/Golether.Media.Conference.GStreamer.Android  o arranque do GStreamer no Android
  Tunnels/Golether.Tunnels.AmneziaWG       chaves X25519, ofuscação, .conf, pacotes assinados, controlo através da CLI
  Session/Golether.Session                 HostSession e ParticipantSession
  Session/Golether.Session.Hosting         uma sessão organizada na sua rede: escuta, retransmissor TURN, sala do servidor de encontro, portas do router, convites
  Apps/Golether.Client                     camada comum do cliente: serviços, modelos de visão e controlos sem janelas, as cores do tema, recursos só das aplicações (não do navegador)
  Apps/Golether.Mobile                     os ecrãs do cliente móvel: Avalonia, uma vista em vez de janelas, tema e ícones próprios
  Apps/Golether.Mobile.Android             o pacote Android: atividade, serviço em primeiro plano da sessão, componentes nativos
  Apps/Golether.Browser                    a versão para navegador (um protótipo): as sessões em WebAssembly sobre WebRTC, os ecrãs do ambiente de trabalho desenhados pelo Avalonia
  Apps/Golether.UI                         Avalonia: janela, diálogos, composição de dependências
  Apps/Golether.Web.Server                 o servidor de encontro (uma aplicação à parte, ver RendezvousServer.md)
  Apps/Golether.Web.Server.Contracts       o que o servidor e o monitor partilham: definições, nomes do serviço, estado, registo
  Apps/Golether.Web.Server.UI              Golether Server Monitor: o estado, o registo, o serviço e as definições
  Apps/Golether.Pages                      a página do projeto no GitHub Pages: página inicial, convites por ligação, os
                                           ficheiros com a versão mais recente e o endereço do servidor de encontro (estáticos)
```

As dependências apontam para dentro: o Core não depende de nada; a interface junta tudo em `AppServices`.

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

## Canais entre os nós

Cada fluxo é uma ligação TLS separada com o preâmbulo `GLTH`, uma versão e uma finalidade:

- **Control**: mensagens JSON da sessão (boas-vindas, estado, relógios, estados), uma ligação por participante.
- **MediaData**: pedidos binários de partes do ficheiro. Um participante abre até 4 ligações paralelas para que, em
  ligações com RTT grande, a velocidade não fique limitada por um único fluxo TCP.
- **Relay**: o tráfego TURN das câmaras e da voz para o relé do anfitrião viaja num fluxo TLS da sessão, pela mesma rota
  que os outros fluxos (um endereço direto ou um encontro através do servidor de encontro). Do lado do participante, o
  `webrtcbin` aponta para a porta local do `RelayTunnel` (`127.0.0.1`); todas as ligações feitas para ela partilham um
  fluxo `RelayShared` como canais do `RelayMultiplexer` (com um anfitrião de uma versão anterior, cada uma recebe um
  fluxo `Relay` próprio); o anfitrião entrega cada canal de um participante admitido ao `TurnServer`. É por isso que as
  câmaras e a voz funcionam onde quer que a sessão funcione, mesmo com o UDP bloqueado e a porta do relé fechada a partir
  de fora. O ICE continua a oferecer também UDP direto e usa-o quando passa.
  Sobre TCP, uma rota lenta não perde os pacotes das câmaras e da voz, fá-los esperar, e a espera só cresce. Por isso
  o túnel do participante e o relé do anfitrião leem cada trama TURN de imediato e guardam-na numa fila própria
  (`RelaySendQueue`): um datagrama que esperou lá mais de 150 ms é descartado (a voz cobre a falha com a sua correção de
  erros, o vídeo com a próxima imagem-chave); os pedidos e as respostas, nunca. O buffer de envio do sistema para os
  fluxos do relé é de 64 KiB, para que a espera não se esconda lá, e uma resposta do relé a um cliente lento nunca
  trava a leitura do que esse cliente envia.
  O fluxo partilhado pode abrir só depois de a primeira ligação WebRTC ter desistido de procurar o relé (um encontro
  através do servidor de encontro leva segundos). Por isso o lado que oferece refaz a ligação que falha (ICE ou
  DTLS) ou não se estabelece em 20 segundos ao fim de 3, 6, 12, 24 e depois a cada 30 segundos; a sua nova oferta
  leva outro identificador de sessão na linha `o=` (o certificado DTLS é um por processo) e substitui a ligação do
  lado que responde.
- **TURN** (porta da sessão + 1): o relé `Golether.Transports.Relay` para WebRTC (RFC 5766 sobre TCP, retransmissão sobre
  UDP). Só os participantes de versões anteriores precisam de uma porta própria. As credenciais do relé são criadas para
  uma sessão e só chegam a um participante nas boas-vindas após a admissão; o relé só reencaminha pacotes para endereços
  para os quais o cliente criou uma permissão. Não é dada permissão para os endereços do próprio computador do anfitrião
  (loopback), para endereços de difusão e multidifusão (incluindo o endereço de difusão de uma rede do anfitrião) nem
  para os blocos reservados `0.0.0.0/8` e `240.0.0.0/4`, e os datagramas para portas abaixo de 1024 nunca são
  retransmitidos: todos os participantes conhecem a palavra-passe do relé, e ela não pode abrir caminho para os serviços
  do anfitrião nem da sua rede. Os outros endereços do anfitrião continuam permitidos: é por eles que as câmaras de um
  participante chegam ao anfitrião. Um participante tem no máximo 16 clientes do relé, para não tirar o lugar aos
  outros. Uma atribuição que o cliente não renovou antes de expirar é
  fechada juntamente com a ligação, para que clientes desaparecidos não ocupem lugar. Os meios continuam cifrados com
  DTLS-SRTP; o anfitrião não os consegue ver.
- **Encontro através do servidor de encontro**: se nenhum endereço do convite respondeu em 4 segundos, o participante
  encontra-se com o anfitrião através do servidor indicado no convite: ambos se ligam ao servidor a partir das portas de
  onde vão perfurar, ficam a saber os endereços públicos um do outro e ligam-se diretamente um ao outro no mesmo momento.
  A ligação perfurada leva o mesmo TLS com a chave fixada; o anfitrião entrega essas ligações ao seu `TlsPeerListener`
  (`Adopt`). A rota escolhida é usada para todos os fluxos da sessão. Pormenores: [RendezvousServer.md](RendezvousServer.md).
- **Moderação**: a mensagem `moderate` do anfitrião desliga o microfone e/ou a câmara de um participante; o protocolo não
  tem um comando para os ligar. Os participantes indicam o estado dos seus dispositivos nos estados (`MicrophoneOff`,
  `CameraOff`).

Formatos em pormenor: [Protocol.md](Protocol.md).

## Sincronização

O estado da sessão (`PlaybackState`): “no momento `ReferenceTime` segundo o relógio do anfitrião, a posição era
`Position` e a velocidade `Rate`”. Cada nó calcula por si a posição necessária: `Position + (now − ReferenceTime) × Rate`.

- **Relógios.** Um participante envia sondas `ping/pong` (6 rápidas, depois uma a cada 2 s). O desvio
  `((t1 − t0) + (t2 − t3)) / 2` é tirado da sonda com a menor RTT numa janela de 16. Enquanto o desvio não for
  conhecido, o estado não é aplicado ao leitor.
- **Decisões.** O `PlaybackAuthority` no anfitrião aceita os pedidos de todos os participantes pela ordem em que chegam
  (ganha o último) e atribui versões. Os nós só aplicam versões mais recentes.
- **Início.** A reprodução é agendada para `now + max(RTT) + 1,5 s` (no máximo 8 s); a interface mostra uma contagem
  decrescente.
- **Pausa.** Quem a inicia pausa de imediato e envia a sua imagem; os outros passam para ela.
- **Sem eco de comandos.** As intenções do utilizador vêm apenas dos comandos da interface; os eventos do mpv não são
  reencaminhados. Assim, uma ação aplicada por ordem de outra pessoa nunca volta a ser enviada.
- **Correção** (`DriftCorrector`):

| Desvio | Ação |
|---|---|
| < 150 ms | nada (se já estiver em curso uma correção, até 50 ms: histerese) |
| 150 ms – 2 s | velocidade ± até 5 % durante 8 s, o tom é mantido |
| > 2 s | um salto exato; sem correção durante 1,5 s após um salto |

- **Fim do filme.** Quando a posição esperada atinge a duração, o anfitrião fixa uma pausa na última imagem (causa
  `Ended`). Um seguidor nunca espera uma posição além da duração e, no fim, nem salta nem inicia o leitor (o mpv com
  `keep-open` pausa sozinho). “Reproduzir” no fim começa o filme do início.
- **Carregamento.** A política `WaitForAll`: se um participante estiver a carregar e mais de 2 s atrasado, o anfitrião
  pausa todos e continua quando cada um tiver ≥ 5 s de dados. A alternativa é `LetLaggardsCatchUp`.
- **Preparação antes do início.** Com `WaitForAll`, “reproduzir” primeiro põe todos em pausa na posição necessária
  (causa `WaitingForParticipants`) até cada participante ter o ficheiro aberto e ≥ 5 s carregados nessa posição (perto do
  fim do filme: o que restar). Depois a sessão começa sozinha (`ParticipantsReady`). O anfitrião pode saltar a espera
  (`PlayNow`), e ao fim de 45 segundos a espera termina sozinha; ambos dão a causa `StartedWithoutWaiting`.

## Conversa, reações, a caneta e o regresso

- As mensagens da conversa, as reações e os traços da caneta viajam pelo mesmo canal TLS da sessão que a sincronização:
  o anfitrião verifica o conteúdo, limita a frequência, coloca o remetente verificado e envia-os a todos. Nada é escrito
  em disco.
- As reações vivem 3 segundos e são desenhadas numa janela transparente separada por cima do vídeo (caso contrário, a
  janela do mpv tapá-las-ia). No Windows, essa janela responde `HTTRANSPARENT` ao teste de impacto, por isso os cliques
  no vídeo atravessam-na. A janela fica aberta durante toda a sessão: as ligações de dados de um popup fechado ficam
  inativas, e uma reação que já desapareceu voltaria na próxima vez que abrisse.
- A mesma janela cobre toda a área do vídeo e transporta o `StrokeCanvas`, a tela da caneta. Enquanto a caneta está
  desligada, a janela continua transparente para o rato; quando o botão é premido,
  `ClickThroughWindow.SetClickThrough` deixa de responder `HTTRANSPARENT` e a tela recebe ela própria os eventos do
  ponteiro. O `DrawingViewModel` junta pontos e envia-os em lotes (~60 ms), e só desenha o que o anfitrião devolveu,
  incluindo os seus próprios traços, para que a ordem seja a mesma para todos.
- As coordenadas de um traço são frações da *imagem*, não da janela: o `StrokeCanvas` calcula o retângulo da imagem a
  partir da proporção indicada pelo mpv (`video-params/aspect`), para que o sítio rodeado coincida seja qual for a forma
  das janelas. A cor de um traço é a cor do participante em `ParticipantColors`, a mesma do avatar.
- Ao ser admitido, um participante recebe um bilhete (`reconnectTicket`) válido até ao fim da sessão. Depois de uma
  quebra, o `ParticipantReconnector` tenta voltar oito vezes com pausas de 2, 3, 5, 10, 20 e 30 segundos; o anfitrião confirma a
  entrada de cada vez.

## Troca de anfitrião

O anfitrião é o centro da sessão: todos estão ligados a ele, ele serve o ficheiro e mantém o reencaminhamento, a sala
no servidor de encontro e a porta no router. Por isso um novo anfitrião não recebe apenas direitos: a sessão muda-se
para ele.

- `SuccessionRoster` no anfitrião guarda a ordem em que os participantes entraram (um dispositivo que volta mantém o
  seu lugar), os participantes por quem outro anfitrião se responsabilizou e as ofertas dos participantes para
  conduzir a sessão (`HostCandidate`: quantas pessoas cabem nas suas sessões, os endereços da sua porta de sessão e a
  sala que ocupará no servidor de encontro da sessão). `HostSession.GetSuccession` faz o plano (`SuccessionPlan`) e
  envia-o a todos os que seguem o anfitrião. Um candidato conduz `n` pessoas se `n` não passar o seu limite (5 num
  computador, 3 num telemóvel).
- **Passagem** (`HostSession.HandOverAsync`): o participante escolhido abre a sua sessão (`SessionHosting` com a sua
  porta de sessão, o servidor de encontro e a sinalização da sessão e a sala que ofereceu), recebe os participantes
  com `HostSession.Vouch` e responde. Os outros recebem `move`, e `ParticipantReconnector.FollowAsync` leva-os até lá.
  O anfitrião sai («Terminar» ou fechar a janela) ou chega ao novo anfitrião como participante (o menu de um mosaico).
  O que está a ser mostrado para para todos: o ficheiro estava no anfitrião anterior.
- O novo anfitrião responde e espera que o anterior feche a ligação (`ParticipantSession.WaitForReleaseAsync`, no
  máximo `SessionOptions.ReleaseTimeout`): quem fecha primeiro enquanto o outro lado ainda envia reinicia a ligação, e
  a resposta pode perder-se. Um anfitrião que mantém a ligação não aceitou a resposta: o participante fecha a sessão
  que abriu e fica.
- **Anfitrião perdido**: `ParticipantReconnector.RunAsync` tenta voltar ao anfitrião durante 40 segundos e depois segue
  o plano: o participante seguinte assume a sessão (`IReconnectionClient.TakeOverAsync`), os outros juntam-se a ele, e
  um sucessor que não responde três vezes é saltado. Um anfitrião que volte depois encontra a sua sessão vazia.
- Ninguém volta a comparar um código: o novo anfitrião deixa entrar os participantes cujas chaves o anfitrião anterior
  indicou pelo canal protegido, e os participantes fixam a chave do novo anfitrião que o anterior indicou.
- **Túneis**: um túnel AmneziaWG leva de um participante só ao anfitrião, por isso um participante que veio por ele
  pode não chegar ao novo anfitrião. O anfitrião conhece o endereço a que cada participante chegou
  (`ParticipantView.ReachedAt`); a aplicação de computador reconhece entre eles o de `golether0`
  (`TunnelWorkflow.IsHostTunnelAddress`) e nomeia esses participantes antes de uma passagem (`HandOverWarning`). A
  passagem em si não é recusada.
- Os telemóveis seguem a sessão, passam a sua e oferecem-se para conduzir uma de até 3 pessoas (com uma sala no
  servidor de encontro da sessão, porque um telemóvel raramente tem uma porta aberta). Um telemóvel que assume a sessão
  (`ParticipantConnection`) abre-a com `IHostConnection.OpenForSuccession`, e o ecrã passa para a sessão que conduz. Os
  navegadores não se oferecem nem seguem (não voltam a ligar-se): numa passagem, é-lhes dito que a sessão terminou.

## Mostrar uma pasta

- `GalleryFolder` (Media.Streaming) percorre a pasta escolhida sem seguir ligações: primeiro os ficheiros da pasta por
  ordem natural, depois as suas subpastas uma a uma, no máximo 16 níveis de profundidade e 100 000 ficheiros vistos.
  Reparte os ficheiros em imagens, imagens a descodificar (HEIC, AVIF, TIFF), vídeos e ficheiros RAW que ficam de fora.
- `GalleryCatalog` prepara os ficheiros em paralelo. `PictureLayout` lê só os cabeçalhos e compõe os bytes que os
  participantes recebem a partir de partes do ficheiro, sem EXIF/XMP nem comentários, sem os dados depois do fim de um
  JPEG e sem os blocos de metadados de PNG, WebP e GIF; a orientação volta como um bloco EXIF mínimo. As imagens a
  descodificar passam por `IFrameExtractor`: `MpvFrameExtractor` lança uma libmpv à parte, sem janela, com a saída
  de vídeo `image` e escreve um JPEG em `data/gallery/<apresentação>`; do mesmo modo, uma imagem de um vídeo passa
  a ser a sua miniatura. As chaves são aleatórias em cada apresentação, e a pasta de uma apresentação é apagada quando
  ela termina.
- `ChunkServer` serve o filme e, através de `ISharedFileSet`, as imagens da apresentação atual pelas suas chaves, nas
  mesmas partes com SHA-256; os hashes das imagens não ficam em cache.
- `HostSession` é a autoridade sobre o ecrã comum: numera cada escolha (`show`), executa-as uma a uma e faz de um
  vídeo o filme (`media` + `state`) antes de o anunciar; uma imagem põe o filme em pausa. As miniaturas são feitas
  uma vez por apresentação, duas de cada vez, através de `IThumbnailRenderer` (SkiaSharp na interface).
- Na interface, `GalleryViewModel` mantém a faixa e a grelha (linhas de uma lista virtualizada, por isso dois mil
  elementos continuam leves), descodifica imagens para o ecrã através de `IPictureDecoder`, guarda as últimas seis,
  obtém as vizinhas antecipadamente e volta a pedir uma miniatura que não chegou (após 5, 15 e 45 segundos).
  `FolderBrowserViewModel` é o navegador de pastas do anfitrião: o seletor de pastas do sistema não mostra ficheiros.
- Uma imagem é desenhada pela Avalonia (`ZoomableImage`), não pelo mpv, por isso, enquanto se mostra uma, usa-se uma
  segunda camada de reações e traços dentro da própria imagem (um controlo não pode passar de uma janela para outra),
  e aí o ponteiro chega à imagem em qualquer sistema. O zoom é pessoal: `StrokeCanvas` coloca os traços pela mesma
  regra `PictureFrame`, por isso um traço fica no seu lugar.

## Servir o ficheiro

- `MediaDescriptor`: nome, tamanho, tamanho da parte, um identificador rápido (SHA-256 do tamanho e de três amostras de
  1 MiB).
- O `ChunkServer` entrega partes com o seu SHA-256; o cliente verifica o hash e o comprimento.
- O `RemoteChunkSource` remove pedidos duplicados e recria fluxos falhados (8 tentativas; a partir da terceira esperam
  0,5, 1, 2 e depois 4 s, pelo que uma quebra da linha de uns vinte segundos faz o leitor esperar em vez de fazer falhar
  a sua leitura).
- O `CachedMediaReader` mantém partes na memória (LRU, 1 GiB) e lê 32 partes à frente em lotes de 4.
- As partes sobrevivem a uma ligação quebrada: a sessão que volta fica com a cache do mesmo filme (`ChunkCacheKeeper`,
  a mesma chave, tamanho e tamanho de parte) e continua a partir dela em vez de descarregar o filme de novo. A cache é
  libertada quando o dispositivo sai da sessão ou entra noutra.
- O `MediaReadStream` é entregue à libmpv através de `mpv_stream_cb_add_ro`; uma leitura é cancelada através de
  `cancel_fn`.
- Um participante com o mesmo ficheiro (o identificador rápido coincide) reprodu-lo a partir do disco.
- **Indicador de carregamento.** O leitor indica que intervalos já estão na cache (`demuxer-cache-state` do mpv), e a
  linha de tempo mostra-os com um preenchimento claro: vê-se onde um salto não precisa de espera. Para o anfitrião e para
  um participante com a sua própria cópia do ficheiro, toda a linha de tempo está marcada.
- **Partilha entre espectadores** (`Media.Streaming.Sharing`): os participantes anunciam uns aos outros que partes têm (a
  cache na memória ou uma cópia local inteira) e passam-nas por um canal de dados WebRTC. O `SwarmChunkSource` obtém uma
  parte de um participante, verifica o seu SHA-256 com o hash que o anfitrião dá sem os dados (a operação GetHash) e, em
  caso de erro, transfere a parte do anfitrião. Assim, o anfitrião entrega cada parte uma vez, não a cada espectador.
- **O ficheiro dá passagem às câmaras e às vozes.** Uma transferência que só reage a perdas enche primeiro a fila do
  router, e os pacotes de voz que chegam depois do buffer de jitter (300 ms) são descartados: o filme continua enquanto
  os participantes não se veem nem se ouvem. Por isso cada parte que um participante pede (ao anfitrião ou a outro
  participante) e cada parte que envia a outro participante espera pelo `TransferPacer`; a sua velocidade é definida
  pelo `TransferRateController` a partir dos tempos de ida e volta das sondas do relógio (a cada 0,5 s), mantendo a fila
  da linha abaixo de 80 ms. O participante indica a velocidade no seu estado, e o anfitrião escreve-lhe as partes em
  pedaços de 16 KiB a essa velocidade, para que saiam do computador de forma regular e não em rajadas de 256 KiB.
- **A última palavra é das câmaras.** A ligação delas pode seguir outro caminho que o ficheiro (pelo relé do anfitrião,
  numa ligação TCP própria) e esperar numa fila que as sondas do relógio não veem. Por isso o `MediaPathMonitor` avalia
  cada medição dela (a cada 2 s): 5 % de perdas, um tempo de ida e volta 150 ms acima do habitual ou de 1,5 s de todo
  significam que ela sofre. Então o ficheiro fica limitado a metade da velocidade a que realmente seguia
  (`TransferCap`); o limite cresce um décimo a cada medição boa e desaparece quando deixa de travar o ficheiro. Ambos os
  lados o fazem: o participante para o que descarrega e partilha, o anfitrião para o que envia a esse participante. O
  tempo habitual é esquecido quando a ligação volta a estabelecer-se, porque a nova pode seguir outro caminho.
- **O filme vem primeiro.** Numa rota longa (outro continente, uma rede móvel) os tempos de ida e volta e as câmaras
  parecem maus o tempo todo, faça o ficheiro o que fizer, e os limites acima desciam à sua velocidade mínima
  (1 Mbit/s), muito abaixo da taxa de bits de um filme: um segundo de filme levava vários segundos a chegar. Por isso
  ambos os lados mantêm um piso (`PlaybackFloor`): o filme nunca é travado abaixo de 1,5 vezes a sua taxa de bits média
  (o tamanho a dividir pela duração), e um participante cujo leitor tem menos de 10 s à frente, espera por dados ou
  ainda não abriu o filme recebe as partes sem limite nenhum. As câmaras ficam com o que o filme deixa.

## Segurança

- **Dispositivo:** ECDSA P-256 e um certificado autoassinado; `PeerId` = SHA-256 do SubjectPublicKeyInfo. A chave fica
  em `identity/device.key` sob DPAPI (Windows) ou com modo 600 (Linux/macOS, até à passagem para libsecret/Keychain).
- **Convite:** `golether://join/v1/<base64url JSON>` com a impressão digital do anfitrião, endereços, um token de 128 bits
  e uma hora de expiração; o anfitrião só guarda o hash do token. O token e a hora de expiração vêm primeiro no JSON:
  todo o resto é igual em cada convite de uma sessão, por isso um convite novo distingue-se desde os primeiros
  caracteres.
  - *Duas formas.* A **chave** (`golether://…`) é colada na aplicação, a **ligação**
    (`https://golether.github.io/join/#…`) é clicável em qualquer serviço de mensagens; o conteúdo é o mesmo. A
    janela do convite emite-as como dois convites com tokens próprios: a ligação vive 15 minutos, a chave 15 minutos ou
    uma hora. O `InviteRegistry` não emite nada que dure mais de uma hora.
  - *Um para todo o grupo.* Todos os que o anfitrião chamou entram com um convite até ele expirar ou ter trazido 16
    pedidos (`InviteRegistry.MaxUses`, o limite para uma ligação divulgada). Não é o convite que deixa entrar as
    pessoas, mas o anfitrião, que aprova cada uma.
  - *A validade só é verificada à entrada* (pelo participante antes de se ligar, pelo anfitrião em
    `InviteRegistry.TryUse`): um participante admitido fica na sessão e volta depois de uma quebra com o bilhete, não com
    o convite.
  - *Removido e recusado.* O anfitrião lembra-se do dispositivo juntamente com o número do último convite emitido até
    esse momento (`HostSession._turnedAway`). Esses convites já não deixam entrar esse dispositivo, embora continuem a
    funcionar para os outros; um convite criado depois, sim. Não é um bloqueio, e um anfitrião que simplesmente não
    respondeu a tempo não recusou ninguém. O dispositivo recebe o motivo de imediato, sem perguntar ao anfitrião. A um
    participante admitido que o anfitrião removeu, ou cuja sessão o anfitrião terminou, é mostrado o motivo numa mensagem
    própria (`ISessionService.ClosedByHost`): a lista de eventos desaparece juntamente com a sessão.
- **Ligação:** o participante fixa a chave do anfitrião durante o handshake TLS. O anfitrião aceita qualquer certificado,
  calcula o `PeerId`, verifica o token (os contactos de confiança não precisam dele) e pergunta ao utilizador.
- **Código de verificação:** três palavras e um número a partir de ambos os `PeerId`, do contexto e de um número
  aleatório de cada lado; os lados comparam-no de viva voz. O participante compromete-se com o seu número antes de o
  anfitrião dizer o seu e revela-o depois (`SasCommitment`), por isso um intermediário não pode procurar chaves que deem
  aos dois lados o mesmo código: tem uma tentativa por ligação. Um lado da versão 1 do protocolo, que não tem números, é
  recusado. As palavras aparecem no idioma de cada lado (ver “Idiomas da interface”).
- **O ficheiro** só é entregue a participantes admitidos; quando um participante sai, é removido ou volta a ligar-se, os
  seus fluxos de dados são fechados.
- **As câmaras e a voz** são cifradas com DTLS-SRTP. O `webrtcbin` não verifica o certificado do outro lado com a
  impressão digital do SDP, por isso o `WebRtcPeer` fá-lo ele próprio: o SDP só chega pelo canal protegido da sessão,
  nenhuma imagem nem som é enviado (`valve`) ou aceite até o certificado coincidir, e se não coincidir a ligação é
  cortada. Não se usam servidores STUN/TURN alheios; quando o convite indica um servidor de encontro, a sua porta UDP
  serve de servidor STUN da sessão (`IConferenceMedia.SetStunServer`), e as câmaras também atravessam o NAT diretamente.
- **Uma câmara ou um microfone desligado** é libertado: o dispositivo é parado, não apenas silenciado.
- **Os dados recebidos** (JSON, pacotes, configurações, nomes de ficheiros) são validados e limitados em tamanho.

## Túneis AmneziaWG

- O anfitrião mantém uma interface `golether0` com a sub-rede `10.64–127.x.0/24`; cada participante é um par `/32`.
- Uma oferta: a chave pública AWG, endereços, o endereço atribuído, os parâmetros comuns `S1/S2/H1–H4`, uma chave P-256
  efémera, uma hora de expiração, o certificado do dispositivo, uma assinatura. Uma resposta: o mesmo do lado do
  participante.
- PSK = SHA-256(ECDH(chaves P-256 efémeras)); nunca viaja pela rede.
- As chaves privadas não saem do dispositivo; os segredos na base de dados são protegidos pelo `ISecretProtector`.
- Um túnel é ligado com `amneziawg.exe /installtunnelservice` (Windows) ou `awg-quick up` (Linux/macOS). A configuração
  é exportada num formato compatível com o AmneziaVPN.
- **Motor próprio.** No Windows, a aplicação tem o seu próprio AmneziaWG: não faz parte do pacote da aplicação, mas é
  transferido a pedido como o componente `Tunnel` (o botão “Instalar” da janela dos túneis). É o pacote oficial
  `amneziawg-<arch>-3.1.0.msi`, fixado por SHA-256 e tamanho, do qual o `msiexec /a` extrai `amneziawg.exe`, `awg.exe` e
  `wintun.dll` para `data/components/tunnel/<version>/amneziawg`. Nada é instalado no sistema e a descompactação não
  precisa de direitos de administrador. O `ComponentLocator` deliberadamente **não** procura um AmneziaWG instalado pelo
  utilizador: o Golether só chama a sua própria cópia, para que o cliente do sistema e os seus túneis não sejam tocados.
  Sem o componente, `AwgCliOptions.WindowsExecutable` recorre ao caminho em Program Files. O assistente elevado
  `--tunnel-helper` calcula o mesmo caminho, por isso ambos os lados chamam o mesmo programa. O caminho é procurado
  **antes de cada chamada** (`AwgCliOptions.FindCarriedExecutable`), não uma vez no arranque: o componente pode ser
  instalado sem reiniciar a aplicação. É instalado a partir da janela dos túneis, que mostra o cartão do componente; sem
  o motor, `UpAsync` e `DownAsync` dão de imediato um erro claro em vez de um arranque de processo falhado.
- **Com direitos de administrador só correm cópias protegidas.** O serviço do túnel corre como SYSTEM, arranca o motor e
  lê a configuração em cada arranque, enquanto qualquer programa do utilizador pode escrever na pasta de dados. Por isso
  o assistente (ou a própria aplicação quando corre como administrador) nunca arranca o motor a partir daí:
  `ProtectedTunnelFiles` copia-o para `Program Files\Golether Tunnel\engine`, que só os administradores podem alterar,
  e confere cada ficheiro copiado com o SHA-256 do pacote oficial da versão 3.1.0 incorporado na aplicação
  (`AmneziaWgBundle.FileHashes`). A configuração é lida, escrita de novo só com as chaves que o Golether conhece (sem
  comandos a executar ao levantar o túnel) e guardada ao lado em `configurations`, legível só pelos administradores e
  pelo sistema, porque contém uma chave privada. Um ficheiro diferente para a alteração com uma mensagem de que o motor
  foi substituído. Um AmneziaWG instalado por um administrador em Program Files é arrancado tal como está. Quando o
  último túnel é desligado, a pasta é removida: nada do Golether fica em Program Files.
- **A mesma regra no Linux e no macOS.** O `awg-quick` executa como root os comandos de uma configuração (`PostUp` e
  semelhantes), por isso nunca recebe o ficheiro da pasta de dados. O `pkexec` ou o `osascript` arranca um script curto
  e fixo (`QuickScript`) que copia a configuração para `/etc/amnezia/amneziawg`, onde só o root escreve, confere a
  cópia linha a linha com as chaves que o Golether escreve e arranca o `awg-quick` com a cópia; uma linha a mais e nada
  corre. O que é conferido é o que corre. "Up" desliga primeiro um túnel com o mesmo nome, com um só pedido de
  palavra-passe.
- O intervalo de endereços dos túneis `10.64–127.x.0/24` foi escolhido para não se sobrepor a redes domésticas típicas
  (`192.168.x`, `10.0.0.x`) nem a túneis que o utilizador ligou por si.
- **Endereço público e travessia de NAT** (`NatTraversal`). Antes de criar uma oferta e antes de aceitar uma resposta, um
  lado abre um socket UDP na porta do futuro túnel e pergunta a servidores STUN públicos como essa porta é vista de fora.
  O endereço só entra no pacote quando dois servidores indicaram **a mesma** porta: portas diferentes significam um NAT
  simétrico, e esse endereço não serve. Depois, cada lado envia alguns pacotes para os endereços do outro a partir da
  mesma porta: o primeiro pacote é rejeitado pelo router do outro, mas abre um buraco no próprio, e o handshake passa. O
  socket é fechado mesmo antes de o túnel arrancar: o mapeamento do router dura bastante mais.
- A lista de servidores STUN é dada no construtor do `TunnelWorkflow`; uma lista vazia desliga todos os pedidos para o
  exterior (os testes funcionam assim, e pode ser feito por privacidade).
- **Um túnel vive tanto quanto a aplicação.** Os nomes das interfaces ligadas são escritos em `data/tunnels/raised.txt`;
  ao sair, `AppServices.DisposeAsync` desliga-as (durante no máximo dois minutos; recusar o pedido de administrador não
  retém a saída). O ficheiro sobrevive a uma falha, por isso um túnel esquecido é removido no arranque seguinte, e a
  janela dos túneis tem o botão “Desligar o túnel” para não ter de esperar pela saída. Os túneis que não foram ligados
  pelo Golether não são tocados: o ficheiro só lista os seus.
- A porta da interface é escolhida entre 40000–60000 **verificando que está livre**: o intervalo sobrepõe-se às portas
  que o Windows atribui a qualquer programa, e uma porta ocupada significaria tanto um túnel falhado como não conseguir
  saber o endereço público.

## Idiomas da interface

Tudo o que o utilizador lê (ecrãs, diálogos, mensagens de erro, eventos da sessão, o relatório de diagnóstico) vem dos
pacotes de idioma `Sources/Core/Golether.Localization/Languages/<code>.json`: um objeto plano “chave → texto” em que
`Language.Code` e `Language.Name` nomeiam o idioma (`en` é “English”, `de` é “Deutsch”, `ru` é “Русский”). A aplicação
inclui inglês, alemão, espanhol, francês, português e russo. Os pacotes estão incorporados no assembly; o
`LanguageCatalog` encontra-os sozinho. O inglês é o idioma predefinido e a origem dos textos que faltem a outro idioma.

Como está construído:

- `ILanguagePack` é uma estratégia: os textos de um idioma. O `Localizer` procura uma chave no pacote do idioma atual,
  depois no inglês e depois devolve a própria chave (a falha vê-se, o ecrã não se parte). Nunca pergunta que idioma está
  ativo.
- `Texts` (`Texts.Get(key)`, `Texts.Format(key, values)`) é o acesso para o código sem modelo de vista: exceções, eventos
  da sessão, dicas. `Texts.Scope(...)` dá a um fluxo de trabalho o seu próprio idioma (os testes precisam disso).
- XAML: `Text="{loc:Loc Main.Title}"`, com um valor: `{loc:Loc Key=Main.Device, Arg={Binding Fingerprint}}`. A ligação
  passa pelo `LocalizationSource`, por isso todos os textos mudam de imediato com o idioma, sem reiniciar. Os textos que
  os próprios modelos de vista compõem são relidos em `MainWindowViewModel.RefreshTexts`.
- As chaves que dependem de uma enumeração são construídas a partir dos seus valores: `Session.Reject.<RejectReason>`,
  `Session.Playback.<PlaybackCause>`, `Component.Source.<ComponentSource>`, `Component.Stage.<InstallStage>`,
  `Log.Level.<LogLevel>`. Os testes garantem que cada valor tem um texto em cada idioma.

A escolha do idioma (`LanguageService`, a definição `ui.language` na tabela `Settings`):

1. Primeiro arranque: a base de dados não tem idioma, por isso é usado o idioma do sistema operativo
   (`CultureInfo.CurrentUICulture`) quando há um pacote para ele, seja qual for a região (`de-CH` recebe alemão, `pt-BR`
   português), e caso contrário o inglês. O resultado é guardado e aparece de imediato na lista de idiomas.
2. Arranques seguintes: o idioma é lido da base de dados; o sistema já não é consultado.
3. O utilizador escolhe o idioma na janela das definições (a bandeira `Assets/Flags/<code>.png` e o nome do idioma nesse
   idioma); a escolha é aplicada com o botão “Aplicar”, de imediato para todos os textos, e guardada.

O monitor do servidor usa os mesmos pacotes (as chaves `Monitor.*`) e as mesmas bandeiras; guarda a sua escolha em
`config/monitor.json` da pasta do servidor.

As palavras do código de verificação são traduzidas: o `VerificationCode` guarda três números de palavra (0–63) e um
número, e cada pacote nomeia as mesmas 64 coisas pela mesma ordem (`Verification.Word.00` … `Verification.Word.63`).
Por isso, o código é o mesmo dos dois lados, sejam quais forem os seus idiomas, e duas pessoas com idiomas de interface
diferentes veem traduções das palavras uma da outra.

O que não depende do idioma da interface:

- pela rede viajam motivos, não textos: `rejected` leva um `RejectReason`, `bye` não leva texto; o leitor formula o
  motivo no seu próprio idioma (o anfitrião e um participante podem usar idiomas diferentes);
- o assistente de túneis e firewall (um processo à parte com direitos de administrador) não conhece nenhum idioma:
  indica factos (programa, código de saída, saída), e a aplicação transforma-os em palavras
  (`TunnelHelper.DescribeFailure`);
- as mensagens do sistema operativo e do .NET (`Win32Exception`, `HttpRequestException`) e a saída de programas externos
  são mostradas tal como estão; as mensagens do registo para programadores (`ILogger`) continuam em inglês, só a
  etiqueta do nível numa linha do registo é traduzida.

## Página do projeto, entrada por ligação e instância única

A página `Sources/Apps/Golether.Pages` (GitHub Pages, os endereços estão em `ProjectSite`) é uma comodidade, não uma
dependência: uma chave funciona sem ela, o servidor de encontro pode ser escrito à mão, a origem das atualizações pode ser
substituída.

- **Ligação de convite.** `join/` lê o convite depois do `#` (o navegador não envia essa parte ao servidor), mostra o nome
  da sessão e o do anfitrião e vai para `golether://join/v1/…`. A página não carrega nada de outros servidores e não
  envia nada para lado nenhum (`Content-Security-Policy`), e retira de imediato o convite da barra de endereço. Uma
  segunda ligação aberta no mesmo separador faz a página recarregar, por isso nunca entrega o convite anterior.
- **O esquema `golether://`** é registado na instalação: o Windows usa `Software\Classes\golether` (Inno Setup, `HKA`),
  o macOS `CFBundleURLTypes` em `Info.plist`, o Linux `MimeType=x-scheme-handler/golether` no ficheiro `.desktop`.
- **Instância única** (`SingleInstance`): um mutex com nome por utilizador e pasta de dados decide quem é o primeiro; um
  segundo arranque entrega os seus argumentos ao primeiro por um pipe com nome aberto apenas ao utilizador atual, e
  termina. A mensagem é limitada em tamanho e interpretada como uma lista curta de cadeias. No macOS, uma ligação chega
  como evento (`IActivatableLifetime`).
- **Entrar nunca é silencioso.** Qualquer página pode abrir `golether://`, por isso
  `MainWindowViewModel.OfferInviteAsync` primeiro interpreta o convite e depois pergunta: “entrar na sessão?” ou, quando
  há uma sessão em curso, “mudar para outra sessão?”. Os nomes na pergunta vêm do convite, ou seja, foram escritos pelo
  seu autor; quem é de facto o anfitrião é confirmado pela chave fixada e pelo código de verificação.
- **Endereço do servidor de encontro** (`RendezvousMode`): “Automaticamente” significa que o `RendezvousDirectory` lê o
  `config.json` da página (até 5 segundos, até 4 KiB), caso contrário usa a última resposta boa da definição
  `network.rendezvousDirectory`, e caso contrário a sessão decorre sem servidor e o anfitrião vê um evento sobre isso;
  “Diretamente” significa sem servidor; “O meu próprio servidor” significa o endereço da definição
  `network.rendezvousServer`. O endereço no ficheiro está selado com `EndpointSeal` (AES-256-GCM, a chave está
  incorporada na aplicação): é uma máscara contra scanners, não um segredo, pois a chave está no código aberto e o
  endereço faz parte de cada convite. Um ficheiro falsificado poderia mostrar a um servidor alheio quem se encontra com
  quem e estragar o encontro, mas não poderia ler uma sessão nem fazer-se passar pelo anfitrião: o participante fixa a
  chave do anfitrião a partir do convite. O texto para o ficheiro é feito pelo utilitário do proprietário
  `Golether.AdminSettings` (um repositório à parte) com a sua própria cópia do algoritmo; o `EndpointSealTests` guarda
  uma amostra da sua saída.

## Atualizações e relatórios

- O `UpdateService` lê o manifesto da página do projeto (`updates.json`) ou do endereço nas definições (`updates.url`,
  apenas `https://` ou um endereço local) e compara a versão. A aplicação avisa de uma versão nova com uma barra cujo
  botão abre a página de transferência (o campo `page` da versão, caso contrário `url`); a caixa “Ignorar esta versão”
  guarda a versão em `updates.ignoredVersion`, e a verificação é desligada com a definição `updates.check`. Nada é
  transferido nem instalado sozinho. A transferência com verificação SHA-256 (`DownloadAsync`) continua no serviço, mas
  a interface não a chama; sem um hash no manifesto, recusa.
- O `FileLogProvider` escreve o registo em `data/logs/golether-<date>.log` (7 dias, até 8 MiB por dia), retirando cadeias
  hexadecimais longas, chaves e palavras-passe do relé.
- Uma exceção não tratada em que a aplicação parou, e as falhas de tarefas em segundo plano por que ninguém esperava,
  também chegam ao registo (`App.LogCrashes`): depois de uma falha, há algo para anexar a um relatório.
- O `DiagnosticReport` constrói a partir disso o relatório: versão, sistema, componentes, o estado da sessão (sem o nome
  do ficheiro) e o fim do registo.
- O instalador (`Scripts/App/golether.iss`, Inno Setup) pergunta para quem instalar: “só para mim” (predefinição) instala
  em `%LOCALAPPDATA%\Programs\Golether` sem direitos de administrador, com os dados em `data` dentro da instalação; “para
  todos” instala em `C:\Program Files\Golether`, coloca `golether.shared` junto a `golether.install`, e os dados de cada
  utilizador ficam em `%LOCALAPPDATA%\Golether`. A escolha é uma página do assistente: o Inno Setup não consegue mudar os
  seus direitos a meio, por isso “para todos” volta a iniciar a instalação com direitos de administrador (`/ALLUSERS`). O
  assistente fala inglês, alemão, espanhol, francês, português e russo: está pré-selecionado o idioma do Windows, e o
  inglês quando o assistente não o fala. As imagens com o logótipo são desenhadas por
  `Scripts/Assets/generate-installer-art.ps1`. Os dados pessoais nunca são substituídos e só são removidos com um
  consentimento à parte. O instalador do servidor de encontro (`Scripts/Server/golether-server.iss`) é feito da mesma
  forma, mas instala sempre para todos os utilizadores.

## Dados

A aplicação é autónoma: o `AppDataPaths` procura a marca `golether.install` na pasta do programa e em até três pastas
acima (os pacotes colocam-na na raiz de `Golether/`, junto a `app/` ou `Golether.app`) e guarda tudo em `data` ao lado;
sem a marca (uma compilação a partir de `bin`), em `data` junto ao executável. O perfil do utilizador não é usado,
exceto numa instalação “para todos os utilizadores” (a marca `golether.shared`), onde um utilizador comum não pode
escrever; os dados de compilações antigas em `%LOCALAPPDATA%\Golether` são movidos uma vez. `GOLETHER_DATA_DIR`
substitui o caminho para desenvolvimento e testes.

| Tabela | Conteúdo |
|---|---|
| `Contacts` | dispositivos conhecidos: nome, indicação de confiança, último endereço, hora |
| `HostTunnelInterfaces` | chaves protegidas e parâmetros da interface do anfitrião |
| `Tunnels` | ofertas e túneis: papel, estado, endereço, par, segredos protegidos |
| `Settings` | definições (nome do utilizador, idioma da interface `ui.language`, volume, dispositivos) |

O esquema é criado pelas migrações no arranque da aplicação ou através do `Golether.Dbs.SQLite.DbMigrator`.

## Golether num navegador (protótipo)

`Sources/Apps/Golether.Browser` executa as mesmas `HostSession` e `ParticipantSession` num navegador: .NET compilado
para WebAssembly, com as peças do navegador por baixo. Nada é instalado e não há conta: abre-se a página, escolhe-se
um ficheiro e envia-se a ligação.

- **Transporte.** Um navegador não consegue abrir uma ligação TCP nem escutar numa porta, por isso cada fluxo de uma
  sessão (Control, MediaData) é um canal de dados de uma ligação WebRTC (SCTP sobre DTLS). `DataChannelStream`
  transforma as mensagens de um canal no fluxo que as sessões leem; `WebRtcListener` e `WebRtcConnector` ocupam o
  lugar do listener e do conector de TLS. Os fluxos de relay não são usados: um navegador tem um ICE próprio.
- **Encontro.** Os lados passam um ao outro as descrições da ligação (SDP e candidatos ICE) pelo WebSocket do servidor
  de encontros ([RendezvousServer.md](RendezvousServer.md)); o STUN vem do mesmo servidor. O filme, o controlo e a
  conversa seguem diretamente entre os navegadores.
- **Quem está do outro lado.** A chave do dispositivo é ECDSA P-256 do WebCrypto, não exportável e guardada no
  IndexedDB do site; o `PeerId` é calculado como no computador. Depois do aperto de mão DTLS, cada lado assina as
  impressões digitais dos dois certificados DTLS e a sala ([Protocol.md](Protocol.md)): o convidado compara a chave com
  o convite, o anfitrião fica a saber o `PeerId` do convidado. Um servidor que trocasse as descrições traria outro
  certificado DTLS, e a assinatura não bateria certo. Depois tudo é como na aplicação: o código de verificação com
  compromisso, a admissão pelo anfitrião, os limites de um convite.
- **O ficheiro e o leitor.** O ficheiro do anfitrião é lido no lugar (`Blob.slice`) através de `OpenedFiles`, como no
  telemóvel, e servido nos mesmos pedaços de 256 KiB com SHA-256. O elemento `<video>` de um convidado pede `stream/<n>`
  ao service worker da página; o worker tira os bytes da cache da sessão: o equivalente do protocolo `golether://` do
  libmpv. O elemento do filme é o `<avbridge-video>` do avbridge (`Vendor/README.md` do projeto): o próprio navegador
  reproduz MP4 e WebM, o MKV é reembalado para ele, e o AVI e o som que os navegadores não descodificam (AC-3, DTS) são
  descodificados pelo libav.js em WebAssembly. Cada página escolhe a sua faixa de som, como nas aplicações; um ficheiro
  cujo vídeo não pode ser descodificado é recusado com uma mensagem que remete para a aplicação.
- **Ecrãs.** A página é desenhada pelo Avalonia (`Avalonia.Browser`) como a janela principal do ambiente de trabalho: o
  seu tema, os seus painéis e a sua linha temporal são os ficheiros de `Golether.UI`, compilados mais uma vez, e a
  conversa, os traços, as faixas, o volume, os mosaicos e os idiomas com as suas bandeiras são os modelos de vista de
  `Golether.Client`. O elemento do filme fica debaixo da tela do Avalonia, que se mantém transparente onde nenhum
  controlo pinta: os botões, os traços e as reações são desenhados sobre o filme, e um clique no filme reprodu-lo ou
  pausa-o. As imagens das câmaras são copiadas para os mosaicos cerca de doze vezes por segundo, como o ambiente de
  trabalho desenha as suas imagens.
- **Câmaras, voz e partilha.** `Golether.Media.Conference.Browser` é o `IConferenceMedia` de um navegador: as
  decisões (quem oferece, que sinais são aceites, quando uma ligação falhada é refeita, o fluxo económico, quem fala)
  são tomadas em .NET pelas regras das aplicações (`SignalRules`, `ConnectionRules`, `VideoQualityPolicy`,
  `VoiceActivityDetector`) e testadas sem navegador; o `conference.js` só guarda as `RTCPeerConnection`, as pistas
  e os canais de dados. Cada dois participantes têm uma ligação própria, como no computador, com VP8 e Opus à frente e
  o canal `golether`, por isso os espectadores trocam partes do filme como nas aplicações. O navegador verifica o
  certificado DTLS contra a impressão digital da descrição, que só chega pela sessão autenticada. Um navegador ainda
  não consegue usar o relé do anfitrião: um par sem caminho direto não vê as câmaras, e as suas partes vêm do
  anfitrião. A câmara e o microfone são pedidos no clique em "Criar" ou "Entrar", como um telemóvel exige; a página de
  uma sessão mantém o ecrã ligado.
- **Convite.** O anfitrião não tem endereço, por isso o convite leva só a sala (`endpoints` está vazio). A ligação é o
  endereço da página com o convite depois de `#`; a página retira-o logo da barra de endereço.
- **Encontros mistos.** As aplicações falam o mesmo transporte: `Golether.Transports.WebRtc` mantém a sala de um
  anfitrião de aplicação na sinalização (`WebRtcSessionHost`) e encontra um anfitrião como convidado
  (`WebRtcSessionConnector`); `GStreamerDataLink` faz a ligação com um `webrtcbin` só de canais de dados e não abre
  nenhum canal antes de o certificado DTLS do outro lado coincidir com a impressão digital da sua descrição. Assim um
  anfitrião no computador ou no telemóvel aceita convidados de um navegador, uma aplicação entra num anfitrião de
  navegador e duas aplicações que nenhum outro caminho ligou tentam este por último. O endereço da sinalização vem do
  `config.json` da página do projeto (`signal`, um `anfitrião:porta` cifrado), só no modo "Automaticamente": com um servidor de encontro privado o
  convite não tem caminho para navegadores, e a página di-lo.
- **Limites do protótipo.** Desenhar, um avatar próprio e as legendas são funções da aplicação: a caneta fica na barra
  do leitor, bloqueada, com a indicação "Use a aplicação para esta função", as faixas dizem que as legendas não estão
  disponíveis, e não há avatar próprio (os avatares dos outros são mostrados). Sem pastas mostradas nem "continuar onde
  parou"; um separador tem uma sessão, e o separador do anfitrião tem de ficar aberto. A página tem cerca de 6,5 MB
  comprimidos (.NET, Avalonia com Skia, as sessões; o JSON é gerado na compilação, por isso a compilação é aparada); o
  avbridge chega com o primeiro filme, e o libav.js só com um ficheiro que precise dele. O código da página vem do site
  em cada visita, por isso o próprio site faz parte da confiança.

Compilar a página precisa da carga de trabalho `wasm-tools` do .NET (`dotnet workload install wasm-tools`): o Avalonia
liga o Skia ao WebAssembly do .NET.

Um ensaio num computador: o servidor com a sinalização ligada, a página publicada em `http://localhost:47950` (os
endereços dos servidores estão à vista em `wwwroot/config.json`; a página publicada leva o `config.json` da página do
projeto e abre a sua cifra com WebCrypto):

```bash
dotnet run --project Sources/Apps/Golether.Web.Server -- --Signal:Enabled=true
dotnet publish Sources/Apps/Golether.Browser -c Release -o artifacts/browser
# artifacts/browser/wwwroot → http://localhost:47950 (any static server)
```

## Etapas

| Etapa | Estado |
|---|---|
| Base: solução, núcleo, dados, segurança, transporte, sincronização, servir o ficheiro, leitor, interface, testes, pacotes | **feito** |
| Instalação automática de componentes com um clique (libmpv, GStreamer) | **feito** |
| Câmaras e voz: GStreamer `webrtcbin`, “todos com todos”, cancelamento de eco `webrtcdsp` | **feito** |
| Túneis sem executar o programa como administrador (assistente UAC, pkexec, osascript), escolha da câmara e do microfone, verificação do certificado DTLS | **feito** |
| Reencaminhamento automático da porta do anfitrião (NAT-PMP, UPnP IGD) | **feito** |
| Retransmissão das câmaras e da voz através do anfitrião (TURN próprio sobre TCP), o anfitrião desliga os dispositivos de um participante, volume e cliques no vídeo | **feito** |
| Partilha de partes entre espectadores por canais de dados WebRTC, verificadas com os hashes do anfitrião | **feito** |
| Faixas e legendas próprias para cada um, continuar onde se parou, esperar que todos estejam prontos antes do início | **feito** |
| Conversa e reações pelo canal da sessão, volume por participante, indicador de carregamento na linha de tempo | **feito** |
| Qualidade da câmara adaptável segundo as estatísticas da ligação, religação automática, relatório de diagnóstico | **feito** |
| Instalador do Windows (Inno Setup) e verificação de atualizações num endereço configurável | **feito** |
| Ecrã de arranque e a caneta: desenhar sobre o vídeo, visível para todos os participantes | **feito** |
| Regra da firewall do Windows para ligações de entrada (uma única confirmação de administrador) | **feito** |
| Motor AmneziaWG próprio como parte da aplicação (o componente `Tunnel`), sem tocar no cliente do sistema | **feito** |
| Endereço público através de STUN nos pacotes do túnel e travessia de NAT a partir da porta do túnel | **feito** |
| Um túnel vive enquanto a aplicação está em execução: registo dos ligados e remoção à saída | **feito** |
| Servidor de encontro: anfitrião e participante encontram-se sem portas abertas, TCP hole punching, STUN para câmaras | **feito** |
| Página do projeto, ligação de convite que abre a aplicação, instância única, procura automática do servidor de encontro | **feito** |
| Um convite para todo o grupo, remoção de um participante pelo anfitrião | **feito** |
| Seis idiomas (inglês, alemão, espanhol, francês, português, russo) na aplicação, no monitor, nos instaladores, na página e na documentação; palavras traduzidas do código de verificação | **feito** |
| Mostrar uma pasta: imagens e vídeos com subpastas, ver à parte, zoom, sem metadados | **feito** |
| API de renderização da libmpv para macOS e Wayland, QUIC para Windows 11/Linux | planeado |
| Armazenamento de segredos Keychain / libsecret, instaladores assinados | planeado |

## Limitações conhecidas da compilação atual

- As câmaras e a voz vão diretamente e, quando não há caminho direto, através do relé TURN do anfitrião sobre os fluxos
  da sessão (`Relay`). O som e o vídeo viajam então dentro de TCP: com perdas na linha, podem ocorrer atrasos. Entre dois
  participantes sem caminho direto, o tráfego passa pelo computador do anfitrião (cifrado com DTLS-SRTP). O caminho é
  escolhido no momento da ligação: se o UDP desaparecer a meio de um encontro, o par só passa para o relé depois de as
  câmaras voltarem a ligar-se.
- Os estados ICE de cada ligação são escritos no registo (`ICE to …: checking / connected / failed`): mostram se foi
  encontrado um caminho de rede para as câmaras.
- As câmaras e as vozes avisam das falhas em vez de se calarem: uma ligação cortada com um participante é marcada no seu
  quadro e no registo de eventos (tal como o seu regresso); uma saída de som parada é reiniciada até três vezes e depois
  avisada; uma câmara ou um microfone que nada dão durante 8 segundos contam como avariados (não num telemóvel, que
  perde a câmara fora do ecrã). A voz leva FEC na banda do Opus, por isso um pacote perdido isolado é recuperado a
  partir do seguinte.
- Do microfone é retirada não só a voz dos outros, mas também o filme: o cancelador de eco (`webrtcdsp`) recebe como
  referência tudo o que as colunas reproduzem. No Windows é a captura em loopback do dispositivo de saída predefinido
  (`wasapi2src loopback=true`), no Linux o monitor da saída predefinida do PulseAudio/PipeWire; o filme e as vozes tocam
  aí, por isso a referência contém ambos. No macOS a referência são só as vozes dos outros: o Core Audio não deixa uma
  aplicação gravar a saída sem um dispositivo virtual. Um telemóvel cancela o eco por si (o modo de voz do microfone).
  Se a captura da saída continuar a falhar (três vezes seguidas), as vozes voltam a ser a única referência.
- Uma voz é reproduzida ao ritmo a que chega, por isso depois de um bloqueio da rede os pacotes atrasados que chegam de
  uma vez ficariam à frente do misturador e a voz andaria atrás dos lábios até ao fim da sessão. Cada entrada do
  misturador guarda no máximo 100 ms e larga o som mais antigo para além disso.
- Desligar os dispositivos de um participante é executado pelo programa do participante; um cliente modificado pode
  ignorá-lo.
- Quem está a falar é determinado por cada participante a partir do nível de som (`VoiceActivityDetector`: −42 dBFS,
  60 ms para começar, 450 ms de manutenção): a própria voz a partir de um ramo separado da cadeia do microfone, a dos
  outros a partir do som recebido.
- No Windows, o mpv cria a sua janela desativada (`WS_DISABLED`), por isso os cliques no vídeo são apanhados pela janela
  contentora `VideoHost` (um procedimento de janela substituído); no Linux e no macOS, os cliques chegam através das
  ligações de entrada do mpv.
- A qualidade da câmara adapta-se a cada participante: com perdas ≥ 5 %, um tempo de ida e volta 250 ms acima do
  habitual (o menor dos últimos cinco minutos) ou ≥ 1,5 s de todo (duas sondas seguidas, estatísticas do `webrtcbin`)
  um participante recebe um fluxo económico de 320×180 a 10 imagens/s, e depois de cinco sondas boas (perdas ≤ 1 %,
  menos de 100 ms acima do tempo habitual) volta o habitual de 640×360. Um tempo de ida e volta longo por si só não é
  motivo: um participante noutro continente tem 300–500 ms numa linha vazia, e com um limite fixo de 0,5 s recebia o
  fluxo económico para sempre. O fluxo económico faz uma imagem-chave a cada 3 s: com a sua baixa taxa de bits, uma por
  segundo deixava as imagens intermédias em blocos grossos, e um recetor que perdeu uma parte pede uma de qualquer
  forma. O codificador económico só trabalha enquanto alguém precisar dele; a mudança acontece numa imagem-chave.
- Um pacote perdido de uma câmara é pedido de novo (NACK) e enviado de novo (RTX) dentro dos 300 ms do buffer de
  jitter. Se não chegar a tempo, o desempacotador não passa nada até uma imagem-chave e pede uma ao emissor
  (RTCP PLI); o pedido sobe até ao `appsrc` da ligação, e o `WebRtcPeer` entrega-o ao codificador do fluxo que esse
  participante recebe, no máximo uma vez a cada 0,5 s por fluxo. O mosaico mantém por um momento a última imagem
  inteira em vez de desenhar imagens novas por cima da perdida. A cadência do fluxo económico só descarta imagens: não
  preenche os minutos em que a sua válvula esteve fechada com cópias da última imagem de antes.
- No macOS, a libmpv abre uma janela própria (sem incorporação sem a API de renderização).
- Os elementos do Avalonia não podem ser desenhados por cima da área do vídeo (airspace), por isso as dicas aparecem em
  vez do vídeo, e as reações e os traços da caneta numa janela transparente separada que também deixa passar os cliques
  (exceto com a caneta ativa).
- Enquanto a aplicação prepara os seus dados e chaves, é mostrado o ecrã de arranque `SplashWindow`; a janela principal é
  criada já pronta, por isso já não se vê uma moldura vazia com uma área transparente.
- A firewall do Windows trata um adaptador novo (incluindo um de túnel) como rede pública e rejeita as ligações de
  entrada, por isso o `WindowsFirewall` lê as regras através do objeto COM `HNetCfg.FwPolicy2` (sem direitos) e, quando
  não há regra para esta cópia, propõe adicionar uma com uma breve execução de `Golether.exe --firewall-helper allow`
  através do UAC. Há uma só regra, ligada ao programa, não a uma porta.
- Os túneis só são alterados com direitos de administrador durante a operação: o Windows executa
  `Golether.exe --tunnel-helper` através do UAC, o Linux usa `pkexec`, o macOS `osascript … with administrator
  privileges`. Não há um serviço permanente, por isso cada alteração de um túnel precisa de uma confirmação.
- Uma pasta mostra JPEG, PNG, WebP, GIF e BMP tal como são, e HEIC, AVIF e TIFF através do componente de vídeo do
  anfitrião; os ficheiros RAW de câmaras não são mostrados. O zoom de uma imagem muda só um ecrã.
