# Running your own feed

The feed runs entirely on GitHub Actions and GitHub Releases, so a fork can publish its own feed at no cost.

## 1. Set up the repository

1. Fork this repository. It must be **public**, because the helper downloads the feed without signing in.
2. Create a Blizzard API client at [develop.battle.net/access/clients](https://develop.battle.net/access/clients). Choose **Create Client**, use any name, and leave the redirect URL empty.
3. In your fork, go to **Settings → Secrets and variables → Actions** and add two repository secrets:
   - `BLIZZARD_CLIENT_ID`
   - `BLIZZARD_CLIENT_SECRET`
4. Optional: add a repository **variable** `FEED_REGIONS` with a comma-separated list such as `us,eu`. The default is `us`.
5. Go to **Actions → Market feed → Run workflow**. When it finishes, the `feed` release holds `index.json` and one file per house.

The workflow keeps its price history in a second release, `feed-state`, so the repository itself never grows.

## 2. Schedule it

The workflow only runs on `workflow_dispatch`. It deliberately has no `schedule:` trigger, for two reasons:

- GitHub's cron schedule can be delayed or skipped under load.
- GitHub disables scheduled workflows after 60 days without repository activity.

Instead, have any scheduler (a cron job, a Cloudflare Worker cron trigger, and so on) call the GitHub API every 30 minutes:

```sh
curl -X POST \
  -H "Authorization: Bearer $TOKEN" \
  -H "Accept: application/vnd.github+json" \
  https://api.github.com/repos/<owner>/<repo>/actions/workflows/market-feed.yml/dispatches \
  -d '{"ref":"main"}'
```

Use a fine-grained personal access token limited to that one repository, with only **Actions: Read and write** permission and an expiry date. That permission can start the workflow on any branch, so the workflow itself refuses to run anywhere but `main`.

## 3. Point a helper at it

The helper reads the feed from the URL in `AppInfo.FeedBase` (`src/Shared/AppInfo.cs`). To try your feed with an installed helper, add this line to `%LOCALAPPDATA%\GoldsmithHelper\config.json`:

```json
"feedBase": "https://github.com/<owner>/<repo>/releases/download/feed/",
```

To ship your own helper builds, change `AppInfo.Repository` and see the next section.

## Publishing helper updates

Installed helpers check `updates/latest.txt` in the repository named by `AppInfo.Repository`:

```
version=1.0.10
addon=0.9.6
file=GoldsmithHelperSetup.exe
size=242688
sha256=<lowercase hex SHA-256 of the file>
sig=<base64 signature>
```

`file` names a setup in the same `updates/` folder. `sig` is an RSA PKCS#1 v1.5 signature with SHA-256 over this exact UTF-8 text, with each line ending in `\n`:

```
goldsmith-update 1
version=<version>
addon=<addon>
file=<file>
size=<size>
sha256=<sha256>
```

The helper accepts only signatures that `SelfUpdate.SigningKey` (`src/Helper/SelfUpdate.cs`) verifies. A fork must generate its own key pair, put the public key there, and keep the private key out of the repository. Until a fork publishes a `latest.txt`, its helpers skip self-updates.

## Running the builder locally

```sh
export BLIZZARD_CLIENT_ID=... BLIZZARD_CLIENT_SECRET=...
dotnet run --project src/Feed -- --out out --regions us
```

The builder writes:

- `out/public`: the files to publish from this run.
- `out/state`: the history to keep between runs.

Keep `out/state` between runs. Without it, every house is rebuilt from scratch and averages start over.
