# TaskKillr

Windows app (.NET 10, Avalonia 12, CommunityToolkit.Mvvm) that lists game engine processes and kills stuck ones. See `README.md`
for what it does.

## This repository is public

No secrets, real hosts, user folders, emails or machine details, in code, tests, docs or comments. `.gitleaks.toml` enforces it
in the pre-commit hook and in CI. The address of the app's own page is not in the source either: `Directory.Build.props` takes it from GitHub where the
release is built.

## Layout

```
Src/TaskKillr.Core/       Pure logic: engine rules, orphans, what a kill covers, settings, update states, runners and runs.
Src/TaskKillr.Platform/   Win32: reading and killing processes, open files, settings file, log, gh, Velopack.
Src/TaskKillr.App/        Views, view models, styles (App.axaml).
Tests/                    One project per layer. Platform tests use real Windows but only processes they start.
Art/icon.svg              The icon's source; Scripts/gen-icons.sh makes the .png and .ico.
Scripts/                  What people and CI run; each says at its top what it does. Their logic is C#, in tools/RepoTools.
parts.txt                 Which shared parts of avalonia-template the app is on. Fix a part there first, then copy it here.
```

## Rules worth knowing

- **A process is its id and its start time** (`ProcessKey`). Windows reuses ids, so never kill or match parents by id alone.
- **Engine recognition is all in `EngineRules`.** Only shared tools are judged by command line: agents and shells mention engines
  without being part of one.
- **Orphaned** means a worker or windowless editor whose owner is gone. The owner is the process it names on its command line
  (Unreal's crash reporter: `-MONITOR=<pid>`), else its parent. Services (zenserver, build servers) and open editors never count.
- **A process's project** comes from command lines, then from where it was launched (`ProjectFinder`), which outlives its parent.
  Only its working directory and `PWD` are read, and only for listed processes and what started them: opening every process that way
  can upset games' anti-cheat. Jobs of a GitHub Actions runner service can't be read that way; the runner's own job records name
  their repository. Never read its credential files.
- **Kills have no confirmation**, so rows must not move under the pointer (`ProcessPageViewModel.HoldOrder`).
- **The app never elevates itself.** When Windows refuses, `ProcessKiller` elevates the system's own `taskkill.exe`. Don't replace
  it with an elevated copy of this app: the install folder is writable by the user.
- **GitHub is reached only through `gh`** (`GhCli`). Never ask it for its token or log what it prints. Organizations are found at
  runtime; never write a real one in the source or tests.
- **GitHub allows 5,000 requests an hour** and lists runs only per repository. `RunnerWatch` reads quiet repositories less often;
  count the requests before reading more.
- **Cancel and Re-run have no confirmation** either: a button whose meaning changes under the pointer is disabled until it leaves.
- **The demo, the pictures and the tests share one pretend PC and GitHub** (`App/Screens/PretendWorld.cs`). A new screen or state is added to
  `Screens/ScreenState.cs`; a test then checks that no text in it is cut off. Look at the picture too.
- **Never `var`, and American spelling**: the build and a test check them. GitHub's own "cancelled" is the one exception, in quotes.
- **Colors are only in `Theme/Darkroom.axaml`**, by what they are for. A test checks it.
- **A narrow window leaves out columns** (`ContainerQuery` in `ProcessPageView.axaml`); the details of a picked row still have those numbers.
- **Command lines are never logged**, and secrets in them are hidden when copied.
- Dev copies keep their own data in `%APPDATA%\TaskKillr\Dev` and run beside the installed app.

## Decided by the owner

- **Tabs:** Global, a line, then .NET, Unity, Unreal, Godot, with the version and Settings at the foot.
- **From the shared app standard** (2027-01-01): a tray icon while it runs, and closing the window quits. Opens at 1280x800, never smaller than
  900x560. No update banner: the version in the rail becomes "Restart and install".
- **Refresh** is every 60 seconds by default, to save processor time; 2 and 30 are the other choices. Refresh and F5 skip the wait.
- **An unknown project stays empty** rather than guessed: it decides which agent gets asked before anything is killed.
- **TaskKillr never lists itself**, and a successful kill's message clears by itself.
- **Names are never cut to "+1" while there is room.** When they must be, pointing at it says which are missing (`FitPanel`).
- **Runs listed:** all active ones, and finished ones until 10 newer finish or 6 hours pass, whichever is first.

Where things stand, and what hasn't been tried for real: `docs/HANDOFF.md`.

## Commands

```bash
./Scripts/setup.sh                            # once per clone: the tools for the checks, and the hook that looks for secrets
./Scripts/test.sh
./Scripts/check-repo.sh                       # secrets in the whole history, the scripts, the CI file
./Scripts/run.sh -- --demo                   # the app on a pretend PC
./Scripts/run.sh -- --screenshot <folder>    # a picture of every screen in every state; no window opens
./Scripts/bump-version.sh [Major|Minor|Patch]   # pushing a new version to main releases it, once CI passes
```
