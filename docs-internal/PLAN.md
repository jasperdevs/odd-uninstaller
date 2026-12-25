# Plan

Whoever continues should be able to start from here. Tick things off as they are done and checked.

## Shape

- `src/OddUninstaller.Engine`: finding, removing, undoing. No window code. Everything it touches goes through `Computer`
  (files, registry, commands, trash, clock), so a test runs it on a folder.
- `src/OddUninstaller`: the app. WPF on Windows.
- `src/OddUninstaller.Desktop`: the same windows on Linux and macOS, on `src/OddUninstaller.Toolkit` (OddSnap's Toolkit).
- `external/odd-snap`: OddSnap, pinned. The shared look is compiled from there. See `SHARED-CODE.md`.
- `site`: the website. `site.yml` builds it and puts it on GitHub Pages.

## Steps

- [x] Research (`RESEARCH.md`)
- [x] Engine: list, own uninstaller, leftovers with reasons, history and undo, protection, administrator helper
- [x] Engine tests on stand-in computers
- [x] Store apps on Windows
- [x] Command line, with everything that the window does
- [x] Rust for what takes long
- [x] App: list, removal, history, settings, what's new, updates
- [x] Actions on all three systems, with pictures of the windows
- [x] Real removals on clean runners (`scripts/try`)
- [x] Logo, wordmark, icons
- [x] Packages, and a test that installs, updates and removes them
- [x] Website, live. It offers downloads by itself once there is a release
- [x] Review by somebody new, fixes
- [ ] First release (`release.yml`, by tag)
- [ ] Other languages, for the app and the website

## Rules for testing

Nothing real is removed on a developer's computer. Engine tests use a stand-in. Tests that need a real recycle bin, registry
or package manager only run when `ODDUNINSTALLER_REAL` is set.
