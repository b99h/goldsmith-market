# Goldsmith Market

Auction prices, price history and sales estimates for the **Goldsmith** addon in World of Warcraft Forever, with no Blizzard API key needed.

This repository has two parts:

- **Goldsmith Helper**: a small Windows tray app. It installs the Goldsmith addon and keeps its market data current.
- **The market feed**: a scheduled GitHub Actions job. It reads every Forever auction house from Blizzard's API and publishes one compact file per house.

## Install

**[Download Goldsmith Helper for Windows](https://github.com/b99h/goldsmith-market/raw/main/updates/GoldsmithHelperSetup.exe)**

1. Run the setup and choose where to install. It installs for your Windows account only and needs no admin rights.
2. In the settings window, confirm your World of Warcraft folder and pick your region and auction house.
3. Leave **Install the Goldsmith addon** ticked if you don't have Goldsmith yet.

The helper then runs in the system tray. The game reads new data at login or after `/reload`.

Requires Windows 10 or 11 (.NET Framework 4.7.2, which ships with Windows).

The setup isn't code signed, so Windows may show "Windows protected your PC". Choose **More info**, then **Run anyway**. To check the download first, see [Verifying a download](#verifying-a-download).

## How it works

```
Blizzard auction API
      │   every 30 minutes
      ▼
Feed builder (GitHub Actions)  ──►  "feed" release: index.json + one .tsv.gz per house
                                          │
                                          ▼
                    Goldsmith Helper (your PC) ──► AddOns/Goldsmith_Market/Data.lua ──► Goldsmith addon
```

Every half hour the helper:

- downloads your house's feed file and writes it to `Goldsmith_Market/Data.lua`, a data-only addon Goldsmith reads;
- shows optional desktop alerts when an item you track in Goldsmith is a deal or spikes in price;
- keeps a daily backup of Goldsmith's saved data (the last 14 days);
- updates itself and the bundled Goldsmith addon when a new signed release is published.

Blizzard refreshes auction data about once an hour, so about every other run brings new prices.

**Advanced:** instead of the shared feed, the helper can read your house directly with your own [Blizzard API client](https://develop.battle.net/access/clients). With that option, an optional [Undermine Exchange](https://undermine.exchange) key fills in price history from before you started.

## Privacy and security

- **No accounts and no telemetry.** The helper only contacts GitHub, to fetch the feed and update checks. If you choose the advanced option, it also contacts Blizzard and Undermine with your own keys.
- **Keys stay on your PC**, encrypted with Windows data protection for your user account.
- **The feed holds only auction prices** from Blizzard's public API, never anything about players.
- **Market data can't run code in the game.** The helper writes only numeric rows to `Data.lua`; anything else in a downloaded file is dropped.
- **Updates are signed.** Each release is described in [`updates/latest.txt`](updates/latest.txt), which is signed with an RSA key kept off GitHub. The helper refuses updates that fail the signature, size or SHA-256 check.

To report a vulnerability, see [SECURITY.md](SECURITY.md).

### Verifying a download

Compare the file's SHA-256 with the `sha256=` line in [`updates/latest.txt`](updates/latest.txt):

```powershell
Get-FileHash .\GoldsmithHelperSetup.exe -Algorithm SHA256
```

## Where things are stored

| What | Where |
| --- | --- |
| The app | The folder chosen at setup (default `%LOCALAPPDATA%\Programs\Goldsmith Helper`) |
| Settings, log, price history, backups | `%LOCALAPPDATA%\GoldsmithHelper` |
| Market data for the game | `<WoW>\_forever_\Interface\AddOns\Goldsmith_Market` |

To uninstall, go to Windows **Settings → Apps → Installed apps → Goldsmith Helper**. You can choose whether to remove the market data and your saved settings too. The Goldsmith addon itself stays installed.

## Repository layout

| Path | Contents |
| --- | --- |
| `src/Shared` | Code used by both programs: Blizzard API, auction engine, feed format, `Data.lua` writer |
| `src/Helper` | Goldsmith Helper, the Windows tray app and installer (.NET Framework 4.7.2) |
| `src/Feed` | The feed builder console app (.NET 8) |
| `src/Addon/Goldsmith` | The Goldsmith addon itself (Lua). Every helper build bundles it. |
| `updates` | The current helper setup and its signed `latest.txt` |
| `docs` | [Feed format](docs/feed-format.md) and [running your own feed](docs/self-hosting.md) |

The helper carries the addon inside its exe, so a helper update also brings players the addon from `src/Addon/Goldsmith`.

## Building

```
dotnet build src/Feed -c Release      # feed builder, any OS
dotnet build src/Helper -c Release    # helper, Windows
```

See [CONTRIBUTING.md](CONTRIBUTING.md) for details, and [docs/self-hosting.md](docs/self-hosting.md) to run a feed from your own fork.

## License

[MIT](LICENSE).

Auction data comes from Blizzard Entertainment's public API. Goldsmith is a free fan project. It isn't affiliated with or endorsed by Blizzard Entertainment, and the feed is never sold. World of Warcraft is a trademark of Blizzard Entertainment, Inc.
