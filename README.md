# Start as Anyone

A Mount & Blade II: Bannerlord mod that allows players to begin their adventure as any existing lord in the game.

![Bannerlord](https://img.shields.io/badge/Bannerlord-1.5.7-blue.svg)
![Maintenance](https://img.shields.io/badge/Maintained-yes-green.svg)
![License](https://img.shields.io/badge/License-MIT-yellow.svg)

## Description

Ever wanted to play as Rhagaea, Derthert, Corein, or any other established character in Calradia? "Start as Anyone" makes this possible by allowing you to choose from the complete list of existing lords when starting a new game.

## Features

- Start your campaign as any existing lord in the game, from the kingdoms or the minor factions
- Inherit their clan, party, gold, fiefs and relations
- Search, sort and filter the lords, and see their skills, traits, family, fiefs, friends and enemies before you choose
- Click a portrait to jump to that lord, even in another faction
- Compatible with the base game and total overhaul mods
- Fully compatible with major overhaul mods such as Victorian Era: 1860
- Seamless integration with the game's existing systems

## Requirements

- Mount & Blade II: Bannerlord 1.5.7 (for older game versions, use the matching older release of the mod)
- [Harmony](https://www.nexusmods.com/mountandblade2bannerlord/mods/2006) (required dependency)
- The War Sails DLC is supported, but not required

## Installation

### Step 1: Install Harmony

1. Download the latest version of Harmony from [Nexus Mods](https://www.nexusmods.com/mountandblade2bannerlord/mods/2006)
2. Extract the contents of the Harmony zip file to your Bannerlord's `Modules` directory
   - Typically located at: `C:\Program Files (x86)\Steam\steamapps\common\Mount & Blade II Bannerlord\Modules`
3. Ensure you have a folder structure like: `Modules\Bannerlord.Harmony\`

### Step 2: Install Start as Anyone

1. Download the latest release .zip file from the [Releases](https://github.com/kerema14/StartAsAnyone/releases) page
2. Extract the contents to your Bannerlord's `Modules` directory
3. Ensure you have a folder structure like: `Modules\StartAsAnyone\`

### Step 3: Activate the Mod

1. Launch Mount & Blade II: Bannerlord
2. Click on "Mods" from the main menu
3. Ensure both "Harmony" and "Start as Anyone" are checked
4. Click "Play"

## Usage

1. From the main menu, select "Sandbox" (existing lords are not available in the story campaign)
2. In character creation, choose "Start as an existing Hero"
3. Pick a kingdom or minor faction, then the character you want to play
4. Click "Begin", choose your difficulty settings and start your adventure

## Known Issues

- The start type in the game's start options (such as trader or king) only works for a new character, so it is skipped when you play as an existing lord
- Some quests might be affected when playing as existing characters
- Special clan abilities or unique features may behave unexpectedly in certain situations

## Compatibility

This mod has been tested with:
- Bannerlord version 1.5.7, with and without the War Sails DLC

## Translations

All of the mod's texts can be translated. Copy the `ModuleData\Languages\EN` folder in the mod and rename it, for example to `DE`. In `language_data.xml`, set the language (as the game names it, such as `Deutsch`) and the new folder name. In `strings.xml`, set the same language in the `tag` line and translate the texts.

## Support

If you encounter any issues or have suggestions, please:
1. Check the [Known Issues](#known-issues) section
2. Submit an issue on the [GitHub Issues](https://github.com/kerema14/StartAsAnyone/issues) page

## Credits

- Developed by: Kerem Adalı
- Heavyweaponsperson ([athitlae](https://github.com/athitlae) on GitHub) for the Bannerlord 1.5 port
- [S-Katagiri](https://github.com/Gedevan-Aleksizde) for making the mod translatable
- Special thanks to the Bannerlord modding community

## License

This project is licensed under the MIT License - see the LICENSE file for details.

---

*This mod is not affiliated with TaleWorlds Entertainment.*
