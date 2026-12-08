# The devrunner command

`devrunner` controls Dev Runner from a terminal, a script or an AI assistant. The installer puts it on your PATH; open a new terminal after installing.

Inside a project folder (or any folder below it) every command works on that project's `.dev.json`. Elsewhere, add `--project <name>`. If Dev Runner isn't open, commands that need it start it in the tray.

```powershell
devrunner                 # status of this project
devrunner start --wait    # start everything, wait until it's running
devrunner logs api -f     # follow one service's log
devrunner stop
```

## Targets

Most commands take targets. A target is a service key or name, a section, `all`, a wildcard like `admin*`, or several split by commas: `devrunner restart api,web`. `--section <name>` only matches sections. With no target, `start`, `stop`, `restart`, `status`, `wait` and `logs` work on the whole project. Services in no section are the `Other` section.

## Everyday

| Command | What it does |
|---|---|
| `status [targets]` (or `ps`) | State, memory, CPU, port and uptime by section. One service shows its address, process and last problem |
| `start [targets] [--wait] [--timeout <s>]` | Starts services. Disabled ones are left off. `--wait` waits until they're running and fails with the error lines if one crashes |
| `stop [targets]` | Stops services, containers too |
| `restart [targets] [--wait]` | Restarts |
| `wait [targets]` | Waits until running |
| `logs [targets]` | `--lines`/`-n`, `--errors`, `--since 5m`, `--until 14:30`, `--grep <regex>`, `--follow`/`-f`, `--run previous` or `--run 3` |
| `runs <service>` | Earlier runs, newest first |
| `url [targets] [--open]` | Services' addresses |
| `open [service]` | Shows the Dev Runner window on this project |

## Projects

| Command | What it does |
|---|---|
| `init [folder] [--name <n>] [--dry-run] [--force]` | Finds .NET web and worker projects, package.json `dev`/`start` scripts and compose services, writes `.dev.json` and adds the project. `--force` replaces an existing file and keeps the old one as a `.bak` |
| `projects` | The projects in Dev Runner |
| `project add [folder] [--name <n>]` | Adds a project that has a `.dev.json` |
| `project remove [--yes]` | Takes it out of Dev Runner; the files stay |
| `project rename <name>` | The name Dev Runner shows |
| `project autostart on\|off` | Start it when Dev Runner opens |

## Changing .dev.json

Edits are checked the same way the editor checks them. Add `--dry-run` to see the change as a diff without saving. A file with comments is refused unless you add `--force`, because saving drops them. When Dev Runner has the project open it picks up the change straight away.

| Command | What it does |
|---|---|
| `service list` / `service show <s>` | The services, or one in full |
| `service add <key> --type <type> [fields]` | Adds a service |
| `service set <s> [fields] [--unset <field>]` | Changes fields |
| `service rename <s> <new-key>` | New key (this machine's settings follow it) |
| `service move <s> --section <name> [--before\|--after <s>]` | Moves it |
| `service remove <s> [--yes]` | Removes it |
| `section list\|add\|rename\|move\|remove` | Sections, in order |
| `section fold\|unfold <name>` | Folds it in the window |
| `config show\|check\|path` | The whole file, a validity check, its path |
| `config get\|set\|unset <path> [value]` | Any value by path, e.g. `globals.dotnetMode` or `services.api.defaultPort`. Values are read as JSON when they look like it (`true`, `3`, `[...]`), otherwise as text |

Service fields: `--name --dir --port --url --section --color --script --cmd --arg` (repeat), `--env K=V` (repeat), `--health port|http[:/path]|log:<pattern>|none|auto`, `--image --container-port --docker-arg --compose-file --compose-service`.

## This machine only

These go in `.devrunner/local.json`, which is never committed.

| Command | What it does |
|---|---|
| `enable <targets>` / `disable <targets>` | Turns services on or off here |
| `local show` | This machine's choices |
| `local set <s> --port <n>` / `--unset port` | A port for this machine only |
| `env list [--service <s>] [--show-values]` | Variables. Private values are hidden; `--show-values` only works in a terminal |
| `env set K=V… [--service <s>] [--private]` | Sets variables. `--private` keeps them on this machine |
| `env unset K… [--service <s>] [--private]` | Removes them |

## Other

| Command | What it does |
|---|---|
| `doctor` | Checks Dev Runner, the config, dotnet, node, npm, Docker, and that ports are free |
| `app status` / `app start` | The Dev Runner app |
| `version` | Versions of the command and the app |
| `completion powershell` | Tab completion. Add `devrunner completion powershell \| Out-String \| Invoke-Expression` to your profile |
| `mcp` | MCP server for AI assistants, see [AI assistants](ai-assistants.md) |

## For scripts

- `--json` prints JSON instead of text. `logs --json` prints one JSON object per line.
- Commands never ask questions when not in a terminal; use `--yes` where a command asks.
- `--no-color` turns colours off (they're off anyway when output goes to a file).
- Exit codes: `0` done, `1` failed, `2` wrong command or option, `3` not found, `4` Dev Runner not running, `5` refused.

## AI assistants (MCP)

`devrunner mcp` runs an MCP server so Claude and other assistants can use every command here as a tool. Setup, the access setting and the tool list are in [AI assistants](ai-assistants.md).

## How it talks to Dev Runner

The command and the app talk over a named pipe that only your Windows user can open, and never over the network. Runtime commands (start, stop, logs) go through the app. Edits change the files directly, then tell the app to reload. A DEV build of Dev Runner has its own pipe, so the DEV `devrunner.exe` next to it only talks to the DEV app.
