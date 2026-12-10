# Contributing

Bug reports and pull requests are welcome. For anything larger than a small fix, please open an issue first so we can agree on the approach.

## Building

You need the [.NET 8 SDK](https://dotnet.microsoft.com/download).

| Project | Command | Runs on |
| --- | --- | --- |
| Feed builder | `dotnet build src/Feed -c Release` | Any OS |
| Goldsmith Helper | `dotnet build src/Helper -c Release` | Windows (targets .NET Framework 4.7.2) |

### Bundling the addon

The helper embeds the Goldsmith addon from `src/Helper/Goldsmith.zip` when that file exists. The zip's root must contain the `Goldsmith/` folder. To use a zip somewhere else:

```
dotnet build src/Helper -c Release -p:AddonZip=C:\path\to\Goldsmith.zip
```

Without the zip, the helper still builds and runs; it just doesn't offer to install the addon.

### Without the .NET SDK

The code is limited to C# 5, so the helper also builds with the compiler that ships with Windows. Run this in PowerShell from the repository root:

```powershell
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$src = (Get-ChildItem src\Shared, src\Helper -Recurse -Filter *.cs).FullName
& $csc -nologo -target:winexe -out:GoldsmithHelper.exe -win32icon:src\Helper\app.ico `
  -r:System.Windows.Forms.dll -r:System.Drawing.dll -r:System.IO.Compression.dll -r:System.Security.dll `
  -resource:src\Helper\Goldsmith.zip,Goldsmith.zip @src
```

Leave out the `-resource:` line if you have no addon zip.

## Code layout

- `src/Shared`: compiled into both programs. Keep it free of Windows-only APIs; the feed builder runs on Linux.
- `src/Helper`: the tray app, installer and self-update. Its windows are in `src/Helper/Ui`.
- `src/Feed`: the feed builder entry point.

## Guidelines

- Stay within C# 5: no string interpolation, `?.`, `nameof`, expression-bodied members or tuples. Builds with `LangVersion` 5 enforce this.
- Match the surrounding style: 4-space indents, braces on their own line, and short comments that explain *why*.
- Text the player sees should be plain and friendly. Error messages say what to do next.
- Data that ends up in `Data.lua` must pass `MarketLua.SafeRow`. Don't widen those patterns without a good reason.
- Changes to the feed must stay readable by released helpers; see [docs/feed-format.md](docs/feed-format.md#compatibility).
