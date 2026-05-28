# 🌍 MoreRaces — Species Diversity Precept

**RimWorld 1.6** mod — Adds a grooming-related precept that reflects species diversity in your colony.

![RimWorld 1.6](https://img.shields.io/badge/RimWorld-1.6-blue)
![License](https://img.shields.io/badge/License-MIT-green)

---

## About

MoreRaces adds a Species Diversity precept to RimWorld's ideology system. It dynamically injects `GroomableExtension` into races that exist in your mod list at startup, avoiding XML patch errors for missing races.

## How It Works

- Uses `[StaticConstructorOnStartup]` to scan `DefDatabase<ThingDef>` at runtime
- Only injects `GroomableExtension` into races that are actually loaded
- No XML patching = no red errors from missing mod dependencies

## Requirements

- RimWorld 1.6
- Ideology DLC

## Installation

1. Download from [Releases](https://github.com/GamGis/rimworld/releases)
2. Extract to your RimWorld Mods folder
3. Enable the mod in-game (load after Ideology)

## Building from Source

```bash
dotnet build MoreRaces.csproj
```

## Known Issues

- Precept `ShouldHaveThought` debug logging is in progress — precept mood effect may not trigger correctly in all cases

## License

[MIT License](LICENSE)
