# 🤖 MechBaby

**RimWorld 1.6** mod — Mechanoids can now gestate and give birth to hybrid offspring!

![RimWorld 1.6](https://img.shields.io/badge/RimWorld-1.6-blue)
![License](https://img.shields.io/badge/License-MIT-green)

---

## About

MechBaby introduces a mechanoid reproduction system to RimWorld. Through a series of interactions and biological procedures, colonists and mechanoids can produce hybrid offspring.

## Features

- **Mechanoid Gestation** — Mechanoids with the gestation extension can carry and develop offspring over time
- **Lovin' Interaction** — Special interaction between colonists and compatible mechanoids
- **Ovulation Tracking** — MapComponent tracks mechanoid reproductive cycles
- **Sperm Extraction** — Surgical recipe to extract biological material for the process
- **Baby Extraction** — Dedicated job for safely delivering the newborn
- **Womb Tier System** — Tiered extensions for different mechanoid gestation capabilities
- **Linked Pawn Hediff** — Tracks the biological parent throughout the gestation process
- **Runtime Injection** — Dynamically injects gestation capability into compatible mechanoid ThingDefs at startup

## Installation

1. Download the latest version from [Releases](https://github.com/GamGis/rimworld/releases)
2. Extract to your RimWorld Mods folder
3. Enable the mod in-game

## Requirements

- RimWorld 1.6
- Biotech DLC (recommended)

## Building from Source

```bash
dotnet build MechBaby.csproj
```

Requires references to `Assembly-CSharp.dll` and `UnityEngine.CoreModule.dll`.

## License

[MIT License](LICENSE)
