# TaskKillr

A small Windows app for finding and killing stuck game and .NET development processes, without digging through Task Manager.

- A page each for **Unreal**, **Unity** and **Godot**, showing the editor and everything it started: commandlets, shader
  compilers, `dotnet`, crash handlers, running games. **.NET** has `dotnet`, builds, tests and your
  own apps run from a repository, when no engine started them. Other shared tools are under **Global**.
- The **project** each one was started for, so you know which agent to ask. It still works after whatever started it has ended.
  Pills above each list filter it by project.
  Jobs on a self-hosted GitHub Actions runner are named by their repository, though they run under another account.
- CPU, memory, GPU memory, handles, threads, ports and uptime for each process. Select one to see its command line, what started
  it, and the files it has open.
- An **Orphaned** pill for processes still running after what they depended on has ended, counted in amber in the side rail.
- **Copy details for an agent**, to ask whether a process is still needed before killing it.
- One click kills a process and what it started. Right-click to kill only that one.

- Your **GitHub runners** under every list: which are busy, their tags, and the runs waiting, running and recently finished, with
  Cancel and Re-run. See below.

TaskKillr never runs as administrator. Windows asks for approval only when a process can't be ended without it.

## What a kill leaves alone

Killing a process also ends what it started, except open editors and programs with a life of their own (an IDE or browser it
opened). Rows stay put while the pointer is over the list, so a refresh can't put a different process under your click.

## GitHub runners

The panel shows the self-hosted runners of every organization you administer, and those organizations' runs: all that are waiting
or running, and the last 10 that finished within 6 hours. It reads GitHub every minute. Runners that belong to a single repository
aren't shown.

It needs [GitHub CLI](https://cli.github.com/) and offers to sign you in. Listing runners takes the `admin:org` permission. The
sign-in stays with GitHub CLI; TaskKillr never sees your token. Turn the panel off in Settings if you don't use runners.

- **Cancel** and **Re-run** act at once. Re-running a failed run repeats only its failed jobs.
- A run that passed can be re-run only from its right-click menu, so a stray click can't repeat a release.
- Click a run to open it on GitHub.
- Drag its top edge, or the line between the runners and the runs, to resize it. Double-click either for the usual size.

## Install

Download `TaskKillr-win-Setup.exe` from this repository's Releases page. The app checks for updates shortly after launch and every
hour, and installs them when you quit, or at once when you click **Restart and install** in the side rail.

Needs Windows 10 version 2004 or newer. **Start with Windows** is a switch in Settings, off at first.

Settings are in `%APPDATA%\TaskKillr\App\settings.json`, and the log is in `logs` beside it. A portable copy keeps both in `Data`
beside the program, and takes the settings over from there the first time.

## Build

Needs the .NET 10 SDK on Windows.

```bash
./Scripts/setup.sh           # once per clone: gets the tools for the checks, and scans each commit for secrets
./Scripts/run.sh             # build and run
./Scripts/run.sh -- --demo   # the same, on a pretend PC where nothing real can be killed
./Scripts/test.sh
./Scripts/pack.sh            # build the installer; needs setup.sh --packaging once
```

## License

MIT, see [LICENSE](LICENSE). What it ships from others is in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
