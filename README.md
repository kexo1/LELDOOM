<div align="center">

# LELDOOM
### Fast-paced arena-style FPS game

Pickup 5 different permanent abilities every wave

![Abilities](readmeFiles/abilities.gif)

Action gameplay with a smooth movement system

![Gameplay](readmeFiles/action_gameplay.gif)

Find beers for temporary boosts

![Pickables](readmeFiles/pickables.gif)

</div>

## Features
- Fast movement with bunny-hop and slope sliding mechanics
- 5 permanent global upgrades to choose from between waves
- 6 distinct animated weapons (including a multi-pellet shotgun and a hidden weapon) with recoil, muzzle flash, spark impacts
- 4 detailed locations with temporary beer power-up spawns
- 3 unique enemies (`Mago`, flanking `Runner`, `Rambo`) that scale in difficulty across waves
- 15 waves — unlock a new weapon every 3 waves

## Tech Stack
- **Engine:** Unity 6.7 LTS (`6000.7`) — Universal Render Pipeline (URP 17.7, Forward+), Linear Color Space, Direct3D 11
- **Rendering:** GPU Resident Drawer, GPU Occlusion Culling, Auto Mesh LODs, Hardware Instancing & PSX Texture Atlasing

## Download
- Download from [Itch.io](https://kexo1.itch.io/leldoom)
- Or clone the repository locally:  
  `https://github.com/kexo1/LELDOOM.git`

## More about this game

> [!NOTE]
> This game is a simple project of mine; it will never be released on any gaming platform.

- I made this game as my final school-year work, learning the basics of Unity and C# by myself.
- Developing this game took approximately half a year.
- You can view my Trello board [here](https://trello.com/b/rUmtAu4S/leldoom).
- If you find any problem, solution, or need help with something, message me on Discord: `_kexo`

## Reworks & Optimizations

> [!NOTE]
> The latest reworks and optimizations in version 1.1 were done with AI assistance; overall, the game stayed visually and functionally the same as older versions.

- Migrated weapons to `WeaponData` ScriptableObjects with Unity animations and pooled bullet impacts/decals
- Merged movement & sliding into one FPS-independent `PlayerMovement` controller with improved slope, ceiling, and bunny-hop handling
- Refactored enemy AI into `EnemyStateManager` with staggered sensing, flanking melee behavior, and stable colliders
- Switched to the Unity Input System, JSON settings saving, and a unified Options menu
- Upgraded to Unity 6.7 LTS URP (Forward+, Linear, DX11) with GPU Resident Drawer, GPU Occlusion Culling, Auto Mesh LODs, instanced terrain trees, PSX static prop batching, unified wind/fog/rain weather systems, F1 Dev Console, object pooling, and automated shader stripping

## Credits
- [ScreamingBrainStudios](https://screamingbrainstudios.itch.io/) – old-school textures
- [Elbolilloduro](https://elbolilloduro.itch.io/) – PSX-style models
- [GGBotNet](https://ggbot.net/) – PSX-style cars
- [TheRealSwirls](https://therealswirls.itch.io/) – PSX horror music
- [Doctor_sci3nce](https://doctor-sci3nce.itch.io/) – PSX-style ammo and weapons
- [obliviist](https://obliviist.itch.io/) – Capybara model :3
- [Wildenza](https://wildenza.itch.io/) – PSX Malorian gun model
- [mextie](https://mextie.itch.io/) – Glock model
- [Kamelionn](https://kamelionn.itch.io/) – PSX-style Tommy Gun and MG3 models
- [forst](https://assetstore.unity.com/publishers/408) – Detailed tree models
- [Staggart Creations](https://assetstore.unity.com/publishers/15580) – Stylized grass shader
- [ATOMICU3D](https://assetstore.unity.com/publishers/13222) – Towers pack
- [onemansymphony](https://onemansymphony.bandcamp.com/music) – DOOM-like soundtrack

Thanks to **DDuck** for helping fix several issues during development.
