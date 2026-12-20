# Third-party notices

Runwind is licensed under GPL-3.0-or-later (see [`LICENSE`](LICENSE)). It includes, or ships with, the third-party material below. Each entry names its source, its licence and who holds the copyright.

A new dependency, or any vendored third-party file, adds its entry here in the same change. Its licence must be compatible with GPL-3.0.

## libmpv (loaded at run time, not shipped)

Footage plays through [libmpv](https://github.com/mpv-player/mpv), which Runwind loads from the system when it first needs it (`libmpv.so.2` on Linux, `libmpv-2.dll` on Windows). It is not bundled, vendored or linked at build time: Runwind carries its own small P/Invoke binding (`src/Playback/Mpv/`), written against mpv's public `client.h` and `render.h`. mpv is licensed GPL-2.0-or-later (LGPL-2.1-or-later for builds made without GPL-only parts), which is compatible with Runwind's GPL-3.0-or-later. The libmpv build is the user's to install.

## yt-dlp (run as a program, not shipped)

Where a Twitch or YouTube video streams from is found by running [yt-dlp](https://github.com/yt-dlp/yt-dlp) as a separate program (`src/Sources/Footage/YtDlpFootageResolver.cs`). It is not bundled, vendored or linked: it is the user's to install, and [`mise.toml`](mise.toml) pins the version used in development. yt-dlp is released into the public domain under [the Unlicense](https://github.com/yt-dlp/yt-dlp/blob/master/LICENSE), which is compatible with GPL-3.0-or-later.

## Deno (run as a program, not shipped)

For YouTube, yt-dlp needs [Deno](https://github.com/denoland/deno) as its JavaScript runtime. Runwind runs `deno --version` to see that it is there and works (`src/Sources/Footage/YtDlpFootageResolver.cs`), and yt-dlp runs it from then on. It is not bundled, vendored or linked: it is the user's to install, and [`mise.toml`](mise.toml) pins the version used in development. Deno is licensed under [the MIT licence](https://github.com/denoland/deno/blob/main/LICENSE.md), copyright the Deno authors, which is compatible with GPL-3.0-or-later.

## SimpleCombatLogger (trimmed copy, shipped as the Runwind addon)

The Runwind addon under [`addon/Runwind/`](addon/Runwind/), which Runwind installs into the game's `Interface/AddOns`, is a trimmed copy of [SimpleCombatLogger](https://github.com/csutcliff/SimpleCombatLogger/tree/d699b51d79c42f83db36a4db566cc7292f69d2c7) by Chris Sutcliff, taken at commit `d699b51d79c42f83db36a4db566cc7292f69d2c7` (version 1.6.16). One Lua file and a TOC remain: the Ace3 libraries and the in-game options are gone, and the instance rules are Runwind's own. SimpleCombatLogger is released into the public domain under [the Unlicense](https://github.com/csutcliff/SimpleCombatLogger/blob/d699b51d79c42f83db36a4db566cc7292f69d2c7/LICENSE), which is compatible with GPL-3.0-or-later. The addon's own notes and the head of `Runwind.lua` credit it.

## Vendored agent skills

The skills under [`.agents/skills/`](.agents/skills/) (symlinked into `.claude/skills/`) come from [`mattpocock/skills`](https://github.com/mattpocock/skills). They are licensed under the MIT licence, which is reproduced in full below. [`skills-lock.json`](skills-lock.json) records the upstream commit and path of each skill.

The skills are `ask-matt`, `code-review`, `codebase-design`, `diagnosing-bugs`, `domain-modeling`, `grill-me`, `grill-with-docs`, `grilling`, `handoff`, `implement`, `implement-spec`, `improve-codebase-architecture`, `pr`, `prototype`, `research`, `retro`, `setup-matt-pocock-skills`, `tdd`, `teach`, `to-questionnaire`, `to-spec`, `to-tickets`, `triage`, `wait-what`, `wayfinder`, `wizard` and `writing-for-agents`.

```text
MIT License

Copyright (c) 2026 Matt Pocock

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

## Adapted content in the `pr` skill

The **Summary** section of the [`pr`](.agents/skills/pr/SKILL.md) skill reproduces, almost word for word, the menu of visuals (pseudocode, call trees, component trees, file trees, Mermaid, diffs) and the placement guidance from the `show-me` skill by [Dex Horthy](https://github.com/dexhorthy) at HumanLayer. It is aimed at a diff instead of a live conversation. The skill's own [`CREDITS.md`](.agents/skills/pr/CREDITS.md) carries the same attribution.

- **Source:** the `show-me` skill in [`humanlayer/skills`](https://github.com/humanlayer/skills/blob/main/plugins/show-me/skills/show-me/SKILL.md), the URL in the `pr` skill's front matter
- **Licence:** MIT, per that repository's `LICENSE` and the skill's `plugin.json`
- **Copyright:** 2026 HumanLayer
- **Changes:** adapted to describe a pull request diff instead of a live conversation

The `CREDITS.md` file links the wider [`humanlayer/humanlayer`](https://github.com/humanlayer/humanlayer) repository (Apache-2.0), which also carries a copy of the skill. The `pr` skill's front matter points at `humanlayer/skills`, so this entry follows that source and its MIT licence.

```text
MIT License

Copyright (c) 2026 HumanLayer

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

## Packages

Each package the repo depends on gets an entry here when it is added: name, version, licence and source URL. All of them are compatible with GPL-3.0-or-later. `xunit.v3`, `Shouldly`, `Microsoft.Extensions.Diagnostics.Testing` (`FakeLogger`) and `Microsoft.Extensions.TimeProvider.Testing` (`FakeTimeProvider`) are used only to build and test Runwind. The other packages are referenced by the production projects and ship with the app.

| Package | Version | Licence | Source |
|---|---|---|---|
| Avalonia | 12.2.1 | MIT | https://github.com/AvaloniaUI/Avalonia |
| Avalonia.Desktop | 12.2.1 | MIT | https://github.com/AvaloniaUI/Avalonia |
| Avalonia.Themes.Fluent | 12.2.1 | MIT | https://github.com/AvaloniaUI/Avalonia |
| Avalonia.Fonts.Inter | 12.2.1 | MIT (the Inter font it embeds is SIL OFL 1.1) | https://github.com/AvaloniaUI/Avalonia |
| Avalonia.Headless | 12.2.1 | MIT | https://github.com/AvaloniaUI/Avalonia |
| CommunityToolkit.Mvvm | 8.4.2 | MIT | https://github.com/CommunityToolkit/dotnet |
| Microsoft.Extensions.DependencyInjection.Abstractions | 10.0.16 | MIT | https://github.com/dotnet/runtime |
| Microsoft.Extensions.Hosting | 10.0.16 | MIT | https://github.com/dotnet/runtime |
| Microsoft.Extensions.Logging.Abstractions | 10.0.16 | MIT | https://github.com/dotnet/runtime |
| Serilog | 4.4.2 | Apache-2.0 | https://github.com/serilog/serilog |
| Serilog.Extensions.Logging | 10.0.0 | Apache-2.0 | https://github.com/serilog/serilog-extensions-logging |
| Serilog.Sinks.Console | 6.1.2 | Apache-2.0 | https://github.com/serilog/serilog-sinks-console |
| Serilog.Sinks.File | 8.0.0 | Apache-2.0 | https://github.com/serilog/serilog-sinks-file |
| xunit.v3 | 4.0.4 | Apache-2.0 | https://github.com/xunit/xunit |
| Shouldly | 4.3.0 | BSD-3-Clause | https://github.com/shouldly/shouldly |
| Microsoft.Extensions.Diagnostics.Testing | 11.1.0 | MIT | https://github.com/dotnet/extensions |
| Microsoft.Extensions.TimeProvider.Testing | 11.1.0 | MIT | https://github.com/dotnet/extensions |

`xunit.v3` pulls in further test-only packages (the xUnit v3 libraries under Apache-2.0, and Microsoft.Testing.Platform, Microsoft.ApplicationInsights, DiffEngine and a few other helpers under MIT). They are pinned in the `tests/*/packages.lock.json` files and none of them is distributed with the app.

`Avalonia.Headless` renders the `--snapshot` design-data states with no window (and pulls in `Avalonia.HarfBuzz`, MIT); it ships with the app because `runwind --snapshot` is part of the executable. `Avalonia.Desktop` and `Avalonia.Themes.Fluent` pull in the rest of the Avalonia stack, which ships with the app and is pinned in `src/App/packages.lock.json`: the Avalonia platform packages (`Avalonia.Skia`, `Avalonia.X11`, `Avalonia.Win32`, `Avalonia.Native`, `Avalonia.FreeDesktop` and others, MIT), SkiaSharp and HarfBuzzSharp with their native assets (MIT; the bundled Skia is BSD-3-Clause and HarfBuzz is under the Old MIT licence), `MicroCom.Runtime` and `Tmds.DBus.Protocol` (MIT), and `Avalonia.Angle.Windows.Natives` (the ANGLE build, BSD-3-Clause). `Microsoft.Extensions.Hosting` pulls in further `Microsoft.Extensions.*` packages (MIT). All are compatible with GPL-3.0-or-later.

## Fluent System Icons

The status, navigation, Footage and timeline icons (settings, arrow left, checkmark circle, clock, dismiss circle, error circle, chevron down, chevron right, eye, checkmark, previous frame, next frame, options, my location, open, desktop, panel bottom, text bullet list, filter, prohibited) are the regular glyphs, 16 px but for the two frame steps and panel bottom at 20 px, from [Fluent System Icons](https://github.com/microsoft/fluentui-system-icons), vendored as path data in [`src/App/Styles/Icons.axaml`](src/App/Styles/Icons.axaml). The icon set is licensed under the MIT licence, copyright (c) Microsoft Corporation.

## Inter

`Avalonia.Fonts.Inter` embeds the [Inter](https://github.com/rsms/inter) typeface, copyright The Inter Project Authors, under the SIL Open Font License 1.1. The licence allows embedding in software that is itself under a different licence, GPL-3.0-or-later included.
