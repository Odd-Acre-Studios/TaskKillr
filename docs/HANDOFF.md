# Handoff

Written 2027-01-01, at version 0.2.1 (released, and the latest commit on `main`). This repository is public, so anything about the
owner's machines or private projects is left out.

## Open bugs

None known.

## Fixed, not released yet

Written 2027-01-01. The version is still 0.2.1, so none of this reaches anyone before the next release.

- **The release check** took any error for "not released yet". Now only "release not found" counts, and anything else stops the job.
- **CI** never stops a running build for a newer one, and a waiting one is replaced (`concurrency` in `ci.yml`).
- **A damaged settings file** became the defaults without a word. Now it is kept as `settings.json.unreadable-<time>`, and a message says so.
- **A second launch could end the open app before it saved**, when an update was waiting: `SetAutoApplyOnStartup(false)`. "Restart and install"
  now closes the window the normal way, saves, and only then installs.
- **Part of a user name with a space** got into the log.

## To do

- [ ] **A waiting build gives way to a newer one.** GitHub doesn't replace a run that only waits for a free runner. The step "Give way to a newer
  waiting run" comes with the `ci.yml` of `avalonia-template`.
- [ ] **The shared app standard**: move the app onto `avalonia-template`, part by part (its `Parts/README.md` says how). Taken so far: `logs`,
  `settings` and `updates`.

## Where the work stands

- **Done:** everything asked for. The last features were the GitHub runners panel (0.2.0), its resizing and full runner names
  (0.2.1), and one workflow that releases only what it has tested.
- **Half done:** none.
- **Next steps:** none requested. First check what is listed under "Not tried for real".

## Not tried for real

These pass tests against stand-ins, but nobody has reported them working live:

- **Cancel and Re-run** on a real run. Use a harmless one first.
- **Waiting and running runs** in the panel. None were active when it was checked; finished runs and runners matched GitHub.
- **Signing in from the panel** to the end. `gh` was seen giving its code without a console, then stopped so that the real sign-in
  wasn't replaced.
- **GitHub Actions jobs named by repository** in the process lists while a job runs on this machine.
- **A push without a version bump** under the combined workflow. It should test and release nothing.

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
- Tools: the .NET 10 SDK, `gh` (signed in, with `admin:org`), `gitleaks` for the commit hook, and `vpk` for `Scripts/pack.sh`.
  Docker with the `rhysd/actionlint` image lints the workflow; that is optional.
- Shared scratch folder: none. Nothing here reads or needs it.

## What a fresh clone wouldn't have

- The commit hook: run `git config core.hooksPath .githooks` once.
- Ignored files that matter: none. Only `bin`, `obj` and an empty `TestResults`.
- Stashes: none. Local branches other than `main`: none. Local agent settings: none.
