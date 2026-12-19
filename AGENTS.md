# AGENTS.md

These instructions cover the entire checkout on `ui/redesign`.

## Branches and Upstream

- `origin` is the author's repository. Use `main` only to follow `origin/main`.
  Put UI changes on `ui/redesign`; do not merge it back into local `main` or
  push to `origin`.
- Keep commits focused by page or concern. Start an upstream sync with a clean
  worktree and stop if any command fails. Do not discard someone else's work.

Fetch and check that `main` has no local-only commits:

```powershell
git fetch origin
git rev-list --count origin/main..main
```

Continue only if the count is `0`:

```powershell
git switch main
git merge --ff-only origin/main
git switch ui/redesign
git merge main
```

If the UI merge conflicts, reconcile upstream behavior with the intended UI
changes. Stage the resolved files and run `git merge --continue`, or use
`git merge --abort` to stop the in-progress merge. Rebuild after merging.

## UI Changes

- `ViperConfig4/MainForm.cs`: main window, shared styling, and page layout.
- `ViperConfig4/MainForm.KeysAndTools.cs`: keys, macros, and tools pages.
- `ViperConfig4/SensitivityMatcherDialog.cs`: sensitivity matcher wizard.
- Keep `L(zh, en)` text current in both languages. Preserve device behavior,
  protocol, firmware, and macro logic unless the task explicitly calls for
  changes there. Avoid unrelated reformatting.
- `ViperConfig4/build.ps1` lists its C# inputs explicitly. Add new source files
  to that list and keep them compatible with the existing compiler.

## Build and Verify

Run PowerShell scripts with `pwsh` or `pwsh.exe`. Never invoke `powershell` or
`powershell.exe` from Bash. From the repository root on Windows:

```powershell
pwsh -NoProfile -File .\ViperConfig4\build.ps1
```

The build creates `ViperConfig4/ViperV4ProOpenConfig.exe` and runs Chinese and English
offline self-tests. For visual changes, check both previews for clipped text,
layout, and common interactions without connecting or writing to hardware:

```powershell
.\ViperConfig4\ViperV4ProOpenConfig.exe --preview --zh
.\ViperConfig4\ViperV4ProOpenConfig.exe --preview --en
```

The ignored executable is shared by branches in this checkout. Rebuild after
switching branches before comparing them. Do not commit build output, logs, or
firmware artifacts.

## Attribution

Original author: [Qiye-Theideamaker (ViperV4Pro-OpenConfig)](https://github.com/Qiye-Theideamaker/ViperV4Pro-OpenConfig).
Preserve [LICENSE](LICENSE) and upstream notices. Credit the author and original
repository in derivative source headers, documentation, and release notes.
Keep derivatives non-commercial and do not repost unmodified upstream material
without permission.
