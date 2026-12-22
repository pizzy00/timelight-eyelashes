# TimeLight Eyelashes [MeitouClient Only] (v0.1.9)

> **MeitouClient Only (Requires official stable MeitouClient 0.26.x through 0.43.3 (`>=0.26.0 <0.44.0`)):** [MeitouClient](https://github.com/VlcekM/MeitouClient) is the open-source Kenshi engine. This is a C# code mod and does NOT work in stock Kenshi or RE_Kenshi.
>
> **Showcase Note:** The sharper face skin detail visible in the showcase screenshots and video comes from the **TimeLight Hi-Res Characters** texture mod, shown alongside **[TimeLight Living Eyes](https://github.com/pizzy00/timelight-living-eyes)**. This mod adds the standalone 3D individual-strand eyelashes and works cleanly on both vanilla faces and hi-res character texture packs.

## Changes in v0.1.9

- Updated `gameVersion` compatibility range to `>=0.26.0 <0.44.0` for official stable **MeitouClient 0.43.3**.

## Changes in v0.1.8

- Updated `gameVersion` compatibility range to `>=0.26.0 <0.39.0` for official stable **MeitouClient 0.38.0**.

## Changes in v0.1.7

- Custom races with identically named body meshes now keep separate lashes. Characters with different head bones no longer share the same pinned lashes.
- Small changes to lash length now produce distinct meshes.
- Lash fitting uses less temporary memory and skips generated LEAF body meshes.

![TimeLight Eyelashes Before and After Swipe](docs/media/swipe.gif)

![TimeLight Eyelashes Side by Side](docs/media/side_by_side.png)

Natural, grounded 3D individual-strand eyelashes for Kenshi humanoids in **MeitouClient 0.26.x through 0.43.3**. Works standalone or paired seamlessly with **TimeLight Living Eyes** without any makeup or mascara look.

## Features
- **Natural, zero-makeup appearance:** Individual 3-segment tapered 3D hair ribbons rooted along a Catmull-Rom curve hugging each head mesh's real eyelid margin, colored to match each character's hair (warm ash-brown on blondes, chestnut on redheads, soft espresso-charcoal on dark hair, muted taupe on elders, slate-charcoal on Shek) with matte hair shading (`GlossMult = 0.04`).
- **Gender and race aware:**
  - **Human Female:** 24 delicate upper strands + 10 subtle lower wisps per eye (`68` strands/head) with a gentle natural arch.
  - **Human Male:** 15 shorter, sparser, straighter upper strands + 6 minimal lower hints per eye (`42` strands/head).
  - **Shek (Female / Male):** Subtle, rugged upper fringe only (`30` / `22` strands/head, clean lower lid), toggleable via `lashes shek on|off`.
  - **Strictly excluded (zero eyelashes):** Hivers (Worker/Beep, Prince, Soldier, Fogmen, Hive Queen), Fishmen/Gurglers, Skeletons/Robots, and Animals (filtered by race name, mesh path, and eye-socket geometry).
- **Blink and face-slider tracking.** Each strand inherits its host eyelid vertex's exact `Bones`, `Weights` (following `TimeLight Living Eyes` blinks, squints, droops, and unconscious eye closure regardless of `mods.cfg` load order), `MorphSlot` (tracking every Kenshi face slider), and `HeadHideBits` (hiding cleanly on decapitation).
- **Zero save-file footprint:** Stores nothing in saves; safe to add or remove anytime.

## Installation
1. Download `TimeLight_Eyelashes_v0.1.9.zip` (or the latest release) from [Releases](https://github.com/pizzy00/timelight-eyelashes/releases) and extract the `KlsEyelashes` folder into your Kenshi `mods/` directory, or subscribe on [Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3853873128).
2. Enable `KlsEyelashes.mod` in the MeitouClient launcher (recommended right after `KlsLivingEyes.mod`, though Harmony `Priority.Last` keeps them synced in any order).
3. Optional: copy `eyelashes_config.example.json` to `eyelashes_config.json` inside `mods/KlsEyelashes/` to customize defaults.

## Instant Kill Switch
Create an empty file named `off` inside `mods/KlsEyelashes/` to disable all Harmony patches on launch.

## DevConsole Commands
```text
lashes status
lashes on | off
lashes female on | off
lashes male on | off
lashes shek on | off
lashes scale <0.5..1.6>
```

## Beta / Work in Progress & AI Disclosure
- **Beta / WIP:** This mod is an active work in progress and there may be bugs. Please report any bugs, glitches, or compatibility issues in the official MeitouClient Modding Discord: https://discord.gg/uz6HxCxSWx
- **AI Disclosure:** Built with AI-assisted coding and tooling. Free and open source under GPL-3.0-or-later.
