# AI assistants (MCP)

Dev Runner has an MCP server, so Claude and other AI assistants can check, start and fix your dev services for you: "is the API up?", "why did web crash?", "restart the admin section and tell me when it's ready".

The server is `devrunner mcp`, part of the [devrunner command](cli.md). It runs your installed Dev Runner. If Dev Runner isn't open, it starts it in the tray.

## Connect it

Open Dev Runner's **Settings → AI assistants**.

| Assistant | How |
|---|---|
| Claude Desktop | Click **Add to Claude Desktop**, then quit Claude Desktop from its tray icon and open it again |
| Claude Code | Click **Copy Claude Code command** and paste it into a terminal |
| Anything else | Add an MCP server (stdio) with the command `%LOCALAPPDATA%\DevRunner\current\devrunner.exe` and the argument `mcp` |

The Claude Code command looks like this:

```powershell
claude mcp add devrunner --scope user -- "C:\Users\<you>\AppData\Local\DevRunner\current\devrunner.exe" mcp
```

## What they're allowed to do

**What they can do** in the same settings page sets the limit. Changes apply straight away.

| Setting | Allowed |
|---|---|
| Everything (default) | Every tool: start and stop services, and edit `.dev.json` |
| Read only | Status, logs, earlier runs, addresses, config and lists. Edits with `dry_run` show the change without saving |
| Nothing | No tools. Each one answers that AI access is off |

Assistants never see the values of private variables (`env set --private`).

This setting stops an assistant doing more than you chose. It is not a security boundary: any program running as you can use the plain `devrunner` command. The connection itself only accepts programs running as your Windows user, and never the network.

## Tools

Every tool takes `project`: a project name from Dev Runner, or a folder or `.dev.json` path. Leave it out to use the project in the assistant's current folder.

Targets are service keys or names, section names, `all`, wildcards like `admin*`, or a list. No targets means the whole project.

| Tool | What it does | Main arguments |
|---|---|---|
| `status` | State, memory, CPU, port and uptime of each service | `targets`, `section` |
| `start` | Start services | `targets`, `section`, `wait`, `timeout` |
| `stop` | Stop services, containers too | `targets`, `section` |
| `restart` | Restart services | `targets`, `section`, `wait`, `timeout` |
| `wait` | Wait until services are running | `targets`, `section`, `timeout` |
| `logs` | Log lines, oldest first | `targets`, `lines`, `errors`, `since`, `until`, `grep`, `run` |
| `runs` | A service's earlier runs | `service` |
| `url` | Services' addresses | `targets`, `sections` |
| `open` | Show the Dev Runner window on a project or service | `service` |
| `projects` | The projects in Dev Runner | |
| `init` | Create `.dev.json` from what's in a folder | `folder`, `name`, `dry_run`, `force` |
| `project` | Add, remove, rename or auto-start a project | `action`, `value`, `name` |
| `service` | List, show, add, change, rename, move or remove services | `action`, `service`, fields such as `type`, `port`, `dir`, `section`, `dry_run` |
| `section` | List, add, rename, move, remove, fold or unfold sections | `action`, `name`, `new_name`, `before`, `after`, `dry_run` |
| `config` | Read or change any value in `.dev.json` by its path | `action`, `path`, `value`, `dry_run` |
| `enable` / `disable` | Turn services on or off on this machine | `targets`, `section` |
| `local` | This machine's ports and on/off choices | `action`, `service`, `port`, `unset` |
| `env` | Shared and private variables | `action`, `values`, `service`, `private`, `dry_run` |
| `doctor` | Check Dev Runner, the config, dotnet, node, npm, Docker and ports | |
| `version` | Versions of devrunner and Dev Runner | |

Following a log live (`logs --follow` on the command line) isn't a tool. An assistant asks for the latest lines again instead.

## Things to ask

- "What's running in this project?"
- "Start everything and tell me when it's up."
- "The web service crashed. Why?"
- "Show me the errors from the API in the last 10 minutes."
- "Add a Redis container on port 6390 to this project's .dev.json. Show me the change first."
- "Run doctor. Something's holding port 5180."
