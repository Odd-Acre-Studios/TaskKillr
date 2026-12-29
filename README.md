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
- An **Orphaned** pill for processes still running after what they depended on has ended, counted in the side rail.
- **Copy details for an agent**, to ask whether a process is still needed before killing it.
- One click kills a process and what it started. Right-click to kill only that one.

TaskKillr never runs as administrator. Windows asks for approval only when a process can't be ended without it.

## What a kill leaves alone

Killing a process also ends what it started, except open editors and programs with a life of their own (an IDE or browser it
opened). Rows stay put while the pointer is over the list, so a refresh can't put a different process under your click.

## Install

Download `TaskKillr-win-Setup.exe` from this repository's Releases page. The app checks for updates shortly after launch and every
hour, and installs them when you quit.

Settings are in `%APPDATA%\TaskKillr\App\settings.json`, and the log is in `logs` beside it.

## Build

Needs the .NET 10 SDK on Windows.

```bash
./Scripts/run.sh          # clean, build and run
dotnet test --solution TaskKillr.slnx
./Scripts/pack.sh         # build the installer locally
git config core.hooksPath .githooks    # once per clone: scan each commit for secrets
```

## License

MIT, see [LICENSE](LICENSE). The bundled Space Grotesk typeface is under the SIL Open Font License, in
`Src/TaskKillr.App/Assets/Fonts`.
