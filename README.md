# Chained Beasts Couch Online

Play **Chained Beasts** with friends on the same couch and online in one party of up to four players. Each PC runs one copy of the game and uses one Steam account. Two pairs can play from two PCs, a trio can invite a fourth player, or a pair can join two friends playing separately.

**[Download the mod from GitHub Releases](https://github.com/muhammad-sarosh/Chained-Beasts-Couch-Online/releases)** · [Installation](#installation) · [Starting a party](#starting-a-party) · [Switching devices](#switching-devices) · [Progression](#progression)

## Installation

Version **0.2.6** supports **Chained Beasts 1.2.0** (Steam build **27542405**). Everyone in the online lobby should install the same mod version, including friends playing alone.

Launch the game once through Steam, then close it before installing. Choose one installation method.

### BeastManager (Windows)

Install [BeastManager](https://github.com/muhammad-sarosh/BeastManager) first, or skip to the standalone instructions below to play without it.

1. Download [CouchOnline-0.2.6.zip](https://github.com/muhammad-sarosh/Chained-Beasts-Couch-Online/releases/download/v0.2.6/CouchOnline-0.2.6.zip). Leave the ZIP intact for import.
2. In BeastManager, confirm the Chained Beasts folder under **Settings**. Drag the ZIP into **Library** or choose **Import ZIP**.
3. Accept the loader prompt if needed. Enable **Couch Online** in your active profile and launch modded.

The manager can adopt a matching existing plugin. Back up your saves separately before installing through the manager. After the first launch, use **Configure** to edit the generated settings with the game closed.

### Standalone installer

Download [CouchOnline-0.2.6-standalone.zip](https://github.com/muhammad-sarosh/Chained-Beasts-Couch-Online/releases/download/v0.2.6/CouchOnline-0.2.6-standalone.zip) and extract it completely. This package includes both installers and works without BeastManager. The original v0.2.5 standalone ZIP was named `CouchOnline-0.2.5.zip`. Check the contents if you have an older download. GitHub's source archives contain neither installable package.

The standalone installer checks the game build and backs up existing saves in the extracted folder's `Backups` directory before installing. Keep that folder if you want to retain the backup.

#### Windows

Run **Install.cmd** from the extracted folder. When the installer confirms success, launch the game normally through Steam.

#### Linux and Steam Deck

Use the Windows version of the game through **Proton**. The installer requires **Python 3**. On Steam Deck, use Desktop Mode for installation.

1. Open a terminal in the extracted folder and run `bash Install.sh`.
2. In Steam, open **Chained Beasts → Properties → General → Launch Options** and enter the following line to load BepInEx through Proton.

   ```sh
   WINEDLLOVERRIDES="winhttp.dll=n,b" %command%
   ```

3. Launch the game through Steam.

If the installer cannot locate the game, run `bash Install.sh "/full/path/to/Chained Beasts"` with your game folder's actual path.

## Starting a party

**Hosting:** Choose **Play → Host Online Lobby**. Add couch players at the main menu or in the open lobby, then invite your online friends through Steam.

**Joining:** Add everyone on your PC at the **main menu** before accepting the Steam invitation or choosing **Join Online**. Wait for the player count to update. Your group joins together, so the host needs enough free slots for everyone on your PC.

| Local setup | How to add a player |
| --- | --- |
| P1 uses keyboard and mouse | Press **Start** on the guest's controller. |
| P1 uses a controller | Press **Start** on another controller, or **F2** to add a keyboard and mouse guest. |
| Three local players | Add each guest separately. Only one player can use the keyboard and mouse. |

At the main menu, press the same join button again to remove that guest. Each PC's camera follows its own local players.

## Switching devices

During a mixed session, you can move a player to another device without leaving the run.

1. Press **F3** to open the device picker.
2. Press **1–4** to select the player on your PC. Use the local player number even if your party joined another host.
3. Press **F2** for keyboard and mouse, or press both bumpers together (**LB + RB** or **L1 + R1**) on the desired controller.

Choosing a device another local player is using swaps their controls. Each player keeps their character. Press **F3** again to cancel.

If a controller disconnects, reconnect it and follow the on-screen prompt. If several controllers disconnect, press **Start** on the controller you want for each displayed player in turn.

## Progression

Couch guests use the local account's unlocked beasts and tattoos. By default, only **P1 on each PC** earns end-of-run beast XP in mixed online sessions.

To let couch guests earn beast XP for that same account, close the game and edit `BepInEx/config/chainedbeasts.couchonline.cfg` in the game folder. Set the following option and relaunch.

```ini
[Progression]
ShareBeastXP = true
```

Set it back to `false` for P1-only XP. Each PC chooses independently. This setting applies to beast XP only. Glory and offline couch co-op follow the game's usual rules.

## Afflictions and checkpoints

- **Afflictions:** If any PC has a couch guest, the mod filters the game's 23 couch-incompatible injuries for the entire party, including shared doctor potions. When everyone plays on separate PCs, normal injury rules apply.
- **Resuming a run:** Recreate the party and use the game's checkpoint restore option. A three-player checkpoint was tested with two players on the host PC and one remote player. Restoring with a different host or party composition remains unverified.

## Packaging a release

From the project root, run `./Build.ps1` in PowerShell, then `python Package.py`. The build expects the local Roslyn compiler in `tasks/netcore/bincore` and BepInEx runtime and interop references in `Smoke`. These dependencies are excluded from Git.

- Publish `dist/CouchOnline-<version>.zip` as the BeastManager asset. Its filename must match the GitHub update pattern in `mod.json`.
- Run `python Package.py --standalone` to also build `dist/CouchOnline-<version>-standalone.zip` with the loader and installers.
- Keep the version in `mod.json` and the plugin version in `Plugin.cs` in sync. Tag the release `v<version>`.

## Troubleshooting

- **F2 does nothing:** Connect a controller for P1 first. If you're joining someone else's lobby, register the keyboard guest at the main menu before joining.
- **The mod doesn't load:** Check `BepInEx/LogOutput.log` in the game folder for `Couch Online 0.2.6 active`. On Proton, check the game's launch options.
- **Installation stops on a conflicting file:** Keep the existing file and note its path. Include it when [reporting the issue](https://github.com/muhammad-sarosh/Chained-Beasts-Couch-Online/issues), along with your platform, game and mod versions, party setup, and relevant log lines. Remove any personal information before posting.

Chained Beasts Couch Online is an unofficial community mod built with BepInEx and Harmony.
