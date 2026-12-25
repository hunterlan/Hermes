# Data

Everything is stored as JSON in the data folder — by default `~/.config/Hermes` (Linux),
`%APPDATA%\Hermes` (Windows) or `~/Library/Application Support/Hermes` (macOS). The data folder can be changed in
Settings; `HERMES_CONFIG_DIR` overrides the config folder (useful for portable setups and tests).

```
settings.json              app settings
collections/{id}.json      one file per collection
environments/{id}.json     one file per environment
globals.json               global variables
history/yyyy-MM-dd.jsonl   request history, one file per day
responses/{requestId}.json last responses of a saved request
session.json               open tabs, drafts, active environment
workspace.json             the data folder's id and last known path
```

`workspace.json` holds a random id that Hermes uses to find this folder's secrets in the OS keychain (see
[Secrets](secrets.md)). Because the id is inside the folder, you can move or rename the folder and keep its secrets.
If you delete the file, Hermes makes a new id and can no longer find the old secrets. If you copy the folder, the copy
gets its own id and a copy of the secrets.

If `workspace.json` is damaged or can't be read, Hermes can't find the folder's keychain entry. It keeps secrets as
plain text, shows "Secrets aren't protected" in the status bar and offers **Reveal file**. Repair the file and restart
Hermes. Hermes doesn't offer to move this file aside, because a new id would cut the folder off from its secrets.

## Who can read the files

The files can hold response data, and secrets as plain text when no keychain is available. On Linux and macOS, Hermes
creates its files so that only your account can read them (mode `0600`), and its folders likewise (`0700`). On Windows
the permissions of the folder apply.

Folders that already exist keep their permissions, including a data folder you picked. A file from an earlier version
becomes private the next time Hermes rewrites it, but a history file that is only added to keeps its mode. To close
off the whole data folder at once, run `chmod -R go= <data folder>`.

Files you export or save through a file dialog are yours, and get your system's usual permissions.

## When a file can't be read

A file that is damaged or locked is reported when Hermes starts, naming the collection or environment. You can
reveal the file in your file manager, or move a corrupt one aside (it is renamed to `.corrupt` and kept). For a history
entry that can't be read you choose whether to fix or delete it. See [Troubleshooting](10-troubleshooting.md).

## Backup and Git

The data folder is plain JSON, so a backup is a copy of the folder. To keep it in Git, make the folder a repository.
Secrets are not in the folder (see [Secrets](secrets.md)), so it is safe to commit. `session.json` and `history/`
change often and are usually left out with a `.gitignore`.

If Hermes can't write to the data folder (it is read-only, the disk is full, or another program has a file open), it
tells you what couldn't be saved and keeps your edits. See [Troubleshooting](10-troubleshooting.md).
