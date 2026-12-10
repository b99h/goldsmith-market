# Security policy

## Reporting a vulnerability

Please report security problems privately through GitHub: on this repository's **Security** tab, choose **Report a vulnerability**. Please don't open a public issue.

Include what you found, how to reproduce it, and what an attacker could do with it. You'll get a reply as soon as possible, and a fix will be released before details are made public.

## Scope

Reports about these are especially welcome:

- the helper's self-update: `updates/latest.txt`, its signature check, the download and install;
- reading the feed and writing `Data.lua`: anything that could get code into the game;
- the installer: install folder permissions and anything that runs at Windows sign in;
- handling of stored API keys.

## Design notes

- Helper updates must carry a valid RSA signature from a key that is kept off GitHub, as well as a matching size and SHA-256. A compromised repository alone can't push a helper that installed copies accept.
- The market feed itself isn't signed. The helper treats it as untrusted data: someone who took over this repository could publish wrong prices, but not code, because only rows made entirely of digits and separators are written to `Data.lua`.
- Downloads and decompression have size caps, and JSON nesting is capped too.
- API keys are stored with Windows DPAPI for the current user.
- The install folder's permissions are limited to the current user, SYSTEM and Administrators.
