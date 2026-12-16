# GaugeOverlay

[한국어](README.md) · **English**

![Overlay on top of a raid screen](docs/readme/ingame.png)

*Example overlay displayed over a raid screen. Shown values are demo samples.*

A free Windows desktop overlay for **Lost Ark (KR)** that reads on-screen pixels to give you **automatic combat timelines (with phase-by-phase comparison and auto-compare)** alongside skill cooldowns, identity gauge, support buffs, Conviction & Judgment, Dark Grenade timers, boss HP, party HP, a live DPS meter, and weekly homework right next to your character.

> [!IMPORTANT]
> **Pixel-only screen reader:** GaugeOverlay captures screen pixels only (the same way OBS records your screen). It does **not** touch game files, read memory, hook packets, or send inputs to the game. However, Smilegate has not published an official stance on pixel-reading overlays. Use at your own risk.

## Download & Install

1. Download `GaugeOverlay-v0.34.0.zip` from [Releases](../../releases/latest) and extract it anywhere.
2. Run `GaugeOverlay.exe`. No installer or separate .NET runtime is needed.
3. If Windows SmartScreen appears, click **More info → Run anyway** (the binary is currently unsigned).

**Requirements:** Windows 10 (2004+) or Windows 11 (64-bit), Lost Ark KR client. Updates download and install automatically on launch (verified via SHA-256), preserving your settings and fight records.

**Optional build verification:** Release archives are built from source by GitHub Actions. You can verify build provenance via the release's attestation link or with [GitHub CLI](https://cli.github.com):

```bash
gh attestation verify GaugeOverlay-vX.Y.Z.zip --repo LazyUI-noT/Lostark-overlay
```

## First-Time Setup

1. **Keybinds:** Default Lost Ark keybinds are pre-filled; adjust only the keys you changed in-game.
2. **Character:** Pick your class and class engraving (after setup, the app detects them automatically from your skill bar).
3. **Auto-Fit:** While all skills are off cooldown, click **Auto-Fit** to locate and scale your skill bar automatically.

Next, match your in-game **Buff Size** and **Target UI Buff Size** under **Settings → In-Game Settings**. Those two values cannot be auto-detected, and mismatches prevent buff, Dark Grenade, and C&J reads. Resolution and HUD scale are detected automatically.

Closing the settings window keeps the app running in the system tray (next to the Windows clock). Double-click the tray icon to reopen Settings.

## What's New in v0.34.0

- **Timeline Phase Comparison:** Automatically splits fights by boss HP lines and area transitions, showing per-phase DPS (support contribution/s for supports) and skill casts/min side by side across up to 4 fights.
- **Auto-Compare & New Best DPS Alerts:** Choose **Auto (latest)**, **Auto (highest DPS)**, or **Selected** once — both the live DPS meter's comparison line and the timeline's gold-ringed record stay in sync. Breaking your personal-best DPS clear triggers an in-game & timeline notice with a one-click **Compare with previous** button.
- **Shadow Brawl DPS · Cutscene Flags · Pinned Comparisons:** Dedicated DPS and casts/min inside Shadow Brawl zones, game & Hyper Awakening cutscene flags, and a pinned **Comparing** card above the fight list showing exact DPS/time deltas.
- **HP Line Bar & Memos:** One shared boss HP bar per gate in **Settings → Raid** for both HP Bar Counter alerts and timeline phase splits — drag markers, add lines, write memos, and toggle alerts/splits independently.
- **Buff & Support Upgrades:** Choose **Shown / Read Only / Not Read** for Brand (untracked fights display `N/A` instead of `0%`), and lone buffers in 8-player raids get time-based buff uptime with selectable buffs.
- **Quality of Life:** Dedicated **Roster** and **Timeline** pages, movable DPS Meter inside Combat Canvas, settings search highlight, and one-file backup export/import + portable `exe` folder storage.

---

## Combat Timeline (Fight Review & Phase Comparison)

Whenever you raid with the in-game Combat Analyzer open, GaugeOverlay automatically saves the fight. Open **Settings → Timeline** to review your rotation, inspect boss phases, and compare clears side by side.

![Combat timeline](docs/readme/records-timeline.png)

*Timeline view (demo raid record: boss HP line splits, cutscene flags, Shadow Brawl zone, and new best-DPS alert).*

### 1. Everything on One Timeline

- **Full Combat Picture:** View your DPS curve, boss HP, skill casts, AP/Identity/Brand buff uptime, and Dark Grenade windows in one synced view. Collapse skill or buff rows anytime to focus on the graph.
- **Cutscene Flags:** Game cutscenes (blue flags) and Hyper Awakening cutscenes (red star flags) are marked directly on the timeline.
- **Shadow Brawl Zones (Red):** Marks Shadow Brawl start to finish and calculates dedicated **Shadow Brawl DPS** (support contribution/s for supports) plus **casts/min** of your selected skill. Hover to see every skill used during the brawl.
- **Boss Untargetable Downtime (Blue):** Highlights ≥5s invulnerable/mechanic stretches where boss HP stops dropping, and lets you exclude downtime when calculating casts/min.
- **Drag-to-Measure Interval:** Drag across any stretch of the chart to compute exact interval damage and average DPS instantly. Hold `Shift` while dragging to pan horizontally.

### 2. Phase Comparison (Split by Boss HP Lines & Area Transitions)

![Phase comparison](docs/readme/timeline-phases.gif)

*2-fight phase comparison → per-phase detail card → 4-fight simultaneous comparison.*

- Toggle **Phase Comparison** at the top of the timeline to split any fight automatically at key boss HP lines and area transitions.
- Each phase shows **duration, DPS (or support contribution/s), total damage, selected skill casts/min, and AP buff uptime**.
- **Customize Splits Live:** Click the circle above any line to toggle whether it splits phases. Drag a line to test a different HP threshold on the currently open fight (temporary — does not overwrite your saved gate lines).
- **Compare Up to 4 Fights Aligned by Phase:** Fights of the same difficulty line up segment-by-segment in **real seconds** — faster phases leave a gap so you can immediately spot where you gained or lost time.

### 3. Auto-Compare, Pinned Comparisons & Best DPS Alerts

![Fight list](docs/readme/roster-fights.png)

- **Synced Auto-Compare:** Above the fight list, pick which record the live DPS meter compares against: **Auto (latest)**, **Auto (highest DPS)**, or **Selected**. Auto modes use cleared fights only, and the timeline highlights the same record with a **gold ring**.
- **Pinned Comparing Card:** Fights you are comparing stay pinned above the list with their exact DPS and time differences relative to the open fight.
- **New Best DPS Alert:** Whenever you beat your highest-DPS clear for a gate and difficulty, the app notifies you after the fight and on the Timeline page — click **Compare with previous** to see exactly what improved.
- **Filter & Sort:** Switch between characters (or view **All**), filter by raid logo, and sort Recent / Archived fights by date, DPS/support contribution, share %, or Combat Power.

---

## Roster & Weekly Homework

![Roster cards](docs/readme/roster.png)

*Captured with demo characters.*

- **Settings → Roster** displays your characters, Combat Power (orange sword for DPS, green cross for Support), and weekly raid checkboxes. Click any character card to jump straight to that character's **Timeline**.
- Pin up to 6 favorites, toggle homework manually if needed, and use **Edit Roster** to manage raid lists, order, and Combat Power history.
- If the ESC character-select OCR cannot read a character name, the app asks once at the top of the Roster page and remembers it automatically thereafter.

![Weekly homework](docs/readme/homework.png)

- Displays weekly raid homework directly under each card in the **ESC → Switch Character** menu, auto-checking clears (including Shadow Brawl kills) and resetting every Wednesday at 06:00 KST.

---

## In-Game Overlay Windows

Each window has multiple visual styles. The GIFs below show the same combat sequence across different styles side by side.

### Skill Slots

![Skill slot styles](docs/readme/skills.gif)

- Displays remaining cooldowns (in seconds) for Awakening, Hyper Awakening Skill (T), 8 normal skills, and Identity skills, flashing when ready.
- Cooldown styles: **Radial sweep**, **Fill** (4 directions), or **Fill + Hatch**, with optional in-game **skill icons** instead of solid color tiles.
- Charge skills keep their color with a white bar while charges remain, turning gray when empty.
- Supports **time-since-ready counters**, **hide unused slots**, and drag-to-swap slot positions in **Settings → Combat Canvas**.

### Buff Bars

![Buff bar styles](docs/readme/buffs.gif)

- Tracks remaining duration for AP Buff, Identity Buff, Hyper Awakening Skill Buff, Hyper Awakening Buff, and Brand (Bard, Artist, Paladin, Valkyrie).
- Brand has three modes: **Shown**, **Read Only** (no bar, still recorded on meter & timeline), or **Not Read** (untracked fights show `N/A` instead of `0%`).
- Attach under your skill bar or **detach** into horizontal/vertical bars anywhere on screen, with optional **hide when empty**.

### Conviction & Judgment

![Conviction & Judgment styles](docs/readme/judgment.gif)

- Tracks Conviction (3s), Judgment (6s), and the 24s internal cooldown as horizontal/vertical bars or the in-game icon.
- Reads only the buff-row icon — your in-game damage font size does not matter.

### Dark Grenade

![Dark Grenade styles](docs/readme/amsu.gif)

- Tracks Dark Grenade (20s) and Splendid Dark Grenade (25s) on all bosses, including Shadow Brawl phases.
- Choose **Bar**, **Circle**, **Number**, or **Vertical Bar**, with a configurable low-time blink alert (default 5s).

### Identity Gauge

![Identity gauge styles](docs/readme/gauge.gif)

- Per-engraving segment dividers and glow triggers (see [Supported Classes](#supported-classes)).
- Breaker includes a dedicated **Combat Resource** bar for Stamina & Shock.

### Boss HP · Shadow Brawl · HP Bar Counter

![Boss HP and Shadow Brawl](docs/readme/raid.gif)

- **Boss HP:** Compact remaining HP label beside the boss name.
- **Shadow Brawl HP:** Calculates remaining boss HP, bar count (`X 50`), and brawl damage even during phases without a standard HP bar.
- **HP Bar Counter:** Mirrors the boss bar's `xN` count in a separate resizable window with customizable per-gate alert lines, optional show-only-when-glowing, and adjustable duration (seconds or lines).
- **HP Line Bar & Memos:** In **Settings → Raid**, drag markers directly on each gate's HP bar or click an empty spot to add one. Double-click a marker to write a mechanic memo, and right-click to toggle **HP Bar Counter alerts** and **Timeline phase splits** separately.
- **Debuff Window:** Dedicated raid debuff tracker (e.g., Act 3 Mordum).

### DPS Meter

![DPS meter styles](docs/readme/meter.gif)

- Reads the **in-game Combat Analyzer** to display damage share / support contribution %, total damage, live DPS graph, skill casts/min, and buff uptime.
- Layouts: **Rows**, **Vertical Bars**, **Line Graph**, **Single Bar**, and **Party Compare**, all movable inside **Combat Canvas**.
- **Live Auto-Compare Line:** Overlays a dashed comparison curve from your chosen reference clear (Latest / Highest DPS / Selected).
- A support in an 8-player raid with no party member sharing sees buff uptime **by time** (percentage of fight time each buff was active) and can pick which buffs to display.
- Appears immediately upon entering a dungeon, showing pre-pull readiness (Combat Analyzer status, boss/difficulty, character) and clear/wipe outcomes after combat.

> [!NOTE]
> **Buff uptime accuracy:** Because the in-game Combat Analyzer updates total damage once per second, each second's damage is split evenly by buff duration. Accuracy therefore depends on **character type** and **reading speed** — ±0–2% variance on average under default reading settings, and **5% or more** on burst classes when a big hit lands in a buff start/end second (ground AoE buffs count only while standing in them). Display is capped at `90+`; raising **Buff** and **Boss HP** reading rates in **Settings → System Performance** tightens boundary accuracy at higher CPU cost.

### Party HP Window

![Party HP preview](docs/readme/support.png)

- Displays HP and shields for your other 3 party members (requires the in-game party frame to be visible).
- Color thresholds turn bars yellow/red at low HP (default 70% / 30%) and mark dead teammates with an X. Defaults to **Auto** (in-dungeon only) for supports and **Off** for DPS.

### Character Info Overlay

![Character Info Overlay](docs/readme/skill-info.png)

- Displays your character's Combat Power, recent build changes (gems, tripods, Ark Grid cores), and per-skill tripods, cooldowns, stagger, and resource costs fetched from the Lost Ark API.

### Weapon Durability Warning

- Reads the top-right **weapon (sword) durability** icon next to the minimap (ignoring the life-skill pickaxe) and shows a warning icon above your character both inside dungeons and outside (town / Stronghold).
- **Yellow (Damaged)** shows out of active combat by default (when the Combat Analyzer timer is stopped, e.g., prep phase or town; configurable to Out of Combat / Always / Off), while **Red (Broken, -90% damage)** flashes immediately even mid-fight. Disappears as soon as you repair.
- Enable under **Settings → Info Overlay → Durability** (off by default); adjust size, opacity, read rate (default 1/s), and position in **Info Canvas** or **Edit Mode**.

### Positioning & Combat Canvas

![Combat Canvas quick menu and snapping](docs/readme/canvas-quick-menu.png)

- Drag and resize all combat windows — including the **DPS Meter** — live in **Edit Mode** (`Ctrl+Shift+E`) or in **Settings → Combat Canvas**.
- **Right-click quick menus** let you tweak common per-window options without leaving the canvas or Edit Mode.
- **Snap & alignment guides** align windows cleanly (hold `Shift` to temporarily disable snap), and Combat Canvas supports **Undo / Redo** (`Ctrl+Z` / `Ctrl+Y`).
- Layouts save per class engraving with **5 Layout Profiles** (`Profile 1` starts with the author's layout below; `Profile 2` is default).

![Profile 1 layout](docs/readme/layout-profile1.png)

---

## Feature Map & Resource Check

![Feature map](docs/readme/map.png)

Settings start at the **Feature Map**: screen readers on the left, overlay windows and trackers on the right. Toggling any reader off dims everything that depends on it so you see the impact before disabling, and disabled features stop reading pixels completely. Picking a result in the settings search scrolls directly to it with a gold highlight, and disabled sections open folded.

![Resource check](docs/readme/resources.png)

- Turn on **Resource Check** to view per-feature active CPU usage, **30s / 1m / 5m / 10m** CPU (total or per-part) & GPU graphs, and frame-delay diagnostics. All metrics stay local on your PC.

## Hotkeys

| Action | Default Hotkey |
|---|---|
| Show / Hide Overlay | `Ctrl+Shift+H` |
| Edit Mode (drag & resize) | `Ctrl+Shift+E` |
| Auto-Fit | `Ctrl+Shift+D` |
| Video (Test Mode) | `Ctrl+Shift+T` |

## Supported Classes

All **30 classes** support skill cooldowns, buffs, C&J, Dark Grenade, boss HP, DPS meter, timelines, and homework. **27 classes** also support automatic class engraving detection (excluding Destroyer, Deathblade, and Breaker; Breaker is detected via Hyper Awakening Skill). Dedicated Identity Gauge & Identity Skill slots are supported for:

| Class | Engraving | Identity Gauge | Identity Slots |
|---|---|---|---|
| Gunlancer | Lone Knight | Standard bar | C |
| Gunlancer | Combat Readiness | 50% divider, glows when usable | C (dims when low) |
| Valkyrie | Knight of Light | Glows when full & C ready | Z, C (dims when low) |
| Valkyrie | Liberator | 80% divider, glows at ≥80% & Z ready | Z, C (dims when low) |
| Bard | Desperate Salvation | 4 segments, glows per full bubble | Z, C |
| Bard | True Courage | 3 segments, glows per full bubble | Z, C |
| Artist | Full Bloom / Recurrence | 3 segments, glows per full bubble | Z, C |
| Breaker | Brawl King Storm | Glows when full & Z ready; empties on Z | Z |
| Breaker | Asura's Path | Glows when full & Z ready; tracks drain after Z | Z |

Ark Grid cooldown-reset/reduction cores are supported for Gunlancer (Lone Knight / Combat Readiness) and Breaker (Asura's Path). To request another class gauge, see [docs/class-request.md](docs/class-request.md).

## Party Sharing

1. The host clicks **Start Host** under **Settings → Party Sharing** and pastes the copied join code into party chat.
2. Teammates paste the code and click **Join** (first-time devices require host approval).

Up to 8 players can share cooldowns, identity gauges, and damage share over an encrypted peer-to-peer connection (requires matching `0.34` minor version). **Note:** Joining a party exposes IP addresses between the host and party members. Automatic NAT hole punching connects without port forwarding; if CGNAT or a strict router blocks it, the app falls back to a port-forwarding code (UDP 47800). See [docs/privacy.md](docs/privacy.md).

![Party sharing UDP hole punching & security](docs/readme/party-hole-punch-en.png)

## Performance & Privacy

| State | CPU | GPU | RAM |
|---|---|---|---|
| In-game | ~1–3% | ~1–3% | ~150–200 MB |
| Game closed | <0.1% | 0% | ~150–200 MB |

*Reference values on Ryzen 7 5800X + RTX 3070. You can measure your own PC directly with the built-in **Resource Check**.*

Network access is used only for update checks, party rendezvous, and (if you provide an API key) Lost Ark Open API lookups.

## Good to Know

- Reads cooldowns only; cannot detect silence, out-of-mana, or teammates' buffs/debuffs.
- Supported displays: 1080p, 1440p, 21:9, Forced 21:9, Windowed / HUD 80–110% (4K is currently in testing).
- **Video (Test Mode)** (`Ctrl+Shift+T`) lets you test the overlay on YouTube videos or recorded raid clips before entering the game.
- Settings and fight records are stored in `%APPDATA%\GaugeOverlay` and `%LOCALAPPDATA%\GaugeOverlay`. To move to another PC, export a **Backup** under **Settings → Theme & Updates → Data**, or enable **Store in exe folder** to keep everything portable in a `data` folder beside `GaugeOverlay.exe`.
- Beta (`0.x`): features and settings may change.

## License

All rights reserved. Personal use only; copying, modifying, or redistributing without permission is not allowed. See [LICENSE](LICENSE).
