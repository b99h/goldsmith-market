# Goldsmith market feed

Shared auction data for the Goldsmith addon in World of Warcraft Forever.

## Download

**[Download Goldsmith Helper for Windows](https://github.com/b99h/goldsmith-market/raw/main/updates/GoldsmithHelperSetup.exe)**

Run the setup, pick where to install, and the helper installs the Goldsmith addon for you. After that it keeps itself and the addon up to date. Windows may show a "Windows protected your PC" notice because the setup isn't code signed; choose More info, then Run anyway.

A GitHub job, started every 30 minutes by a small Cloudflare Worker, reads every Forever auction house from Blizzard's official API and publishes one small file per house. The Goldsmith Helper app downloads its player's house from here, so players don't need a Blizzard API key of their own.

## What gets published

Files go to the [`feed` release](../../releases/tag/feed):

- `index.json` lists every house with its region, id, name, snapshot time and file name.
- `<region>-<house>.tsv.gz` holds one house: current price, median, quantity, sales estimate and 14 days of daily medians for each item. Suffix versions of gear get their own rows.

Price history the builder keeps between runs is stored in the `feed-state` release, so the repository itself never grows.

## One time setup (repository owner)

1. Make the repository public. Settings, General, Danger Zone, Change visibility. The app downloads the feed without signing in, which only works for a public repository.
2. Make a Blizzard API client at https://develop.battle.net/access/clients (Create Client, any name, leave the redirect box empty).
3. In this repository go to Settings, Secrets and variables, Actions, and add two repository secrets:
   - `BLIZZARD_CLIENT_ID`
   - `BLIZZARD_CLIENT_SECRET`

   Paste them only there. GitHub keeps them encrypted and hides them from the job's logs.
4. Optional: to cover Europe too, add a repository variable (same page, Variables tab) named `FEED_REGIONS` with the value `us,eu`. Without it the feed covers US only.
5. Go to Actions, choose Market feed, and press Run workflow. When it finishes, the `feed` release has `index.json` and one file per house. After that it runs by itself.

## Notes

- Blizzard only refreshes auction data about once an hour, so about every other run finds something new.
- Houses Blizzard hasn't changed since the last run are skipped, so most runs publish little.

## Building and testing

`feed/` is a .NET 8 console project that compiles the shared engine in `app/`:

```
BLIZZARD_CLIENT_ID=... BLIZZARD_CLIENT_SECRET=... dotnet run --project feed/GoldsmithFeed.csproj -- --out out --regions us
```

`app/` also holds the source of the Goldsmith Helper Windows app.

Auction data comes from Blizzard Entertainment's public API. Goldsmith is a free fan project, isn't made or endorsed by Blizzard, and the feed is never sold.

## Security

- The feed only ever holds auction prices from Blizzard's public API. Nothing about any player is published.
- The Blizzard key lives in this repository's encrypted Actions secrets and is only given to the build step.
- Helper updates are signed. `updates/latest.txt` carries an RSA signature made with a key that is kept off GitHub, and Helper 1.0.9 and newer refuse any update that isn't signed by it, on top of the SHA-256 check.
- The setup's SHA-256 is in `updates/latest.txt`. To check a download in PowerShell: `Get-FileHash "Goldsmith Helper Setup.exe"`.
- Only the repository owner pushes to `main`; the job itself only uploads release files.
- The helper only writes numbers from the feed into the game's addon folder. Any row that isn't plain numbers is dropped, so a tampered feed can't run code in the game.
