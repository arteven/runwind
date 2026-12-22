# Runwind

Runwind is a desktop tool for reviewing World of Warcraft Mythic+ **Runs**, with a healer focus. A **Replay** plays a Run back along its **Log** (the Warcraft Logs data that covers the Run, or the slice of your own combat log the **Recorder** kept). When the Run has **Footage** (the video recording), Runwind holds it in **Sync** with the Log, so you can see on screen what happened next to what the Log says happened. The terms in bold are defined in [`GLOSSARY.md`](GLOSSARY.md).

Runwind is early. With Auto-record on, the Recorder follows your game's combat log, records each Mythic+ key's video with gpu-screen-recorder (trimmed with ffmpeg) and files it in the Library as a Run. Or you connect it to Warcraft Logs with your own API client (create one at warcraftlogs.com/api/clients), open a Run from its Raider.IO link into the Library, attach its Log, and watch its Replay: the party and the enemies on a timeline, in Sync with the Run's Twitch or YouTube Footage.

Runwind writes its files to the XDG data, config, cache and state folders on Linux (`%APPDATA%` and `%LOCALAPPDATA%` on Windows). The Warcraft Logs client id and secret live in `credentials.json` in the config folder, readable only by you. Logs are in `logs/` in the state folder; set `RUNWIND_LOG_LEVEL=Debug` for more detail.

## Development setup

You need a Linux or Windows machine with git, and curl on Linux. [`mise.toml`](mise.toml) pins the .NET SDK, Deno, yt-dlp and [uv](https://docs.astral.sh/uv/), so contributors and CI get the same versions of those. libmpv is a system package (step 2).

### 1. Install mise and the dev tools

On Linux, install [mise](https://mise.jdx.dev/getting-started.html) and activate it, then clone the repo and run `mise install` in it:

```bash
curl https://mise.run | sh                                      # installs to ~/.local/bin/mise
eval "$(~/.local/bin/mise activate bash)"                       # activate it in this shell
echo 'eval "$(~/.local/bin/mise activate bash)"' >> ~/.bashrc   # and in later shells
git clone https://github.com/arteven/runwind.git
cd runwind
mise trust                                                      # trust the repo's mise.toml, once
mise install
```

For zsh, replace `bash` with `zsh` and `~/.bashrc` with `~/.zshrc`.

On Windows, run `winget install jdx.mise`, open a new terminal, and carry on from `git clone`.

`mise install` installs the .NET 10 SDK, Deno, uv and yt-dlp at the versions in `mise.toml`. Deno is yt-dlp's JavaScript runtime. yt-dlp is installed through mise's `pipx` backend, which uses that uv. uv downloads a Python for yt-dlp if your machine has no suitable one.

### 2. Install libmpv

libmpv, the library that plays the Footage, is the one dependency mise doesn't manage. Install it as a system package. The app also needs fontconfig for text rendering on Linux.

| Distro | Packages |
|---|---|
| Debian, Ubuntu | `sudo apt install libmpv2 libfontconfig1` |
| Fedora | `sudo dnf install mpv-libs fontconfig` |
| Arch | `sudo pacman -S mpv fontconfig` (the `mpv` package ships `libmpv.so`) |
| openSUSE | `sudo zypper install libmpv2 fontconfig` |

Package names change between releases. If yours differs, search your package manager for `libmpv`.

**Windows:** there is no system package. Download a libmpv build (`libmpv-2.dll`, or `mpv-2.dll` in some builds) from the [mpv installation page](https://mpv.io/installation/) and put the DLL next to the built app or on your `PATH`. You don't need it to build or to open the app, which plays no Footage without it and says it is missing. The tests that load it need it on Linux; the Windows CI job skips them.

### 3. Create a Warcraft Logs API client

Runwind reads Logs through the Warcraft Logs API with your own API client, so the usage limits are yours rather than shared. Nothing in the repo needs one to build or test, but you need one to use a Log in the app and to run the live tests.

1. Sign in at [warcraftlogs.com](https://www.warcraftlogs.com/) and open [Settings → API clients](https://www.warcraftlogs.com/api/clients).
2. Choose **Create Client**. Give it any name and any redirect URL (for example `https://localhost`): Runwind uses the client-credentials flow, which never redirects. Leave **Public Client** unchecked.
3. Copy the **client ID** and **client secret** it shows you.

Where the credentials live:

- **Never in the repo.** Don't commit them, paste them into an issue or a pull request, or put them in a file under the clone. Secret scanning and push protection are on for the repo, but they only match known token formats, so don't count on them to catch a Warcraft Logs client secret.
- **In the app.** The first-run Connect Warcraft Logs form takes the client ID and secret. Runwind keeps them in a credentials file of their own, readable only by you, in your user config folder (`$XDG_CONFIG_HOME` or `~/.config` on Linux, `%APPDATA%` on Windows), separate from the view settings.

Warcraft Logs limits each client to a number of points per hour, and the live tests spend them (see below).

## Building, testing and running

Every recurring command is a mise task. Run `mise tasks` to list them.

| Command | What it does |
|---|---|
| `mise run ci` | Everything CI checks, from the NuGet restore to the tests (the `ci` task in `mise.toml` lists the steps). It is the same command GitHub Actions runs on Linux and on Windows, so a green run here should mean a green PR. |
| `mise run run` | Builds and launches the app. It needs a desktop session (X11 or Wayland on Linux). |
| `mise run snapshot <state>` | Renders a design-data state to a PNG headless (`artifacts/snapshots/<state>.png`, or `--out <file>`). An unknown state lists the known ones. See [`docs/dev/snapshots.md`](docs/dev/snapshots.md). |
| `mise run goldens` | Regenerates every golden image from the design-data states. Local only: CI never writes goldens. Review the PNG diff in the PR. |
| `mise run fixtures` | Downloads the two sample Runs from Raider.IO, pseudonymises them (fake character names, guilds, Battle.net tags and Twitch ids) and writes them as a Library folder into `tests/fixtures/`, with a hashed deny-list of the real names that a test checks the fixtures against. Needs the network. |
| `mise run test:live` | Runs only the `Live` tests, which call the real Raider.IO and Warcraft Logs APIs and run yt-dlp. **They spend your Warcraft Logs points, and they never run in CI**: CI holds no secrets and excludes the `Live` category. Run them locally and sparingly. A test project with no `Live` test reports "Zero tests ran", and the task still passes. |

Smaller steps are also available: `mise run build`, `mise run test` (the `ci` tests, without the format check) and `mise run format` (check only: it changes nothing). When `mise run ci` fails on formatting, run `mise exec -- dotnet format Runwind.slnx` to fix it.

The code rules, including the project layout and what each project may reference, are in [`CODING_STANDARDS.md`](CODING_STANDARDS.md). Changes land through a pull request from a branch, never by pushing to `master`.

## Licence

Runwind is licensed under the [GPL-3.0-or-later](LICENSE). There are no per-file headers. The third-party material the repo includes or ships with (vendored agent skills and NuGet packages), with each licence, is listed in [`THIRD_PARTY_NOTICES.md`](THIRD_PARTY_NOTICES.md).
