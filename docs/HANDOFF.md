# Handoff

Written 2027-01-02, for version 0.3.0. CI releases it once this commit is on `main` and everything passes; the Releases page says whether it
is out. This repository is public, so anything about the owner's machines or private projects is left out.

## Open bugs

None known.

## New in 0.3.0, compared with 0.2.1

- **The shared app standard**: a new window with a side rail, messages at the top, a tray icon, Start with Windows, a "This app" card in
  Settings, and a demo mode. Every part of `avalonia-template` but the command line, which this app doesn't have (`parts.txt`).
- **It is built for Windows 10 version 2004 or newer.** 0.2.1 named no such limit.
- **The release check** took any error for "not released yet". Now only "release not found" counts, and anything else stops the job.
- **CI** never stops a running build for a newer one, and a waiting one is replaced (`concurrency` in `ci.yml`).
- **A damaged settings file** became the defaults without a word. Now it is kept as `settings.json.unreadable-<time>`, and a message says so.
- **A second launch could end the open app before it saved**, when an update was waiting: `SetAutoApplyOnStartup(false)`. "Restart and install"
  now closes the window the normal way, saves, and only then installs.
- **Part of a user name with a space** got into the log.

## Done since 0.3.0, not released

- **The log hid only some secrets.** One in JSON with a name such as `"plexToken"` was written out, and so was the second word of a password in quotes.
  This app has no such settings, so nothing known got into a log; command lines that are copied use the same code. Copied from `avalonia-template`, where PlexTool found it.
- **Fields that can't be used stay dark.** They were light gray.
- **Uninstalling a copy, or testing that step, turned Start with Windows off for the copy in use.** Now only that program's own entry goes.
- **The hint in a drop-down with nothing chosen** is drawn at full strength, and `pack.sh` asks the project for the program's name. All three from `avalonia-template`.

## To do

- [ ] Take over version 2 of the parts settings, updates, tray and this-app-card. Nothing is broken without them: the main thing they add is "Skip this version".

## Where the work stands

- **Done:** everything above.
- **Half done:** none.
- **Next steps:** none requested. First try what is listed below.

## To try in an installed copy

These pass tests against stand-ins. Only an installed copy can prove them. The first four can be done once 0.3.0 is out:

1. **The update from 0.2.1. Done by Matt on 2027-01-02: it works and looks good.** What it was: Open the installed 0.2.1, then Settings, "Check for updates". When it is ready, press "Restart and install" once.
   The app should come back by itself and say "Version 0.3.0" at the foot of the rail.
2. **The settings afterward.** Before step 1, note the refresh time, the switches, the folders and the extra programs in Settings. After it, they
   should be the same, and so should the page that was open and the window's place.
3. **The tray icon.** It should be there while the app runs. Cover the window, and click the icon: the window should come to the front. Close the
   window: the icon should go, and the app should end.
4. **Start with Windows.** Turn it on in Settings, sign out and in: the app should open. Turn it off and do it again: it should not.
   Uninstalling should also turn it off; try that only when the app is being removed anyway.
5. **A second launch while an update waits.** This needs the release after 0.3.0, because 0.2.1 still has the old fault. When the rail says "Restart and
   install", start the app again from the Start menu: the open window should come to the front and stay open. Quit, and the update installs.

## Not tried for real

These too pass tests against stand-ins, but nobody has reported them working live:

- **Cancel and Re-run** on a real run. Use a harmless one first.
- **Waiting and running runs** in the panel. None were active when it was checked; finished runs and runners matched GitHub.
- **Signing in from the panel** to the end. `gh` was seen giving its code without a console, then stopped so that the real sign-in
  wasn't replaced.
- **GitHub Actions jobs named by repository** in the process lists while a job runs on this machine.
- **The new `ci.yml`**: a waiting run giving way to a newer one. Its checks and tests have passed on GitHub. Its packing and release jobs run for the
  first time with 0.3.0.

## Decisions

The lasting ones are in `CLAUDE.md` ("Rules worth knowing", "Decided by the owner") and `README.md`. Smaller ones:

- The runners panel gives way to a selected process's details, since both don't fit in a usual window, and isn't on Settings.
- A passed run has no Re-run button, only a menu item, because it may be a release.
- Cancel and Re-run were asked for with the panel; the owner wanted structure over density: a table with headings, little color.
- Coming back to the window reads GitHub at most every 30 seconds. At 15, constant switching could pass GitHub's hourly limit.
- Left out on purpose: runners that belong to one repository or a personal account. Nobody has asked for them.

## Tried and failed

- **A drag handle outside its control's bounds** gets no pointer input in Avalonia. The panel's top edge is inside it for that reason.
- **Fitting tags by counting letters** cut names that had room. `FitPanel` measures them instead.
- **Avalonia.Headless.XUnit** fails test discovery on xunit.v3 4, so `UiHarness` runs the session itself.
- **Reading every repository each minute** uses too much of GitHub's limit. At the last count a reading took 24 requests, about
  1,440 an hour, for 26 repositories of which 14 were active that week.

## Known bugs

None.

## Used outside this folder

- `%APPDATA%\TaskKillr\App` (installed copy) and `%APPDATA%\TaskKillr\Dev` (copies run from source): settings and logs.
- `%LOCALAPPDATA%\TaskKillr`: the installed app.
- Tools: the .NET 10 SDK, and `gh` (signed in, with `admin:org`). `Scripts/setup.sh` gets the rest into `.tools/`; `--packaging` adds `vpk`.
- Shared scratch folder: none. Nothing here reads or needs it.

## What a fresh clone wouldn't have

- The commit hook and the tools for the checks: run `./Scripts/setup.sh` once.
- Ignored files that matter: none. Only `bin`, `obj`, `artifacts`, `.tools` and test results.
- Stashes: none. Local branches other than `main`: none. Local agent settings: none.
