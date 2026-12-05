# Git workflow for Team 9

This is the one way we move work in and out of this repository. Every command is for **Windows PowerShell**. Run them from the repository folder unless it says otherwise.

Short version:

1. Never work on `main`. Make a branch.
2. Check before you commit: `git status`, then `.\tools\validate_repo.ps1`.
3. Upload through a pull request (PR). An admin merges it.
4. Update with `git pull --ff-only` on `main`, then bring `main` into your branch.

Words used below:

- **Repository (repo):** the project folder that git tracks. It has exactly **one** hidden `.git` folder, at the top.
- **Remote:** a copy on GitHub. `team` = `iaac-maai/research_studio_team_9`. `origin` = your own fork, if you use one.
- **Branch:** a separate line of work. `main` is the shared, finished line.
- **Commit:** a saved snapshot. **Push:** upload commits. **Pull:** download and merge commits.

---

## 1. One-time setup on a new PC

```powershell
git --version
git lfs install
git config --global core.longpaths true
git config --global user.name "Your Name"
git config --global user.email "you@students.iaac.net"
```

`core.longpaths` stops "Filename too long" errors in our deep dataset folders. `git lfs install` prepares Git LFS (large file storage). We use it for new large files only, see `docs/DATASETS.md`.

### Clone

Pick a short folder path. Deep paths such as `C:\Users\me\OneDrive\Documents\IAAC\Studio\...` cause long-path problems. Don't clone inside OneDrive.

```powershell
mkdir $env:USERPROFILE\github_work
cd $env:USERPROFILE\github_work
```

**If you have write access to the team repo:**

```powershell
git clone https://github.com/iaac-maai/research_studio_team_9.git
cd research_studio_team_9
git remote rename origin team
```

**If you have read-only access** (you can't push to the team repo): first press **Fork** on GitHub. Then run these commands, with your GitHub user name in place of `YOUR_USER`:

```powershell
git clone https://github.com/YOUR_USER/research_studio_team_9.git
cd research_studio_team_9
git remote add team https://github.com/iaac-maai/research_studio_team_9.git
```

### Check the clone

```powershell
git rev-parse --show-toplevel
git remote -v
git branch --show-current
.\tools\validate_repo.ps1
```

- `git rev-parse --show-toplevel` must print the folder you just cloned. If it prints a parent folder, you are inside **another** repo (see recovery R8).
- `git remote -v` must list `team` with `iaac-maai/research_studio_team_9`.
- If PowerShell blocks the script, run it once with `powershell -ExecutionPolicy Bypass -File .\tools\validate_repo.ps1`.

### Install what a plugin needs

Each plugin has its own `README.md` with setup steps (see `docs/PLUGIN_INTEGRATION.md`). Example, the ver2 Revit add-in: `.\SpecSynthAI.ver2\install.ps1` (close Revit first).

---

## 2. Before you start working (every time)

```powershell
git switch main
git status
git fetch team
git pull --ff-only team main
git switch -c feature/short-description
```

- `git status` must say "nothing to commit, working tree clean". If not, see section 5 first.
- `--ff-only` refuses to pull if your `main` has its own commits, so nothing is mixed in by accident. If it refuses, see recovery R5.
- Name branches by what they do: `feature/gh-daylight-plugin`, `fix/catalogue-path`, `docs/readme-setup`.

---

## 3. Adding a plugin or a big folder

Follow `docs/PLUGIN_INTEGRATION.md`. The git-specific steps are:

### Copy large folders with Robocopy, not Copy-Item

`Copy-Item` fails on very deep paths and large datasets. Robocopy copies and resumes reliably. `/E` copies all subfolders. `/XD` skips folders by name. `/XF` skips files by name.

```powershell
robocopy "C:\path\to\MyPlugin" ".\plugins\revit\MyPlugin" /E /XD .git .vs bin obj __pycache__ .venv venv node_modules /XF *.pdb *.user /R:1 /W:1
```

Robocopy exit codes 0–7 mean success. 8 or higher means some files failed: read the log lines marked `ERROR`.

The `/XD .git` part matters: it stops you from copying the plugin's own `.git` folder. That would create a nested repository (recovery R8).

### Check before adding

```powershell
Get-ChildItem .\plugins\revit\MyPlugin -Recurse -Force -Directory -Filter .git
git status --short .\plugins\revit\MyPlugin
git check-ignore -v .\plugins\revit\MyPlugin\* 2>$null
.\tools\validate_repo.ps1
```

1. The first line must print **nothing**. If it shows a `.git` folder, remove that inner `.git` folder first (recovery R8).
2. `git status --short` lists what would be added. Look for `bin/`, `obj/`, `.venv/` and files over 50 MB. These should **not** be in the list.
3. `git check-ignore -v` shows which files are ignored and by which rule. Make sure no essential file (settings template, dataset the plugin needs) is in that list.

---

## 4. Before you commit

```powershell
git status
git diff
git add .\plugins\revit\MyPlugin
git diff --staged --stat
.\tools\validate_repo.ps1
```

- Add **specific folders or files**, not `git add .` from the repo root. Then you only commit what you meant to.
- `git diff --staged --stat` lists exactly what will go into the commit. Check every line:
  - No `.env`, API keys, passwords or `*.local.json`.
  - No `bin/`, `obj/`, `.venv/`, `__pycache__/`, Revit backups (`*.0001.rvt`).
  - No file over 50 MB (GitHub refuses files over 100 MB).
  - No file from a teammate's folder unless you agreed it with them. A line with `D` means you are **deleting** it.
- The validator must show no FAIL.

Commit with a message that says what and why:

```powershell
git commit -m "Add daylight plugin for Grasshopper (Rhino 8) with README and sample"
```

---

## 5. Uploading (push + pull request)

```powershell
git push -u origin feature/short-description
```

(Use `team` instead of `origin` if you cloned the team repo directly and have write access.)

Then open a pull request into `iaac-maai/research_studio_team_9`, branch `main`. Either click the link that `git push` prints, or:

```powershell
gh pr create --repo iaac-maai/research_studio_team_9 --base main --title "Add daylight plugin" --body "What, why, how it was tested"
```

In the PR description, say what you tested (built? run in Revit or Rhino?) and what you did **not** test. A teammate or admin reviews the **Files changed** tab and merges.

Rules:

- Never push to `main` directly.
- Never force-push (`--force`) to a shared branch.
- A successful push does **not** mean the plugin works. Test it after a fresh clone (section 7).

---

## 6. Updating your local copy

```powershell
git switch main
git fetch team
git log --oneline main..team/main
git diff --stat main team/main
git pull --ff-only team main
```

The two middle lines show what is coming **before** you take it.

Bring the new `main` into your feature branch:

```powershell
git switch feature/short-description
git merge main
```

**Team policy: merge, don't rebase** shared branches. Merging never rewrites history that others already have.

If you have uncommitted changes and need to pull, save them first:

```powershell
git stash push -m "work in progress"
git pull --ff-only team main
git stash pop
```

After updating, build and test the plugin you work on (section 7).

---

## 7. Check that it works after a fresh clone

```powershell
cd $env:TEMP
git clone https://github.com/iaac-maai/research_studio_team_9.git rs9_check
cd rs9_check
.\tools\validate_repo.ps1
dotnet build .\SpecSynthAI\SpecSynthAI.csproj -c Release
```

(`dotnet build .\SpecSynthAI.slnx` also builds the two projects in `07_Development_Tests`. They currently fail, because they reference code that was only in the old `02_RevitPlugin/SpecSynthAI` link and is not on GitHub.)

Then follow your plugin's README install steps and run it once in Revit / Rhino / Python. Delete the test clone afterwards (`Remove-Item -Recurse -Force $env:TEMP\rs9_check`).

---

## 8. Recovery: common problems

Safe commands first. **Commands marked ⚠ throw away work.** Read what they do and ask a teammate before running them.

### R1. I committed something by mistake (not pushed yet)

```powershell
git reset --soft HEAD~1
```

This undoes the last commit and keeps all files and changes staged. Nothing is lost. Fix it, then commit again.

### R2. I committed by mistake and already pushed

```powershell
git revert <commit-id>
git push
```

`git revert` adds a **new** commit that undoes the old one. History is not rewritten, so it is safe on shared branches. Find the id with `git log --oneline`.

### R3. I deleted a file by accident

```powershell
git restore path\to\file
```

This works if the deletion is not committed yet. If you already committed it:

```powershell
git log --oneline -- path\to\file
git restore --source <commit-id>~1 path\to\file
```

### R4. My push failed

- **"rejected … fetch first"**: GitHub has commits you don't. Run `git pull --ff-only` (or `git merge` on a feature branch), then push again.
- **"Permission denied / 403"**: you have read-only access. Push to your fork (`origin`) and open a PR.
- **"File … exceeds GitHub's file size limit of 100 MB"**: see R7.
- **"Filename too long"**: `git config --global core.longpaths true`.

### R5. Merge conflict

```powershell
git status
```

Files listed as "both modified" have conflicts. Open each one and look for `<<<<<<<`, `=======` and `>>>>>>>`. Keep the right lines, delete the markers, then:

```powershell
git add path\to\file
git commit
```

To give up and go back to before the merge (safe, your commits stay):

```powershell
git merge --abort
```

If the conflict is in a teammate's file, ask them which version is right. Never just take "mine".

### R6. I worked on the wrong branch

If nothing is committed yet:

```powershell
git switch -c feature/right-name
```

Your uncommitted changes move with you.

If you already committed on `main`:

```powershell
git branch feature/right-name
git switch feature/right-name
```

Then ask a teammate before resetting `main`. `git reset --hard team/main` ⚠ on `main` removes those commits from `main`, but they stay safe on the new branch.

### R7. I staged or committed a large file

Not committed yet:

```powershell
git restore --staged path\to\big.file
```

This only un-stages. The file stays on disk. Add a rule to `.gitignore`, or track it with LFS (`docs/DATASETS.md`).

Committed but not pushed: run `git reset --soft HEAD~1`, then the line above. If it was pushed, ask the admin. Removing it from history needs a force-push ⚠ that affects everyone.

### R8. I created a nested repository (repo inside the repo)

Symptoms:

- `git status` shows the folder as one item.
- `git add` says "adding embedded git repository".
- On GitHub the folder shows an arrow icon and is empty when cloned.

Fix, step 1. Undo the git side (files stay on disk):

```powershell
git rm --cached path\to\Folder
```

Fix, step 2. Move the inner `.git` folder out of the plugin. This keeps the plugin's history in case it's needed:

```powershell
Move-Item -Force path\to\Folder\.git $env:USERPROFILE\Desktop\Folder_git_backup
```

Fix, step 3. Add the plugin as normal files:

```powershell
git add path\to\Folder
git status
```

Submodules are only for a plugin that **must** stay in its own repository. That needs a team decision and a `.gitmodules` file; never create one by accident.

### R9. Wrong remote

```powershell
git remote -v
git remote set-url team https://github.com/iaac-maai/research_studio_team_9.git
```

Check the URL on GitHub's green **Code** button before changing it.

### R10. Many files show as "modified" but I didn't change them

Usually caused by line endings or by build output that was committed earlier:

```powershell
git diff --stat
git config core.autocrlf
```

If they are build files (`bin/`, `obj/`), they should not be tracked. Ask in the team chat before un-tracking a teammate's files. Don't run `git checkout .` or `git clean -fd` ⚠: they delete your uncommitted work.
