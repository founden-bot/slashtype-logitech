# Text Snippets

A plugin for Logitech's keypads, dials, mice and the Actions Ring, made by [Slashtype](https://slashtype.co/logitech). Press a key and a saved text goes in where the cursor is, in any app, on a Mac or on Windows.

It is an independent plugin and works with Logi Options+. It is not made or endorsed by Logitech.

## What the keys do

| Action | What it does |
| --- | --- |
| Insert a text | Puts in a text you write in the key's own settings. `\n` starts a new line. |
| Insert a saved snippet | Puts in one snippet of your list. Change the snippet and the key follows. |
| My snippets | Opens a page with all your snippets; press one to put it in. |
| Save selected text | Saves the text you selected, in any app, as a new snippet. |
| Edit my snippets | Opens the folder your snippets are in. |
| Connect Slashtype | Optional. Puts your Slashtype library on your keys. |
| Disconnect Slashtype | Takes it off again and forgets its key on this computer. |

Words that are filled in: `{date}`, `{date:long}`, `{date:yyyy-MM-dd}`, `{date +1w}`, `{time}`, `{datetime}`, `{day}`, `{clipboard}`, `{uuid}`, and `{cursor}` for where the cursor ends up.

## Your snippets are files

Every `.txt` file in the folder `Text Snippets` in your home folder is a snippet: its name is the file's name, its text what is in the file. There is no limit and no account. Removing the plugin leaves the folder where it is.

## What it reads and what it sends

- It puts a text in by lending your clipboard to it for a moment, then puts back what you had copied. The text is marked so that clipboard histories leave it alone.
- It copies the selection only when you press Save selected text, and reads your clipboard only to put it back or for a snippet with `{clipboard}`.
- It sends nothing anywhere, and has no statistics, unless you press Connect Slashtype. Then it reads your library from slashtype.co and, when you save a text, adds it there. The key it gets can read and add, never change or delete, and you can turn it off on your account at any time. [Privacy](https://slashtype.co/legal/privacy)

## Requirements

Logi Options+ with Logi Plugin Service 6.4 or later, on macOS or Windows, and a Logitech device or the Actions Ring that runs its plugins.

## Build and test

`dotnet build src -c Release` (.NET 10), then `logiplugintool pack ./bin/Release/ ./TextSnippets.lplug4` and `logiplugintool verify ./TextSnippets.lplug4`.

Every push is tried on GitHub's Windows and Mac machines inside Logitech's own service, typing into Notepad and TextEdit (`test/`). No Logitech device is plugged in there, so those tests start each action through a door that only the test build has (`src/TestDoor.cs`).

A new version: raise `version` in `src/package/metadata/LoupedeckPackage.yaml` and in the `User-Agent` of `src/Connection.cs`. Once the site has the package, the `release` workflow puts that same file on a release here (it takes the version and the package's sha256).

MIT licence. Using the plugin is covered by its [terms](TERMS.md).
