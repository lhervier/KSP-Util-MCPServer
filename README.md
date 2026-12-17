# KSP-Util-MCPServer

**⚠️ Work in progress.** The tools, their names and their arguments can still change.

A mod for KSP 1.12 that lets a program drive the game: read where the active vessel is, load a save,
drive a rover to a point, take a screenshot, press a button of another mod. It answers requests sent over
HTTP, on the computer KSP runs on only, in the format of the
[Model Context Protocol](https://modelcontextprotocol.io) (MCP), so that an AI assistant can use it as a
set of tools — but a ten-line Python script, or `curl`, can use it just as well, and no AI is needed.

It was written to play measuring protocols that are too tedious, or too imprecise, to play by hand: one of
them asks to park a rover on the same two spots again and again, before and after the game moves its
world, and this mod parks it there to within a centimetre
([Terrain Precision Fix](https://github.com/lhervier/KSP-Fix-TerrainPrecision/blob/main/docs/statics/checking/driving-protocol.md)).

**How this was made.** Written with Claude, Anthropic's AI assistant, and reviewed by a human — me. I am
saying so up front, because contributions made with an AI deserve a closer look than others, and because
some people would rather stop reading here. What there is to check here is small: the source is thirty
short files, it opens no port beyond the loopback address, and it changes nothing in the game until a
request asks it to.

## What it offers

Every tool runs on the game's main thread and answers once it is done: `drive_to` answers when the rover
is parked, `load_save` when the vessel is in flight and physics runs on it (or, with `wait: loaded`, as soon as
it is loaded, for a vessel that a mod keeps on rails). While it runs, a short message
at the top of the screen names it, with its arguments, so that whoever watches the game sees what drives
it: one message at a time, each tool's replacing the last, and never on a screenshot.

The tools that act on the game run one at a time: while one runs, another is refused at once, with the
name of the one running. The tools that only read the game, and a few whose action gets in no one's way —
`get_state`, `get_floating_origin`, `list_vessels`, `list_launch_sites`, `get_terrain`, `list_rocs`, `list_buildings`, `list_parts`, `locate_static`, `list_docking_ports`, `list_autostruts`, `read_part_menus`, `read_inventories`, `wait`, `screenshot`, `set_camera`, `aim_camera`,
`set_ui`, `set_pause`, `set_cheats`, `set_focus_lock`, `stop_drive`, `quit_game`, `get_member`, `sample_members`, `set_member`, `call_method`
and the tools of other mods — run at any time: `get_state` answers while `drive_to` drives. A tool is
stopped when its client cancels the call (`notifications/cancelled` of MCP), or after ten minutes; it
then lets go of what it holds, the wheels of a rover say.

KSP names a scene as soon as it is asked for, seconds before the scene has loaded, and a scene left before
it is up stays broken for the session (the Messages window of the main menu then stays open, with no button
to close it). So a tool that acts first waits for the scene being loaded to be up, its toolbar included, and
fails if it is not after three minutes; `get_state` waits for it up to 4 seconds, then answers with
`loading` true if it still loads.

A request whose body or answer takes over 30 seconds to go through has its connection dropped, so that a
client gone silent cannot hold the server. The server also asks itself, every 15 seconds, whether it still
answers: after two checks in a row without an answer, it closes its port and opens it again, and says so in
`KSP.log`. Turned off from the toolbar, it gives its port back within 5 seconds, whatever its requests do.

Flight is reached as a player reaches it: through the space centre. From the main menu, `open_game` and
`new_game` go to the space centre; from there or one of its editors, `launch_vessel` launches a vessel and `load_save` loads a save,
which it also reloads in flight. A flight reached straight from the main menu, the space centre never loaded
since KSP started, is not one a player gets, and a mod may behave otherwise in it: Parallax Continued 1.0.4
paints the ground of Kerbin with the wrong texture until the space centre has been loaded once. Only
`play_mission` still goes from the main menu into flight, as Making History does.

| tool | what it does |
|---|---|
| `get_state` | the scene (and whether it is still loading), the pause, the time, the time warp rate, and the active vessel: id, name, situation, latitude, longitude, altitude, height above the terrain, speed, heading, pitch, roll, heading of a rover's front, brakes, lights, gear, SAS, the speed shown above the navball and its mode (surface, orbit, or relative to the target), whether it was destroyed (a vessel that crashed stays the active one), the local time where it is and the length of its body's day, its CommNet link (connected, signal strength, each hop of its control path with its length); in flight, whether the next alarm shows above the time display |
| `get_floating_origin` | the floating origin KSP keeps the world centred on: the vessel's distance from it, where it lies from the vessel (north, east, up), the distance at which KSP moves it, the moves since the scene opened |
| `open_game` | opens a game's `persistent` save from any scene, the main menu included, as *Resume Game* does: always at the space centre, written back as `persistent`; returns once the buildings are set up |
| `new_game` | starts a new career, science or sandbox game from the main menu, as *New Game* does at the Normal difficulty; a career's starting funds and funds penalties can be changed as the sliders of the Custom difficulty do |
| `play_mission` | starts a mission of Making History from the main menu, from its start, as *Restart* then *Play* of *Play Missions* do: in the scene the mission starts in, flight included, the one way into flight that skips the space centre |
| `load_save` | loads a save into flight, as the quickload does, from the space centre or from flight only; with `brief`, a short state in answer |
| `save_game` | saves the game as it is now under a name, as a quicksave does; refused, as a quicksave is, when the game is not clear to save (a kerbal on a ladder, a vessel moving over the ground...) |
| `launch_vessel` | launches a vessel from its `.craft` file at a launch site, from the space centre or one of its editors only, with the crew the editor would give it or the kerbals named, their inventories emptied or not, as the editor's Launch button does; refuses a launch site the game does not offer, and a craft with parts not yet unlocked, or too heavy, too large or of too many parts for the level of its site and its editor |
| `list_launch_sites` | the launch sites a vessel can be launched at, as the editors' launch site selector offers them: the name `launch_vessel` takes, the name shown, the editor, the body, what places the site (the space centre, a `PQSCity` or a `PQSCity2`), and where its first spawn point lies |
| `list_vessels` | the vessels of the game: id, name, situation, loaded or not, packed or not, active or target, distance from the active vessel, speed relative to the surface, position in the frame of its body; with `loaded`, the loaded vessels only |
| `switch_vessel` | makes a vessel the active one: a loaded one as the switch vessel keys `[` and `]` do, one far away as *Switch To* of the map view does |
| `set_target` | sets the active vessel's target to another vessel, or clears it; refuses while targeting is locked, as it is in EVA construction mode, but not because the window of KSP is out of focus |
| `go_eva` | sends a crew member of the active vessel out on EVA, as the EVA button of the crew portrait does, and answers once the kerbal is the active vessel |
| `let_go_ladder` | makes the kerbal on EVA being flown let go of its ladder, as the jump key does on a ladder, and answers once it is still; a kerbal on a ladder keeps the game from switching vessels |
| `screenshot` | captures the screen, interface included but not the message of this mod; saves it when given a path, as JPEG for a `.jpg` or `.jpeg` path (or `format`, with `quality`), else PNG; returns the image when given none (or when asked) |
| `set_camera` | the flight camera's distance, heading and pitch, its field of view, and where it aims, as the middle mouse button does |
| `set_ui` | hides or shows the game's interface in flight, as F2 does |
| `map_view` | enters or leaves the map view of a flight, as the M key does, and answers once the game shows it; refuses when the game would ignore the key; centres the map's camera on a body or a vessel, as double-clicking it does, and sets the camera's distance |
| `read_map_icon` | in the map view, where the icon of a vessel is drawn and where its latitude, longitude and altitude lie on its body as the map draws it, at the end of each of up to 1000 rendered frames in a row; over those frames, how many showed the icon and the mean and largest gap between the two points, in pixels, and each frame when asked |
| `iva_view` | enters the IVA view of the active vessel or leaves it for the flight view, as the C key does, and answers once the game shows it; refuses when the game would ignore the key, and when the vessel has no crew to look through |
| `mouse_move` | moves the mouse pointer to a point of the game's window, as a mouse does, in any scene, with or without the focus, the Windows session locked or not; answers with the pointer as Unity reads it and the interface objects under it, each with the object a click on it reaches |
| `mouse_click` | clicks the left or right button at a point of the game's window: moves the pointer there, presses and releases the button, and answers once the game has seen both, as `mouse_move` answers; or double-clicks, two clicks in a row as a player's; with Shift, Ctrl or Alt held, or the game's modifier key |
| `set_focus_lock` | keeps off, or lets the game set again, the lock it puts on every control while its window is out of focus, so that a script plays as in a window with the focus while the player works in another |
| `read_tracking_station` | the tracking station as the player sees it: each row of its list from the top, with its vessel, whether it looks selected, where it lies on screen, and whether it lies within the visible part of the scrolled list; when another mod hides the station's list and shows its own rows instead, those rows (toggles of a toggle group labelled with a tracked vessel's name), `listReplaced`, and the station's own rows, hidden, with whether each is lit; the vessel selected; whether *Fly*, *Recover*, *Terminate* and *Track* show and respond, and where; points as `mouse_click` takes them |
| `read_dialogs` | the dialogs open over the scene: name, title, message, and their buttons with their label, whether each responds, and the middle of each on screen, as `mouse_click` takes it |
| `press_dialog_button` | presses a button of a dialog open over the scene, by its label, as a click does, in the dialog named or in any |
| `set_time` | sets the universal time of the game: the time of day at a spot |
| `set_warp` | sets the time warp, on rails or in physics warp, as the `.` and `,` keys do, with Alt or without |
| `warp_to` | warps to a universal time, as *Warp To* of a manoeuvre node or of the map view does |
| `warp_to_morning` | warps to the next morning where the active vessel is, as the button of the time warp gauge does, or to another time of the local solar day |
| `set_pause` | pauses or resumes the flight |
| `wait` | lets the game run for a number of seconds |
| `set_cheats` | turns the cheats of the Cheats tab of the `Alt+F12` menu on or off: *Unbreakable Joints*, *No Crash Damage*, *Ignore Max Temperature*, *Infinite Propellant*, *Infinite Electricity* and the others |
| `set_position` | moves the active vessel to a point of a body, as *Set Position* of the `Alt+F12` menu does, leaving the map view (where the game builds no terrain) and stopping the time warp first, in the attitude it had against its local horizon, or turned to a heading, a pitch and a roll of its control point (a control point facing straight up or down leans towards the heading given): holds it still a few metres up until the ground and what stands on it are built under it, lowers it to a given height above whatever lies under it, lets it go, and answers once it has settled; the other loaded vessels, which the game puts on rails for the move, are put back where they stood if they come off rails elsewhere (a kerbal on EVA does, next to the vessel moved); refuses a point where it would reach another vessel |
| `get_terrain` | the terrain of a body at a point: its height, whether the sea covers it, its slope and roughness |
| `list_rocs` | the surface features of Breaking Ground near the active vessel: id, type, distance, where their pivot lies and its height above the terrain, their colliders, whether the vessel touches them |
| `list_buildings` | the destructible buildings of the space centre the game has loaded, in flight or at the space centre, or those of one facility: their id, their facility, and their state as the player sees it: intact, collapsing, destroyed (in ruins), or being repaired |
| `set_orbit` | puts the active vessel on an orbit, as *Set Orbit* of the `Alt+F12` menu does, stopping the time warp first: a landed vessel the warp holds on rails would stay where it is set |
| `revert_to_launch` | reverts the flight to its launch, as *Revert to Launch* does |
| `revert_to_editor` | reverts the flight to the Vehicle Assembly Building or the Space Plane Hangar, as *Revert to* does |
| `recover_vessel` | recovers the active vessel, as the *Recover* button does, and waits for the recovery report |
| `go_to_scene` | leaves for the space centre, the tracking station or the main menu, saving the game first as the game's own buttons do; not from the main menu |
| `fly_vessel` | flies a vessel of the player's from the tracking station, as its *Fly* button does |
| `open_facility` | clicks a building of the space centre: its editor, its scene or its screen opens |
| `facility_menu` | opens a building's menu at the space centre, as a right click does, and reads it: level, damage, costs, funds; presses its *Upgrade* or *Repair* button and waits until KSP is done |
| `close_screen` | closes what is open over the scene, as its own button does: a dialog, the flight results after a crash, a building's menu, the recovery report (at the space centre or in the tracking station), a building's screen |
| `quit_game` | quits KSP, a second after answering |
| `set_controls` | holds the wheel throttle and steering, and the pitch, yaw and roll as the keys give them, and sets the brakes |
| `set_flight` | sets the main throttle, turns SAS on or off and chooses its mode, as the pilot's keys do |
| `stage` | activates the next stage, as the space bar does |
| `action_group` | fires a custom action group (1 to 10), as its number key does; answers with the group's state and the messages the game put on the screen meanwhile, such as a part refusing its action |
| `list_parts` | the parts of the active vessel, or of another loaded vessel (on EVA, the one being built): the id the part tools take, name, title, resources, whether its part action window is open and pinned, and for a wheel whether it touches the ground; with `brief`, the id and name only |
| `part_menu` | opens a part's action window as a right click on it does (the windows not pinned close), pins or unpins it, drags it to a point of the screen by its title bar, or closes every window not pinned as a right click on empty space does |
| `read_part_menus` | the open part action windows, where they are on screen and what they show: buttons, fields (with the line a read-only one shows, its value included), sliders with their value, range and step, switches with their value, cycles with their value and states, resources, and the resource transfer controls with their buttons, state and links to the other parts' |
| `press_part_button` | presses a button of a part's action window, by its label or the name of its event (the same in every language of the game), or the In, Out or Stop button of a resource transfer |
| `set_part_menu_value` | sets a slider of a part's action window to a number, by its label or the name of its field (the same in every language of the game), as typing it in the slider's numeric box does: rounded to the slider's step, within its range, on the symmetry counterparts when the game does so |
| `click_part_menu_field` | clicks a switch (an on/off field) or a cycle (a field that steps through named states, as the play direction of a KAL-1000) of a part's action window, by its label or the name of its field, as the player's click does; refuses a click the game leaves without effect |
| `list_docking_ports` | the docking ports of the active vessel, or of another loaded vessel: the id the part tools take, title, state, the port it is docked to, how far apart the docking nodes of the two ports stand (in millimetres and degrees: the gap seen between two ports docked apart), and whether its action window offers to undock (of two ports docked together, one only does) |
| `list_autostruts` | the autostruts of the active vessel, or of another loaded vessel, as *Show Autostruts* of the Alt+F12 menu draws them: each part whose autostrut mode is not *Off*, its mode, and the parts its autostruts go to |
| `read_inventories` | the inventories shown, in the part action windows, the panel of EVA construction or cargo, or the editors' inventory panel: each one's part or kerbal, whether its group of a part action window is collapsed, with the point whose click expands it (`expand`), its volume and mass (stored, shown by its footer, limit, limit reached), and its slots with their part, variant, quantity and stack capacity, and the middle of each on screen, as `mouse_click` takes it; and the part held by the mouse: its name, the size of the stack held, the inventory it came from, the slot clicked and the slot the game marks as emptied |
| `locate_part` | where a part is on screen: the rectangle its colliders cover, how much of it shows, and a point where the mouse is over it, found by casting rays as the game does to find the part under the mouse; its colliders and how many are triggers, how far it leans from the vertical, and how it sits on the part it is attached to (its pose in that part's frame; for a stack attachment, the gap and the angle between the two nodes); with `find_view`, first turns the camera to where the most of it shows |
| `locate_static` | where a static is on screen in flight — the space centre, a launch site, a static a mod places (any `PQSCity` or `PQSCity2`, by the name of its object; a group of Kerbal Konstructs bears the name of the group), or one object of it: the rectangle its colliders cover, how much of it shows, and a point where the mouse is over it, found by casting rays as Unity does to send the mouse events of a click (`OnMouseDown`) to the objects under it, with the object hit there; its distance from the active vessel; the statics nearest the vessel when none bears the name |
| `aim_camera` | aims the camera at a part, as the *Aim Camera* button of its action window does, or back at the active vessel, as *Reset Camera* does |
| `construction_tool` | opens or closes the construction panel of EVA construction, as its toolbar button does, picks its Place, Move or Rotate tool, and switches the gizmo of the selected part between Absolute and Local, as its buttons do; answers with the tool in use, the part selected and the gizmo's space |
| `construction_gizmo` | drags the gizmo of the part selected in EVA construction, as a player drags one of its handles: along an axis of the Move gizmo by some metres, or around an axis of the Rotate gizmo by some degrees, over a number of frames, with the game's snapping; answers with how far the part really went |
| `drive` | drives a rover along a heading, forward or backing away with its front facing it, at a speed, for a distance or until the floating origin moves; slows down before the end and stops with the brakes on |
| `drive_to` | drives a rover to a latitude and longitude, forward or in reverse, along the straight line from where it starts, and stops there with the brakes on, still; stops and turns round when the target falls behind |

Both drives slow down to take a sharp turn and never turn harder than keeps the rover on its wheels. How
sharply a rover turns at each speed they learn as they drive, and remember for that vessel until the game
is closed.
| `stop_drive` | stops a `drive` or a `drive_to` still running, or the wheels `set_controls` holds, and brakes; stops a `walk` or a `walk_to`, or the keys `set_eva_controls` holds, the same way |

A drive stops, the rover braked, when it tips over, when it runs away at twice the speed asked, when the
active vessel changes or when the flight ends.
| `set_eva_controls` | holds the movement keys of a kerbal on EVA: forward, back, left or right of where it faces, walking or running, as the keys do with the camera behind it; on a ladder, climbs up or down; with `brief`, a short state in answer |
| `walk` | walks or runs a kerbal on EVA along a heading for a distance, then waits for it to stand still; with `brief`, a short state in answer |
| `walk_to` | walks or runs a kerbal on EVA to a latitude and longitude, and stops there; with `brief`, a short state in answer |

A walk stops when the kerbal gets no further for five seconds, and fails when it falls over, grabs a
ladder, or when the active vessel changes. `get_state` tells, for a kerbal on EVA, where it faces, what it
is doing (walking, running, on a ladder...) and the movement held for it.
| `get_member`, `set_member` | reads or writes a field or property of a loaded object of any mod — a window's position, say; `get_member` also follows a path of fields, list indexes and components, and reads several paths in the same frame |
| `sample_members` | reads a list of members, of one object or several, at every rendered frame or every physics step, for a number of samples or seconds, and answers with a table, one row per sample; capped in rows, and in size unless a path is given, where the whole table is written while the answer gives a summary |
| `call_method` | calls a method of a loaded object of any mod, or a static one, with or without arguments |

These four take the first loaded object of the type, or with `match` (`path=value`) the first one whose path reads that value.

`mouse_move` and `mouse_click` take `x` and `y` in pixels of the game's window, counted from the top left
corner of its client area (frame and title bar left out): `x` to the right, `y` down. Unity's
`Input.mousePosition` counts `y` up from the bottom edge instead: a point at `x`, `y` reads `x`,
`height - 1 - y` there, and both tools give it back as `mousePosition`, with the window's size. A point out of
the window is refused. Their answer names the object the interface has the pointer over (`pointerEnter`) and
lists the objects under it, the topmost first, each with its path and the object a click on it reaches
(`clickHandler`): in the map view, `mouse_move` to the top edge, above the arrow that unfolds the vessel
filters, tells which object a click there would reach. Windows only. They work as a real mouse does: the game
reads them through its own input, without the focus, and also while the Windows session is locked, when
no real mouse reaches it. The cursor of Windows moves with them, since the game reads its position from it.
Once the game's window has lost the focus, Unity's event system ignores the pointer (`EventSystem.isFocused`):
both tools tell it the window has the focus again, as a click on it would, and it stays so until the window
loses the focus once more. `mouse_click` also lifts, for the click only, the lock the game puts on every
control while its window is out of focus (`flightDriver_ApplicationFocus`), as `press_part_button` does: the
EVA construction tools, among others, ignore a click while it holds.

`mouse_click` takes `modifiers`, a list of keys held during the click: `shift`, `ctrl`, `alt` (the left
keys), `right_shift`, `right_ctrl`, `right_alt`, or `mod`, the key the game's modifier key
(`GameSettings.MODIFIER_KEY`, Left Alt by default) is bound to. Each key goes down once the pointer is there,
as a keyboard's does, through the messages Windows sends the game's window for it (Shift by the key of its
side, the only one Unity reads in a posted message); the click waits until
`Input.GetKey` reads it held, and the key goes up once the button has. They satisfy `Input.GetKey` of their
`KeyCode`, and so every key binding of the game bound to them: `MODIFIER_KEY` among them, which the inventories
of the part action windows read to take a whole stack, or to fill a slot, at once. Unlike the clicks, the keys
need the game's window to have the focus: Unity drops the key messages it gets without it, so `mouse_click`
refuses `modifiers` then.

**The window out of focus.** While its window does not have the focus, the game puts a lock on every control:
`flightDriver_ApplicationFocus` in flight, `EditorDriver_AppFocus` in the editors, `ksc_ApplicationFocus` at
the space centre, `applicationFocus` in the main menu. The part action windows then stop updating, resource
transfers included, the staging turns purple, and the keys of the game do nothing. `set_focus_lock` with
`ignore` true lifts that lock at once and keeps it off, every frame and in every scene, so that a long script
plays as in a window with the focus while the player works in another; `ignore` false gives the game its own
behaviour back, the lock set again if the window is out of focus. The switch is off when KSP starts, and is
turned off with the server from the toolbar. `mouse_click` and `press_part_button` lift the lock for their
click either way.

Other mods can add their own tools, without depending on this one: see
[Adding tools from another mod](#adding-tools-from-another-mod).

## Install

Copy `GameData/KSPUtilMCPServer/` into the `GameData` folder of KSP. When KSP starts, its log reads
`[KSPUtilMCPServer] Listening on http://127.0.0.1:8770/mcp/`.

Its settings are in `GameData/KSPUtilMCPServer/PluginData/settings.cfg`, read when KSP starts:

| setting | default | what it does |
|---|---|---|
| `port` | `8770` | the TCP port it listens on |
| `screen_messages` | `true` | whether each tool shows its name at the top of the screen while it runs; `false` turns the messages off |
| `listen_at_start` | `true` | whether it listens as soon as KSP starts; `false` keeps its port closed until it is turned on |
| `sandbox` | `false` | whether it keeps to the game; `true` hides the types of the .NET framework, lets `set_member` and `call_method` write or pass only numbers, booleans, enums and vectors, and keeps every file a tool reads or writes inside the KSP folder |

**The sandbox.** The tools run inside KSP, with the rights of whoever started it, and any program of the
computer can reach `127.0.0.1`. Leaving the game takes a string: a path, a URL, a command. KSP itself starts any
program once a string field of its main menu is set and the method that reads it is called. With
`sandbox = true`, no tool takes such a string, and `set_member` and `call_method` still serve to look into a bug.
It is a guard against mistakes and injected instructions, not a proof: a method without parameters still runs
whatever it runs.

It listens on `127.0.0.1` only: nothing outside the computer KSP runs on can reach it.

**Turning it on and off.** Its button in the toolbar of KSP turns it on and off, in every scene that has
the toolbar (not the main menu): a green dot while it listens, a struck-out grey ring while it does not. A
message at the top of the screen tells which. Turned off, it closes its port and stops the tools still
running, so that nothing drives the game any more. With `listen_at_start = false`, nothing can reach the game
until the player turns the server on: in a game played for real, whoever plays decides when an assistant may
drive it, for instance once the game is saved.

## Using it

**With an AI assistant.** Register it as an MCP server over HTTP, KSP running. With Claude Code:

```
claude mcp add --transport http ksp http://127.0.0.1:8770/mcp/
```

The server stops with KSP. An assistant connected over HTTP tries to reconnect for a few seconds only, which is
less than KSP takes to start again: after each restart of KSP, the connection has to be made again by hand
(in Claude Code, `/mcp`).

**Through the stdio bridge**, the connection survives the restarts of KSP.
[`bridge/stdio-bridge.py`](bridge/stdio-bridge.py), a Python script with no dependency outside its folder, is
started by the assistant and passes each request on to the server. While KSP is not running, the tools of
the game stay listed (the last ones seen) and calling one answers that KSP is not running; when KSP is back,
or comes back with other mods, the assistant gets the new list. It adds three tools of its own, which work without KSP:

| tool | what it does |
|---|---|
| `ksp_status` | whether KSP is running, whether its server answers, and the scene of the game |
| `ksp_start` | starts KSP from one of the folders given with `--ksp`, and waits until the main menu has loaded; `keep_log` copies the previous `KSP.log` first, as KSP overwrites it when it starts; on Windows, `window_x` moves the window of KSP sideways as soon as it shows (0 sticks it to the left of the screen), as KSP always opens it in the middle |
| `ksp_quit` | quits KSP, waits until it has ended, and can copy its `KSP.log` |

`ksp_start` starts only the folders given with `--ksp`, each under a name of your choice. With Claude Code:

```
claude mcp add ksp -- python <path>/bridge/stdio-bridge.py --ksp dev=<path of a KSP folder>
```

Without `--ksp`, the folder of the environment variable `KSPDIR`, when it is set, is the one folder
`ksp_start` may start, under the name `KSPDIR`.

The bridge also keeps an account of what each tool call gave back to the assistant, beside its cache of the tools
(`tool-calls-<port>.csv`, in `%LOCALAPPDATA%\KSP-Util-MCPServer` on Windows): one line per call, with the tool, the
characters of text and of image it answered with, its duration and whether it failed. What a tool answers lands in
the assistant's context: this tells which tools fill it.

The bridge is a convenience for exploring the game with an assistant: a script that plays a protocol should
post to the server itself, as below, and not need it.

**With anything else.** Each tool is a JSON-RPC call, posted to the same address:

```
curl -X POST http://127.0.0.1:8770/mcp/ -H "Content-Type: application/json" \
  -d '{"jsonrpc":"2.0","id":1,"method":"tools/call","params":{"name":"get_state","arguments":{}}}'
```

`{"method":"tools/list"}` lists the tools with the schema of their arguments. A complete example, a
Python script with no dependency that plays a whole protocol, is
[`run-driving-runway.py`](https://github.com/lhervier/KSP-Fix-TerrainPrecision/blob/main/docs/statics/diag/automation/run-driving-runway.py)
in Terrain Precision Fix.

## Adding tools from another mod

A mod references `KSPUtilMCPServer.dll` (without copying it: `<Private>false</Private>`) and puts
`com.github.lhervier.ksp.util.mcpserver.McpToolAttribute` on the methods it offers. This server looks for that
attribute when KSP starts, in every loaded assembly, and publishes each method as a tool. Nothing reads
the attribute when this server is not installed, so the mod runs the same without it: the reference is
only needed to compile.

```csharp
using com.github.lhervier.ksp.util.mcpserver;

internal static class McpTools
{
    [McpTool("my_mod_record", "Freezes the reading in progress into the table, as the Record button does.")]
    internal static object Record() { return Object.FindObjectOfType<MyMod>().Record(); }
}
```

The attribute is recognised by its name, `McpToolAttribute`: a mod that would rather not reference this
one at all can declare its own attribute class of that name, with `Name` and `Description` properties.

- The method may be static or not, public or not. An instance method is called on the loaded object of
  its type, which has to be a Unity object — typically the mod's `MonoBehaviour`.
- Its parameters become the tool's arguments, by name: numbers, strings, booleans.
- What it returns is written as JSON: numbers, strings, booleans, lists, dictionaries, and the public
  fields of any other object. A `void` method answers `done`.
- It may be called while another tool runs, a `drive_to` say: it should do its work at once, as a button
  of a window does.

## Performance

Timed frame by frame in flight with [KSPProfiler](https://github.com/KSPModdingLibs/KSPProfiler), in low
orbit over the Mun. Installed, and called by nobody, this mod costs a frame nothing measurable: three runs
played by hand with it and three without it overlap on every row. Played by script through it, a run costs
at most about 0.05 ms more per frame, in the coroutines the terrain is updated in, than one played by hand
without it.

**→ Full chapter: [Performance](docs/performance.md)**

## Build

Clone this repository, set `KSPDIR` to your KSP install folder and run `build.bat`. It needs the .NET
SDK, reads the KSP assemblies from your install, and puts the DLL in `GameData/KSPUtilMCPServer/` inside the
repository. It does not install anything.

## License

MIT — see [LICENSE](LICENSE).
