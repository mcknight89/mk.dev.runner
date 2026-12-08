# Dev Runner

**Start everything your project needs with one click.**

Most projects need a few things running at once: a website, the server behind it, maybe a background job. Dev Runner runs them all from one window instead of a pile of terminals, and shows you what's running and what's broken.

![Dev Runner](docs/images/main.png)

- Start and stop everything with one button
- See each part's memory, status and logs
- Search the logs, or show only the errors, and click any address in them
- Drag across the logs to copy just the bit you need
- Click a part to pin its log as a tab; close tabs you're done with
- Switch a big project to compact view to see every part's state at a glance
- Group parts into sections and start or stop a section at a time
- Open the logs of earlier runs, including the ones that crashed
- Crashed parts can restart by themselves
- Closing Dev Runner closes everything it started
- Control it from a terminal with `devrunner`, or let Claude and other AI assistants use it

## Install

Download **DevRunner-win-Setup.exe** from the [latest release](https://github.com/mcknight89/mk.dev.runner/releases/latest) and run it. Windows 10 or 11.

## Get going

Click **+ Add**, choose your project's folder, then click **Start all**. If the project isn't set up yet, Dev Runner offers to do it. **Edit** changes what runs.

![Editing a project](docs/images/editor.png)

## Terminal and AI assistants

`devrunner` works in any terminal. Inside a project folder, `devrunner start --wait` starts everything and waits until it's up, and `devrunner logs api -f` follows a log. **[All the commands](docs/cli.md)**.

To let Claude or another assistant use Dev Runner, open **Settings → AI assistants**. **[How it works](docs/ai-assistants.md)**.

## Found a bug?

Click **Report a bug** in Settings or the tray menu. Say what went wrong, and remove any passwords before you send it.

## For developers

Runs dotnet (`watch`, `run` or managed builds), npm, Docker images, compose services and any command. Each project has a `.dev.json` in its root:

```json
{
  "globals": { "dotnetMode": "watch" },
  "services": [
    { "key": "api", "name": "API", "type": "dotnet", "dir": "api", "defaultPort": 5180 },
    { "key": "web", "name": "Web", "type": "npm", "dir": "web", "defaultPort": 5181 }
  ]
}
```

**[How .dev.json works](docs/dev-json.md)**: every field, what each type runs, ports, health checks and dotnet modes.

**[The devrunner command](docs/cli.md)**: every command, `--json` for scripts and exit codes.

Build with `build.cmd`, make an installer with `release.cmd 0.0.2`, and push a `v*` tag to publish a release. The `sample\` folder has a project to try.

MIT licence.
