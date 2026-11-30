<p align="center">
  <img src="Docs/images/banner.svg" alt="Golether: Let's go together" width="100%">
</p>

<p align="center">
  <b>Share the moment together: movies and photos, in perfect sync, face to face.</b><br>
  One person shows a film or a folder of photos. Everyone else sees the same frame at the same moment, with webcams and voice on the side.
</p>

<p align="center">
  <a href="https://github.com/Golether/Golether/actions/workflows/ci.yml"><img alt="CI" src="https://github.com/Golether/Golether/actions/workflows/ci.yml/badge.svg?branch=main"></a>
  <img alt="License: GPL-3.0-or-later" src="https://img.shields.io/badge/license-GPL--3.0--or--later-F0A860">
  <img alt=".NET 10" src="https://img.shields.io/badge/.NET-10-512BD4">
  <img alt="Platforms" src="https://img.shields.io/badge/platforms-Windows%20%7C%20Linux%20%7C%20macOS-4FB3A5">
</p>

<p align="center">
  <img src="Docs/images/screenshot.png" alt="The Golether window: a movie in the player, participants' webcams and the chat on the right" width="90%">
</p>

## Let's go together

**Golether** = **GO** + **LET** + **HER**, hiding in the phrase "**LET**'s **GO** toget**HER**". That is the whole idea:
press play once and everybody goes along.

It is a free, open-source, **cross-platform** desktop app (Windows 10+, Linux on X11/Wayland, macOS 14+).
The host shows a film in its original quality or a whole folder of photos, up to five people watch together, and
nobody has to upload, transcode or install a server.

## Who it is for

- **Friends and family:** a movie in the evening or photos from a trip, with those who live in another city.
- **Learning:** a tutor goes through a film with a student; each picks their own subtitles and audio track, and a key
  moment can be circled right on the frame.
- **Reviewing recordings:** a coach and the team watch a game; pause and seeking work for everyone at once, and a play
  can be drawn over the frame.
- **Working with photos:** a photographer shows a shoot to a client; browse it together or zoom into a detail on your
  own, while the place and the camera stay out of the copies.

An **Android** client for the participants is in development: it joins a session hosted on a computer. It is not
released yet.

## Features

- **Truly synchronous playback.** Play, pause and seek work for everyone, in both directions. The protocol is
  designed for pings above 1000 ms, and "start" waits until every participant has the first seconds buffered.
- **Photos and videos of a folder.** Show a whole folder, nested folders included: everyone sees a strip of small
  pictures and puts any photo or video on the screen, or looks at a photo alone and zooms in. HEIC works too, and the
  place, the camera and the comments are left out of the copies by default.
- **Drawing over the picture.** Turn on drawing and circle a detail on a film or a photo: everyone sees the line as
  you draw it, in your colour. It fades after two seconds and stays attached to the picture, not to the window.
- **Reactions.** Send an emoji that floats over the picture for everyone, with your name on it.
- **Your own audio track and subtitles.** Each participant picks their own: one watches the original, another the
  dub, a third reads subtitles. You can also plug in your own `.srt`/`.ass` file or a separate audio track.
- **Webcams and voice** in one window: a tile for each person, echo cancellation, per-person volume, and a chat.
- **Works behind grey IPs.** A tiny rendezvous server of your own (any machine with a public IP) introduces the
  host and the guests, and they punch a direct connection through their routers: no port forwarding on either side,
  and nothing of the session passes through the server. See the
  [administrator guide](Sources/Apps/Golether.Web.Server/ADMIN-GUIDE.md) (Windows, Linux, macOS; also in
  [Deutsch](Sources/Apps/Golether.Web.Server/ADMIN-GUIDE.de.md), [Español](Sources/Apps/Golether.Web.Server/ADMIN-GUIDE.es.md),
  [Français](Sources/Apps/Golether.Web.Server/ADMIN-GUIDE.fr.md), [Português](Sources/Apps/Golether.Web.Server/ADMIN-GUIDE.pt.md)
  and [Русский](Sources/Apps/Golether.Web.Server/ADMIN-GUIDE.ru.md)) and [how it works](Docs/En/RendezvousServer.md).
- **AmneziaWG tunnel, built in.** When the direct path is blocked, raise a tunnel between participants right from the
  app: no server of your own, no separate VPN client to set up.
- **Secure by default.** Device keys are pinned, the host admits every participant, and both sides compare a
  verification code aloud before anyone is let in. Invitations live for an hour at most, and a guest the host removed needs a new one.
- **One click to join.** An invitation is an ordinary link: the guest clicks it, the app opens and asks whether to
  join. The same invitation as a key to paste is always there as the fallback.
- **Instant start.** Open a video with "Open with → Golether", and a session is created for it. UPnP / NAT-PMP can
  open the port on your router automatically.
- **Resume where you stopped.**
- **Six languages**: English, Deutsch, Español, Français, Português and Русский. The language of the system is chosen
  on the first start (English when there is no such pack), and every text switches on the fly. A new language is one
  JSON file and a flag.

## Golether and the alternatives

Golether plays your own file. Services like Teleparty keep streaming subscriptions in step instead, so with Golether nobody needs a subscription or a copy of the film.

| Tool | Where the video comes from | What each viewer needs | People | Choose it when |
|---|---|---|---|---|
| **Golether** | A file or a folder on the host's computer, in its original quality | Golether and the invitation link | Up to 5 | You want to watch your own film, recording or photos with up to five people, with no subscriptions or uploading, and with webcams and voice in the same window |
| Teleparty | Netflix, Disney+, Hulu, Prime Video, YouTube and other streaming services | An account with the same service, plus the browser extension or the app | Up to 1000 | You watch subscription content with a large group |
| Plex Watch Together | The free Plex catalogue or your own library on Plex Media Server | A Plex account, access to the library and a supported app | Depends on the server and the connection | Your library already lives in Plex |
| Discord | A stream of your screen, whatever is on it | A Discord account | Depends on the server | You want to show something quickly with no preparation; the picture is compressed, and higher quality needs Nitro |
| Syncplay | Each viewer's own file in mpv, VLC or MPC-HC | Their own copy of the file, a player, Syncplay and a shared server | No fixed limit | Everyone already has the same file |

Where Golether falls short: every participant installs the app, a session holds up to five people, and it does not play films from streaming services.

## Questions and answers

### How can we watch a film together from different cities?

One person opens a video file in Golether and sends an invitation, an ordinary link. The others click it, the app opens and asks whether to join. From then on everyone sees the same frame at the same moment, and pause and seeking work for all. Webcams, voice and a chat are right there in the same window.

### Do we have to upload the film somewhere, or does everyone need a copy?

No. The file stays with the person who shows it: the others receive it piece by piece while watching, in the original quality and without re-encoding. Anyone who already has the same file plays it from their own disk. The viewers also pass pieces to each other, so the host sends each piece only once.

### How many people can watch at once?

Up to five, the host included.

### Do we need accounts, our own server or port forwarding?

No. Golether has no accounts, ads or telemetry. A small rendezvous server only introduces the participants to each other; then they connect directly, and nothing of the session passes through it. This works even behind a shared or grey IP address, with no port forwarding. The project's public server is used by default, and if its address is blocked where you live, you can run your own. When the direct path is blocked, an AmneziaWG tunnel can be raised right from the app.

### Can everyone watch with their own audio track and subtitles?

Yes. Each participant picks their own: one watches the original, another the dub, a third reads subtitles. You can also add your own `.srt` or `.ass` file or a separate audio track.

### What if someone has a slow connection?

Sync is built for pings above 1000 ms, and playback starts only when everyone has the first seconds loaded. The film gives way to webcams and voice so the conversation does not break up, and on a poor line a participant's camera switches to a lighter stream.

### What else can we do besides watching?

Draw over the picture (everyone sees the line in your colour), send reactions and show a whole folder of photos and videos. Copies of photos leave out the location, the camera and the comments by default. You can also pick up where you stopped last time.

### Is it private? Who can see our session?

The film, the voices, the webcams, the chat and the drawings go directly between the participants' computers, encrypted, and the project's servers never see them. The host lets each participant in after both of them compare a verification code aloud. An invitation lasts an hour at most, and the chat and the drawings are not saved anywhere.

### What do I need besides the app itself?

On Windows, nothing: the player and everything for webcams and voice are included. On Linux and macOS you need libmpv for video and GStreamer for webcams and voice, from your system's packages or Homebrew. If something is missing, the app shows the command that installs it.

### Which systems does it run on, and what does it cost?

Windows 10 and later, Linux (X11 and Wayland) and macOS 14 and later. An app for Android is coming soon. Golether is free and open source under GPL-3.0-or-later.

## Built with

| Area | Technology |
|---|---|
| Language and runtime | C# 14, .NET 10 |
| UI | Avalonia 12, MVVM ([CommunityToolkit.Mvvm](https://github.com/CommunityToolkit/dotnet)) |
| Video player | [libmpv](https://mpv.io/) (FFmpeg decoding), embedded through P/Invoke |
| Webcams and voice | GStreamer `webrtcbin` (VP8 / Opus, echo cancellation) |
| Networking | TLS transport, UPnP / NAT-PMP port mapping, [AmneziaWG](https://docs.amnezia.org/) tunnels |
| Security | Pinned device keys, TLS, X25519 keys for tunnels (NSec) |
| Storage | SQLite, EF Core, FluentMigrator |
| Tests | xUnit v3, NSubstitute |

## Installing and running

Packages are **self-contained**: the .NET runtime is inside, so there is nothing to install for .NET itself.
What else you need depends on the OS.

| | Windows 10+ | Linux (X11 / Wayland) | macOS 14+ |
|---|---|---|---|
| Package | `Golether-<version>-setup.exe` or `-win-x64.zip` | `.deb` (Ubuntu, Debian) or `.tar.gz` / `.zip` | `.tar.gz` / `.zip` with `Golether.app` |
| Video (libmpv) | included | install from your distribution: `libmpv2` or `mpv-libs` | `brew install mpv` |
| Webcams and voice (GStreamer) | included | `gstreamer1.0-plugins-{base,good,bad}` and `gstreamer1.0-nice` | `brew install gstreamer` |
| AmneziaWG tunnel | downloaded by the app on first use (about 4 MB, SHA-256 verified, no admin rights) | `amneziawg-tools` plus the `amneziawg` kernel module (or `amneziawg-go`) | `amneziawg-tools` |
| First start | SmartScreen warns until the build is signed | `.deb`: in the menu at once; an archive: `./install-desktop-entry.sh` adds a menu entry | not notarized: *Privacy & Security → Open Anyway*, or `xattr -dr com.apple.quarantine Golether.app` |

- If libmpv is missing the app still starts, in a sync-only mode without a picture. The "Components" card on the
  start screen shows what is missing and, on Linux and macOS, a ready-to-copy terminal command. On Windows the
  same card has an **Install** button that downloads the pinned, checksum-verified package into the app's own data folder.
- Raising a tunnel asks the OS for permission (UAC on Windows, a password on Linux and macOS). The app itself never
  runs as administrator.
- The app is **portable**: keys, the database, tunnel configs, downloaded components and logs live in a `data`
  folder inside the installation, and nothing is written to the user profile. Move or delete the `Golether` folder as a whole.

## Building from source

Requirements: the **.NET SDK 10.0.100+** (see `global.json`) and, for video, libmpv.

```bash
dotnet build Golether.slnx
dotnet test --solution Golether.slnx
dotnet run --project Sources/Apps/Golether.UI
```

On Windows, fetch the native components for a debug run (they are copied next to the app on build):

```powershell
dotnet run --project Sources/Tools/Golether.Tools.Components -- fetch --output Native/win-x64 --cache artifacts/cache/components
```

On Linux and macOS install libmpv and GStreamer with the packages from the table above. For details see
[Native/README.md](Native/README.md).

| Variable | Purpose |
|---|---|
| `GOLETHER_LIBMPV` | explicit path to libmpv, overrides the search |
| `GOLETHER_DATA_DIR` | data folder for development and tests |

In VS Code the launch profiles live in `.vscode/launch.json`: "Golether: host", "Golether: participant" and their
combination, so two instances can be tried on one machine. Each profile builds only its own project with its dependencies.

## Under the hood

- The host serves the file in chunks over its own `golether://` protocol straight into libmpv. Participants hold the
  chunks in memory, or play their own copy of the same file from disk.
- The connection is TLS with pinned device keys. The host approves everyone after a spoken verification code.
  Ports can be opened via UPnP / NAT-PMP, or the participants can go through an AmneziaWG tunnel.
- Only reasons and codes travel over the network, never user-facing text: each side words them in its own language.
- Domain logic does not depend on UI, hosting or infrastructure; time comes from `TimeProvider` / `IMonotonicClock`,
  so tests are deterministic. Schema changes are FluentMigrator migrations only.

```
Sources/
  Apps/          the application (Golether.UI), the client layer it shares with the Android client
                 (Golether.Client), the Android client (Golether.Mobile, Golether.Mobile.Android), the rendezvous
                 server (Golether.Web.Server), its monitor (Golether.Web.Server.UI) and their shared contracts,
                 the project page (Golether.Pages)
  Components/    native components: catalog, checksums, installer
  Core/          core, data and migrations, localization
  Database/      console database migrator
  Media/         player (libmpv), file serving, webcams and voice
  Security/      device keys, invitations, admission
  Session/       host and participant sessions
  Sync/          protocol and playback synchronization
  Transports/    TLS, relay, port mapping
  Tools/         the golether-components utility for package builds
  Tunnels/       AmneziaWG tunnels
Tests/           one test project per module
Docs/            documentation: En (the main set), De, Es, Fr, Pt, Ru (the same set translated), images
Scripts/         packaging: App (the application), Server (the server and its monitor), Android (native components,
                 the emulator), Assets (pictures), Shared (helpers); build-release.ps1 builds a whole release
```

## Documentation

The documentation is kept by language: [English](Docs/En) is the main set, and the same set is translated into
[Deutsch](Docs/De), [Español](Docs/Es), [Français](Docs/Fr), [Português](Docs/Pt) and [Русский](Docs/Ru) (see
[Docs/README.md](Docs/README.md)).

| Document | Audience |
|---|---|
| [User guide](Docs/En/UserGuide.md) | users: how to show a movie, invite people, raise a tunnel |
| [Privacy](Docs/En/Privacy.md) | users: what Golether stores, what it sends and where |
| [Architecture](Docs/En/Architecture.md) | design documentation: modules, synchronization, security, roadmap |
| [Protocol](Docs/En/Protocol.md) | network protocol and packet formats |
| [Rendezvous server](Docs/En/RendezvousServer.md) | how the rendezvous server works and how to build it |
| [Development](Docs/En/Development.md) | developers: build, tests, debugging, packaging |
| [Android emulator](Docs/En/AndroidEmulator.md) | developers: the tools and the virtual device for the Android client on Windows |
| [AGENTS.md](AGENTS.md) | code rules and code style for people and coding agents |

## Packaging

Output goes to `artifacts/publish/`. Windows (PowerShell):

```powershell
./Scripts/App/publish-win.ps1            # Golether-<version>-win-x64.zip, native components included
./Scripts/App/build-installer.ps1        # the same archive plus a Windows installer (needs Inno Setup 6+)
./Scripts/Android/publish-android.ps1    # Golether-<version>-android.apk for installing by hand (see Native/README.md)
```

Linux and macOS (bash). Build on the target OS, so that executable permissions survive in the archive:

```bash
./Scripts/App/publish-linux.sh [linux-x64|linux-arm64]   # .tar.gz (+ .zip if zip is installed, .deb if dpkg-deb is)
./Scripts/App/publish-macos.sh [osx-arm64|osx-x64]       # Golether.app with an ad-hoc signature
```

The `.sh` scripts are bash scripts, PowerShell cannot run them. On Windows, `./Scripts/App/publish-linux.ps1` builds the
Linux package inside WSL for you: it copies the sources into the WSL file system (a build under `/mnt/c` would lose
the executable permissions) and brings the archive back to `artifacts/publish`. A macOS package must be built on
macOS: the icon and the ad-hoc signature come from `sips`, `iconutil` and `codesign`, which exist only there, and
without the signature an arm64 build will not start on Apple Silicon.

A release is built on GitHub: publish a release whose new tag equals `<Version>` of `Directory.Build.props`
(Releases → Draft a new release → tag `0.3.2` on `main` → Publish), and the **Packages** workflow
(`.github/workflows/packages.yml`) builds every package (the application for Windows, Linux and macOS, the server for
Windows, Linux and macOS) with `SHA256SUMS-<version>.txt` and attaches them to that release about half an hour later. The
**CI** workflow (`.github/workflows/ci.yml`) builds and tests every push to `main` and every pull request on Windows
and Linux. On a developer's machine `./Scripts/build-release.ps1` builds the same packages but the macOS application
(see [Scripts/README.md](Scripts/README.md)).

## License

GPL-3.0-or-later: the text is in [LICENSE.txt](LICENSE.txt). All dependencies are GPL-compatible; the components,
their licenses and where to get their source are listed in [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt), which
every package carries next to the program.

The license covers the code, not the name and the logo. A modified version you distribute must carry its own name and
icon, so that nobody takes it for Golether.
