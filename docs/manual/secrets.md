# Secrets

Hermes keeps secrets in your operating system's keychain instead of the JSON files in the data folder.

## What is stored in the keychain

- Variables with the secret type (both the initial and the current value)
- Credentials typed directly into an auth field: Basic password, Bearer token, API key value, OAuth client secret,
  OAuth password, and the OAuth access and refresh tokens
- The auth credentials of unsaved request drafts, so they survive a restart

An auth field counts as a credential unless it consists only of `{{variable}}` references. Text such as
`Bearer-{{token}}` is stored in the keychain.

## Where it is stored

| System | Storage |
| --- | --- |
| macOS | Keychain |
| Linux | The keyring, through libsecret (default collection) |
| Windows | A file encrypted with DPAPI, `secrets-<id>.bin`, in the Hermes config folder |

All secrets of one data folder are saved together as a single entry, so macOS asks for access once.

The entry is named after the id in the data folder's `workspace.json`, not after its path. Moving or renaming the
folder keeps its secrets. A copied folder gets its own id and a copy of the secrets. See [Data](08-data-folder.md).

## What stays in the JSON files

Everything else, including auth fields that consist only of `{{variable}}` references. The reference is saved as
written, and the value comes from the variable. That is why the data folder is safe to commit.

## Where secrets are hidden

- Saved responses show credentials in the sent request as masked values. The `Authorization`,
  `Proxy-Authorization`, `Cookie` and `X-Api-Key` headers are always masked. Hermes also masks a secret wherever the
  same text shows up in the URL, headers or body (also URL-encoded), but only for secrets of 4 or more characters,
  because a shorter one would hide unrelated text.
- Saved responses have the values of `Set-Cookie` headers, cookies and the headers above masked. Secret variables and
  auth credentials of 4 or more characters are masked where they come back: in headers, the final address and text
  bodies. The response on screen stays exact.
- History does not keep literal auth credentials. It keeps no response data beyond the status code and duration.
- When an export contains secrets, Hermes asks whether to include them. Closing the dialog leaves them out, and they
  are exported blank.

## Responses are otherwise saved as received

Hermes can only mask what it knows is a secret. Anything else in a response body or header is written to the data folder
as the server sent it, for example a new token in the answer to a login request. Images and other binary bodies are
never changed. Responses saved by earlier versions are not masked retroactively.

For an endpoint that returns credentials, turn on **Don't save responses** in the request's Settings, or turn off
**Save responses with requests** in [Settings](09-settings.md). Responses already saved are kept.

## No keychain available

If the system has no usable keychain, or the keychain fails while Hermes is running, secrets are saved as plain text
in the data folder. The status bar then shows "Secrets aren't protected". Click it to see the reason and what to do.
The technical message is under **Details**, and **Copy details** copies it for a bug report.

On Linux and macOS only your account can read the files Hermes creates; see
[Who can read the files](08-data-folder.md#who-can-read-the-files).

| System | What Hermes needs | What you see when it is missing |
| --- | --- | --- |
| Linux | libsecret and a running keyring service, such as GNOME Keyring or KWallet | "libsecret isn't installed", or "No keyring service seems to be running". Install or start one, then restart Hermes. |
| macOS | Access to the login keychain | "Keychain access was denied" (or cancelled). Allow access when macOS asks, or check Keychain Access, then restart Hermes. |
| Windows | Encryption for your Windows account (DPAPI) | "Windows couldn't encrypt the secrets for your account". Check that you're signed in to your own account. If it says Hermes couldn't read or write its encrypted secrets file, check that Hermes can write to its config folder. |

If the keychain fails while Hermes is running, the message says whether reading or saving failed, and that Hermes now
keeps secret values as plain text. Restart Hermes after fixing the cause.

If the data folder's `workspace.json` can't be read, Hermes can't find the folder's keychain entry and keeps secrets
as plain text. The message offers **Reveal file** so you can repair it. See [Data](08-data-folder.md).

## Tests

Setting the environment variable `HERMES_SECRET_STORE=memory` keeps secrets in memory only. Nothing is saved.
