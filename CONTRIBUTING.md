# Contributing

Bug reports and pull requests are welcome. For anything larger than a small fix, please open an issue first so we can agree on the approach.

## Building

You need the [.NET 8 SDK](https://dotnet.microsoft.com/download).

| Project | Command | Runs on |
| --- | --- | --- |
| Feed builder | `dotnet build src/Feed -c Release` | Any OS |
| Goldsmith Helper | `dotnet build src/Helper -c Release` | Windows (targets .NET Framework 4.7.2) |

### Bundling the addon

Every helper build zips the addon in `src/Addon/Goldsmith` and embeds it in the exe. Installed helpers put a newer bundled addon into the player's game folder on their next market update, so an addon change reaches players with the next signed helper release. Raise `## Version` in `Goldsmith.toc` and `AppInfo.AddonVersion` together; the helper only replaces an older version.

To bundle a different zip instead (its root must contain the `Goldsmith/` folder):

```
dotnet build src/Helper -c Release -p:AddonZip=C:\path\to\Goldsmith.zip
```

### Without the .NET SDK

The code is limited to C# 5, so the helper also builds with the compiler that ships with Windows. Run this in PowerShell from the repository root:

```powershell
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
Compress-Archive -Path src\Addon\Goldsmith -DestinationPath Goldsmith.zip -Force
$src = (Get-ChildItem src\Shared, src\Helper -Recurse -Filter *.cs).FullName
& $csc -nologo -target:winexe -out:GoldsmithHelper.exe -win32icon:src\Helper\app.ico `
  -r:System.Windows.Forms.dll -r:System.Drawing.dll -r:System.IO.Compression.dll -r:System.Security.dll `
  -resource:Goldsmith.zip,Goldsmith.zip @src
```

### Addon tests

The addon has offline tests that load it into LuaJIT (Lua 5.1, like the game) with stand-ins for the game's functions:

```
pip install lupa
python3 tests/lua/run.py
```

Every `tests/lua/test_*.lua` file runs. Test data uses made up character names only.

## Code layout

- `src/Shared`: compiled into both programs. Keep it free of Windows-only APIs; the feed builder runs on Linux.
- `src/Helper`: the tray app, installer and self-update. Its windows are in `src/Helper/Ui`.
- `src/Feed`: the feed builder entry point.
- `src/Addon/Goldsmith`: the Goldsmith addon. It reads `Goldsmith_Market/Data.lua`, which the helper writes; treat that data as untrusted.

## Guidelines

- Stay within C# 5: no string interpolation, `?.`, `nameof`, expression-bodied members or tuples. Builds with `LangVersion` 5 enforce this.
- Match the surrounding style: 4-space indents, braces on their own line, and short comments that explain *why*.
- Text the player sees should be plain and friendly. Error messages say what to do next.
- Data that ends up in `Data.lua` must pass `MarketLua.SafeRow`. Don't widen those patterns without a good reason.
- Changes to the feed must stay readable by released helpers; see [docs/feed-format.md](docs/feed-format.md#compatibility).
