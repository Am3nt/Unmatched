# Unmatched — Digital 1v1 Tactical Board Game

![C#](https://img.shields.io/badge/Language-C%23-239120?logo=csharp)
![Firebase](https://img.shields.io/badge/Backend-Firebase%20Firestore%20%26%20RTDB-FFCA28?logo=firebase&logoColor=black)

A C# / .NET 10 desktop adaptation of the tactical 1v1 miniatures board game **Unmatched**, featuring object-oriented game rules, a state-driven combat engine, an offline AI opponent, and deterministic lockstep online multiplayer backed by Firebase.

---

## Table of Contents

- [Overview](#overview)
- [Key Features](#key-features)
- [Playable Roster & Map](#playable-roster--map)
- [Architecture](#architecture)
- [Tech Stack](#tech-stack)
- [Getting Started](#getting-started)
- [Game Modes & Controls](#game-modes--controls)
- [Project Structure](#project-structure)
- [Future Improvements](#future-improvements)

---

## Overview

In **Unmatched**, two players duel on a node-and-zone tactical board using asymmetrical heroes, sidekicks, and unique 30-card-style decks. Each turn consists of **2 actions** chosen from **Maneuver**, **Scheme**, or **Attack**, with simultaneous blind card selection during combat.

The project separates pure game rules (`Unmatched.Core`) from data loading, networking, AI, and Windows Forms rendering (`Unmatched.UI`), allowing the exact same engine to run via UI, console (`DemoGame`), bot opponent, or over the network.

---

## Key Features

- **Pure, Decoupled Game Engine (`Core`)**: Turn management, graph-based movement, zone/adjacency range checks (melee vs. ranged), hand limits, exhaustion damage, and victory conditions.
- **State-Driven Combat Resolution**: Structured combat lifecycle (`AwaitingCards` → `Revealed` → `Immediately` → `DuringCombat` → `Damage` → `AfterCombat` → `Done`) with card cancellation (*Feint*), attack boosts, post-combat movement, and hero abilities.
- **Pluggable Input Layer (`IPlayerInput`)**:
  - `UiPlayerInput` — interactive Windows Forms controls.
  - `BotPlayerInput` — built-in AI opponent using BFS shortest-path movement and tactical card selection.
  - `NetworkInputRouter` — deterministic **lockstep** multiplayer synchronization.
  - `ConsolePlayerInput` — CLI driver for quick engine testing.
- **Online Multiplayer Lobby**: Create or join private 2-player rooms using unambiguous 5-character room codes (excluding look-alikes like `0/O` and `1/I`) via Firebase Realtime Database.
- **Cloud Data & Offline Cache**: Hero stats, sidekicks, and card decks are fetched via Firebase Firestore REST API and cached locally (`%LOCALAPPDATA%\Unmatched\cards-cache.json`) for resilience.
- **Custom Interactive Desktop UI**: Custom-painted `BoardView` with reachable/target space highlights, card-art `HandView` with hover zoom preview, `CombatOverlay` for card reveals, live combat log, and discard pile inspection.

---

## Playable Roster & Map

| Hero | Combat Style | Sidekick(s) | Highlighted Mechanics |
| :--- | :--- | :--- | :--- |
| **King Arthur** | Melee | **Merlin** (Ranged) | Attack boosting (*ArthurAbility*), card draw, deck manipulation (*Lady of the Lake*, *Prophecy*), zone damage (*Restless Spirits*) |
| **Medusa** | Ranged | **Harpies** (Melee, multi-figure) | Direct zone damage (*A Momentary Glance*), heavy conditional burst (*Gaze of Stone*), opponent discard, harpy revival (*Winged Frenzy*) |

- **Arena**: **B.P.R.D. HQ** (`Data/Maps/BPRD_HQ.layout.json`) — graph-based spaces, multi-zone bitmasks, custom background artwork, and start markers (`◆1`–`◆4`).

---

## Architecture

The engine relies on **deterministic lockstep** for online matches: both clients load the exact same initial state from a shared seed (`room.Code`) and exchange only indexed player decisions (`MoveMessage`) tagged with sequential IDs (`seq`).

```text
+-------------------------------------------------------------------+
|                        Unmatched.UI (WinForms)                    |
|   TitleScreen -> Create/JoinRoom -> HeroSelect -> GameScreen      |
+---------------------------------+---------------------------------+
                                  |
                         IPlayerInput / ICombatPresenter
                                  |
         +------------------------+------------------------+
         v                        v                        v
  UiPlayerInput            BotPlayerInput         NetworkInputRouter
  (Local Player)            (Practice AI)         (Lockstep Sync)
                                                           |
                                                    IMoveChannel
                                                           v
                                               Firebase Realtime DB
+-------------------------------------------------------------------+
|                     Unmatched.Core (Game Engine)                  |
|  TurnManager | GameState | GameBoard | CombatResolver | Actions   |
+---------------------------------+---------------------------------+
                                  ^
                                  |
                     Unmatched.Data (Catalogs & Map)
                   Firestore REST + Local Cache + JSON
```

---

## Tech Stack

- **Language & Framework**: C#, `.NET 10` (`net10.0-windows`), Windows Forms
- **Cloud Databases**:
  - **Firebase Firestore** (REST API + `Google.Cloud.Firestore` `4.7.0`) — hero, sidekick, and card catalog
  - **Firebase Realtime Database** (REST API) — room lifecycle, lobby state, and lockstep move channel
- **Data Serialization**: `System.Text.Json`

---

## Getting Started

### Prerequisites

- **Windows 10 / 11** (required for `net10.0-windows` / WinForms)
- **[.NET 10 SDK](https://dotnet.microsoft.com/download)**
- Internet connection on first launch (to fetch hero/card data from Firestore and to use online rooms)

### Build & Run

1. **Clone the repository**
   ```bash
   git clone <your-repository-url>
   cd Unmatched-main
   ```

2. **Build the solution**
   ```bash
   dotnet build Unmatched/Unmatched.slnx
   ```

3. **Run the application**
   ```bash
   dotnet run --project Unmatched/Unmatched/Unmatched.csproj
   ```

> **Note:** On the first run, card data is downloaded from Firestore and stored in `%LOCALAPPDATA%\Unmatched\cards-cache.json`.

---

## Game Modes & Controls

- **Online Multiplayer (Main Menu)**:
  1. Click **Szoba létrehozása** (*Create Room*) to generate a 5-character room code, or **Csatlakozás szobához** (*Join Room*) to enter an opponent's code.
  2. Both players select their hero in the lobby.
  3. The match starts automatically once both players are ready.
- **Offline Practice Mode vs. Bot (`F10`)**:
  - Press **`F10`** at any time to immediately start a local match (**King Arthur** vs. **Medusa** controlled by `BotPlayerInput`).
- **In-Game Controls**:
  - **Prompt Bar**: Choose actions (**Manőver**, **Séma**, **Támadás**) and confirm optional steps (e.g., Boost).
  - **Board**: Hover spaces for zone/occupant details; click highlighted spaces to move or select targets.
  - **Hand**: Hover any card for a magnified preview; click legal cards to attack, defend, or play schemes.
  - **Discard Buttons**: Inspect either player's discard pile at any time.

---

## Project Structure

```text
Unmatched/
├── Unmatched.slnx                      # Visual Studio solution
└── Unmatched/
    ├── Unmatched.csproj                # Project configuration (.NET 10 WinForms)
    ├── Core/                           # UI-independent game rules & state
    │   ├── Actions/                    # ManeuverAction, SchemeAction, AttackAction
    │   ├── Battles/                    # Combat & CombatResolver (phase pipeline)
    │   ├── Board/                      # GameBoard & Space (zones, adjacency, BFS)
    │   ├── Cards/                      # Card, CardEffects, HeroAbilities, UnmatchedEffects
    │   ├── Fighters/                   # Fighter, Hero, Sidekick
    │   ├── Game/                       # GameState, TurnManager, IPlayerInput, ICombatPresenter
    │   └── Players/                    # Player (hand, draw/discard piles, fighters)
    ├── Data/                           # Firestore sources, CardCatalog cache, GameSetup, MapLayout
    │   └── Maps/                       # BPRD_HQ.json & BPRD_HQ.layout.json
    ├── Input/                          # BotPlayerInput, ConsolePlayerInput, NetworkInputRouter
    ├── Room_Generator/                 # Firebase RTDB / Firestore clients & RtdbMoveChannel
    ├── Demo/                           # Console demo (DemoGame)
    ├── UI/                             # WinForms screens, BoardView, HandView, CombatOverlay, Theme
    └── Unmatched-Character-Object/     # Card, hero, sidekick, and map artwork
```

---

## Future Improvements

- Additional playable heroes (including Medusa's hero passive ability) and arenas
- Smarter heuristic / lookahead AI for `BotPlayerInput`
- Reconnection handling and spectator mode
- Sound effects and smoother board/combat animations