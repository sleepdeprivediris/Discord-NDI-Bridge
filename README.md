# Discord NDI Bridge

A small Windows app that joins a Discord voice channel with a bot and publishes **each person as their own NDI audio source** (`Discord - <username>`).
In OBS (with [DistroAV](https://github.com/DistroAV/DistroAV)) you can then add one source per person and mix, filter or position everyone separately, which is handy for streams and podcasts.

- One NDI source per speaker, created the first time they talk
- Works with Discord's end-to-end encrypted voice (DAVE)
- Dark Windows GUI, plus `/ndi_start` and `/ndi_stop` slash commands
- Rejoins automatically if the bot gets disconnected

> **Consent:** everyone in the voice channel should know their voice is being captured and streamed. Discord's developer policies require it.

## Install (no coding needed)

1. Download `DiscordNdiBridge-Setup-x.y.z.exe` from the [Releases](https://github.com/sleepdeprivediris/Discord-NDI-Bridge/releases) page and run it. No admin rights needed, and .NET is included.
2. Install [NDI Tools](https://ndi.video/tools/) (free) if you do not have it yet. The installer reminds you if it is missing.
3. Set up a Discord bot (below), then start **Discord NDI Bridge** from the Start menu.

Windows SmartScreen may warn about an unknown publisher because the installer is not code-signed. Click **More info → Run anyway**.

## Requirements (to build from source)

- Windows 10/11 x64
- [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download) (or the SDK to build)
- [NDI Tools or the NDI Runtime](https://ndi.video/tools/) (provides `Processing.NDI.Lib.x64.dll`)
- [Microsoft Visual C++ Redistributable (x64)](https://learn.microsoft.com/cpp/windows/latest-supported-vc-redist)
- OBS with the [DistroAV](https://github.com/DistroAV/DistroAV) plugin to receive the sources

## Set up the Discord bot

1. Create an application in the [Discord Developer Portal](https://discord.com/developers/applications) and add a **Bot**.
2. Copy the bot token (Bot → Reset Token). Keep it secret.
3. OAuth2 → URL Generator: tick **bot** and **applications.commands**, then the permissions **View Channels**, **Connect** and **Speak**. Open the generated link and add the bot to your server.

## Build

To build the installer yourself: install [Inno Setup 6](https://jrsoftware.org/isdl.php), then run `powershell -ExecutionPolicy Bypass -File .\build-installer.ps1`. The setup file appears in `installer\`.

To build just the app:

```powershell
dotnet publish -c Release -r win-x64 --self-contained false -o publish
```

Keep the whole `publish` folder together: the native voice libraries (`libopus`, `libsodium`, `libdave`) are loaded from it.
If `Processing.NDI.Lib.x64.dll` is placed in the project folder, it is copied to the output; otherwise it is loaded from the NDI Runtime (`%NDILIB_REDIST_FOLDER%`).

Uses DisCatSharp `10.7.1-nightly-040` or newer. Older builds shipped a debug `libsodium.dll` for Windows that made the app hang on "Joining…" (see [DisCatSharp#945](https://github.com/Aiko-IT-Systems/DisCatSharp/issues/945)).

## Use

1. Run `DiscordNdiBridge.exe`, paste the bot token and press **Connect bot** (the token is stored encrypted for your Windows account in `%APPDATA%\DiscordNdiBridge`).
2. Pick the server and voice channel, press **Start**.
3. In OBS, add an **NDI Source** per person (`Discord - <username>`). A person appears once they have spoken.

Or use `/ndi_start` while you are in a voice channel, and `/ndi_stop` to leave.

Slash commands are registered globally and can take a while to appear the first time. To register them on one server instantly (for testing), set the environment variable `DISCORD_GUILD_ID` to that server's ID.

### Optional environment variables

| Variable | Meaning |
|---|---|
| `DISCORD_GUILD_ID` | Register slash commands on this server only |
| `PCM_RATE` / `PCM_CHANNELS` | Override the incoming audio format (default 48000 Hz, mono) |

## Built with

- [DisCatSharp](https://github.com/Aiko-IT-Systems/DisCatSharp) (MIT), including libopus, libsodium and libdave
- [NDI®](https://ndi.video), the NDI SDK by Vizrt

NDI® is a registered trademark of Vizrt NDI AB.
This project is not affiliated with Discord, Vizrt or the DisCatSharp team.

## License

MIT, see [LICENSE](LICENSE).
