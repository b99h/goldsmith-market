# Changelog

Goldsmith Helper releases. The Goldsmith addon version bundled with each release is in parentheses.

## 1.0.11 (Goldsmith 0.9.6), 2026-12-10

- Source reorganized into `src/Shared`, `src/Helper` and `src/Feed`. The helper now has a project file and builds in CI.
- Fixed: suffix trends for gear with more than one bonus ID were dropped from `Data.lua`.
- Fixed: `index.json` reported 0 items for houses that didn't change in a run.
- Fixed: switching auction house, region or data source could report "no new data" until the next snapshot.
- Fixed: the daily backup could repeat on every update while no new data arrived.
- Settings and `Data.lua` are now replaced atomically, so a crash can't leave them missing.
- JSON nesting depth is now capped.

## 1.0.10 (Goldsmith 0.9.6), 2026-12-09

- The install folder is now private to the current Windows account.
- Stricter checks on feed file names and contents.
- The feed workflow is now started by an external scheduler instead of GitHub's cron.

## 1.0.9, 2026-12-09

- Helper updates must be signed. `latest.txt` carries an RSA signature, checked on top of the SHA-256.
- Safer feed handling.
- GitHub Actions are pinned to commit SHAs.

## 1.0.8 (Goldsmith 0.9.5), 2026-12-07

- Goldsmith: the login notice waits until item names have loaded.

## 1.0.7 (Goldsmith 0.9.4), 2026-12-07

- The feed records each suffix's daily price premium and listings, so Goldsmith can chart suffix trends.

## 1.0.6, 2026-12-07

- **Update now** also checks for a newer helper.

## 1.0.5 (Goldsmith 0.9.3), 2026-12-07

- Goldsmith: a suffix needs 10 listed items to be shown, and the suffix detail shows a table of top sellers.

## 1.0.4, 2026-12-07

- The helper updates itself, checking every 6 hours, and puts a newer bundled Goldsmith in the game folder.

## 1.0.3, 2026-12-06

- Clearer "already up to date" message.
