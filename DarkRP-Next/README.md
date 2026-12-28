# DarkRP Next

A city roleplay gamemode framework for [s&box](https://sbox.game), written in C# on top of Facepunch's Sandbox gamemode.

**Work in progress.** Expect bugs and unfinished parts. Saved data may not carry over between versions.

## What is in it

Jobs, businesses and stores (run by players or NPCs), cash and bank with ATMs, buildings, rooms and doors, police and laws,
elections and a city budget, parties and shared build permissions, food, water and stamina, prop protection, and its own
menus and HUD.

Offline tests are in `ServerTests/`. They do not replace playing it: much has had little testing with several real players.

## Requirements

- s&box. Development and testing use a local build of Facepunch's `master` branch; it has not been checked against the
  released editor or dedicated server.
- The default map is `thieves.rpdowntown3t`, downloaded by s&box. The map is not part of this repository.

## Try it

Clone the repository and go into its folder:

```powershell
git clone https://github.com/ZSG-Studios/DarkRP-Next.git
```

```powershell
cd DarkRP-Next
```

The repository does not carry Sandbox's files or Buildkit's tools. One command fetches them, at the
versions `Tools/Sandbox/sandbox.lock` and `addons.lock` name, and checks every file (needs git, s&box and the internet). It keeps the
Sandbox download in a `SandboxBase` folder beside the clone:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Sandbox/Setup.ps1
```

Code comes from Facepunch's and Buildkit's public repositories; images, sounds, fonts and models from your s&box
install, else from Facepunch's public download. It stops with a message if a file cannot be found.

Then open `darkrp_next.sbproj` in the s&box editor, let it compile the assets, and press Play. It is meant to be played on a
dedicated server.

## Host a server

See [Docs/Release/Hosting.md](Docs/Release/Hosting.md). Settings for server owners are in [Docs/Configuration](Docs/Configuration).

## Not in this copy

- The `SandboxCore` test suite and one two-player test scenario.
- Sandbox and Buildkit's tools. They are separate projects; `Setup.ps1` above fetches them.
- Internal working notes, the downtown map's survey among them. Some documents still link to them.

## Licence

MIT for DarkRP Next's own work, see [LICENSE](LICENSE). Third-party parts keep their own licences, see [NOTICE.md](NOTICE.md).
