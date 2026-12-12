# Changelog

Goldsmith Helper releases. The Goldsmith addon version bundled with each release is in parentheses.

## 1.0.13 (Goldsmith 0.9.8), 2026-12-11

- Goldsmith 0.9.8: a new Cooldowns tab (`/gs cd`) lists every cooldown on every character, when it's ready, the best thing to make with it and what that pays. It covers the transmutes, Mooncloth, the Salt Shaker and Dedicated Study.
- Goldsmith 0.9.8: shared transmutes show as one row per character, and Goldsmith learns from the game which transmutes really share a cooldown. Iron to Gold and Mithril to Truesilver now count as their own short cooldowns, and short cooldowns are hidden unless you turn them on.
- Goldsmith 0.9.8: chat says once, with a sound, when a cooldown comes ready, and logging in lists what's ready or close. Both can be turned off.
- Goldsmith 0.9.8: Settings is now a tab in the main window. Changes save as you make them, each option explains itself, and Reset to defaults asks first. Rarely used numbers moved to `/gs set`.
- Goldsmith 0.9.8: new limits hide crafts under a minimum profit or gold per hour, and price changes or deals under a minimum price or move, so cheap items stop crowding the lists. All start off.
- The addon now has offline tests in `tests/lua`, and the build runs them on every pull request.

## 1.0.12 (Goldsmith 0.9.7), 2026-12-10

- The Goldsmith addon's source now lives in `src/Addon/Goldsmith`, and every helper build zips and bundles it from there.
- Goldsmith 0.9.7: sales tracking counts only auction house mail, so mail from other players titled like an auction can't change your sales numbers. Names from mail are cleaned before they're stored or printed, and names waiting for their item are capped at 200.
- Goldsmith 0.9.7: market numbers that are negative, infinite or not numbers are ignored, and the Suffixes tab stops asking the game for names that never load after a few tries.
- Goldsmith 0.9.7: `/gs check` no longer prints your character's GUID, problem reports point to the GitHub issues page, and the old Gold Planner save is only taken over when it looks like one. The main window, Settings window and slash command now use Goldsmith names, so the main window's position resets once.
- The helper refuses a download that a redirect moves from https to plain http.
- The market feed workflow runs only from `main`, and its release write token reaches only the steps that talk to GitHub.
- The feed builder accepts only Blizzard's region codes.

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
