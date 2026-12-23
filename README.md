# Alternative Outfits

Version 1.4.0 for Silverpine 1.7.3, BepInEx 5 and Modding Tools 1.9.3 or newer.
Parallel Definition Loader and CharacterTextLimits are optional.

Version 1.4.0 lets you copy the original public and private descriptions from an NPC linked to the outfit's player character. Existing outfits and assignments work without conversion.

## Create or edit an outfit

1. Open New Game and select a saved custom player character. For a new character, save the base character first.
2. Select **Edit Custom**. Open **Alternative Outfits** above the editor and select **Create New** or the name of an outfit to edit. When there are no outfits, the only entry is **Create New**.
3. Name the outfit. Click any picture to choose a PNG. **Use base** clears that override. The preview shows the inherited art for each empty slot. To generate all four movement sprites from a model, choose **Import GLB**.
4. Use **Set offset** to adjust portrait scale and placement. **Reset** follows the base character's placement again.
5. Leave **Expressions on** to inherit compatible base expressions. **Edit expressions** edits only this outfit's overrides. Reuse a base expression name to replace it, or use a new name to add one. Silverpine matches names after the last underscore. A face must be the same width as the portrait and no taller. **Expressions off** suppresses both inherited and custom faces and retains your images for later.
6. Open **Descriptions** to customize text for the player or NPCs using this outfit. Select **Apply to draft** to return to the outfit editor.
7. **Save** keeps the current assignment. **Save and wear** sets this outfit as the character's default. **Cancel** discards the draft. Click **Delete** twice to remove an existing outfit and its assignments.

The outfit editor returns to the base character editor. You can use **Back** without resaving the character. The quick dropdown above character selection lets you change the default or create a new outfit. It previews the default before entering the world.

## Rotate a GLB

Choose **Import GLB** to enable **Left** and **Right** directly below it. Each click turns the character 90° around its vertical axis and updates all four movement sprites using Silverpine's renderer and default alpha cutoff. The angle appears beside **Rotate GLB**. Four turns in either direction bring the character back to its starting orientation.

Finish rotating before replacing individual directions with PNGs. Each turn replaces all four directions and leaves other artwork untouched. A second GLB imported in the same draft uses the current angle. The outfit SILC stores the rendered sprites, so you can share or wear it without the model. To rotate it again after reopening the editor, import the GLB again.

## Import an outfit

1. Open **Modding Tools → Alternative Outfits** at the title screen or **Mods → Alternative Outfits** during play. Choose **Import outfit**.
2. Select a SILC in **Downloads**, browse from **Game folder**, or paste a file or folder path and select **Go**. **Imports** opens the optional `AlternativeOutfits/Imports/` folder in your game profile.
3. Check the outfit and character names in the preview, then select **Import**. The importer copies the file, opens the matching character's wardrobe and leaves the source file intact. Select the outfit as the default or add a rule to wear it.

For example, if you have FoxA selected and the file belongs to FoxB, the preview shows FoxB and the outfit goes to FoxB. Changing the filename cannot change the owner. Install the matching base player-character SILC first. If the owner is missing, the importer stops. Existing outfit IDs and duplicate names are protected against overwrites. Each import leaves your default and season and weather rules intact.

## Character descriptions

| Field | Native limit | How Silverpine uses it |
| --- | ---: | --- |
| Player physical description | 400 | Describes the player to NPCs. Leave blank to use the player SILC. |
| Public NPC description | 400 | Describes an NPC to other NPCs. |
| Private NPC description | 600 | Describes the NPC in its own AI context. |

The player field is independent. It has no required variables. The game expands `%SEX%`, `%HE%`, `%HIM%` and `%HIS%`. NPC names and species come from the individual NPC and are unavailable as player variables.

In **Descriptions**, choose **Copy from NPC** to fill both NPC fields from a saved NPC definition. If several NPCs use this player-character SILC, select a name from the list. A single match copies immediately. The list includes disabled NPCs and overrides with both descriptions saved. If no matching NPC has both fields, your text stays as it is.

Copying keeps the original variables and leaves the player field and source NPC untouched. Edit the copied text, then choose **Apply to draft** and save the outfit. **Cancel** discards the copy. Every NPC wearing the outfit uses the saved pair with its own name, sex and species. Later changes to the source NPC do not update the copy.

Leave **both NPC fields blank** to keep each NPC's existing descriptions. To override them, write a complete physical description in each field. Both must include `%NAME%`, `%SEX%` and `%SPECIES%` in uppercase. You may also use `%HE%`, `%HIM%`, `%HIS%` and `%PLAYER_NAME%`. For example, the public description could be `%NAME% is a %SEX% %SPECIES% wearing a blue scarf.` The private version could add a detail the NPC alone knows. The two fields are separate, so include any shared details in both.

**Use base for all** clears the three fields. **Cancel** in this panel discards just the text edits. You can save an outfit with only text and inherit all the artwork. Manual and automatic outfit switches update the descriptions with the sprites.

The fields use Silverpine's character filter. With CharacterTextLimits active, the counters turn red beyond the original limits and longer descriptions can be saved. The required NPC variables still apply. When opening a longer outfit without that plugin, shorten the text or re-enable CharacterTextLimits before resaving.

## Choose outfits and set rules

Open **Modding Tools → Alternative Outfits** on the title screen or **Mods → Alternative Outfits** in the in-game pause menu. Search for a player-character SILC. Settings apply immediately across saves to the player and all enabled custom or overridden NPCs using that SILC. Choices follow the SILC's original name, even if the player uses a different in-game name.

- With **Automatic on**, a matching weather rule wins, followed by the season rule, then the default.
- **Inherit** skips a rule. **Base** explicitly selects the original character, even if a lower-priority rule assigns an outfit.
- **Automatic off** always uses the default and preserves the rules. Turn it off to wear a particular outfit regardless of conditions.
- All changes, including manual selections, wait for an open dialogue to finish before replacing its art. The live menu shows the current outfit for characters in use and the matching selection for other characters.

## Files and loading

The game profile contains an `AlternativeOutfits/PlayerCharacter_<name>/` directory per customized character. Each `Outfit_<outfit name>_<id>.silc` contains one outfit, its embedded PNGs, optional descriptions and the original character name. Share just this file for a single outfit. Keep outfit files outside the game's Definitions folder.

When you open a wardrobe, older `Outfit_<id>.silc` files automatically receive readable filenames. Renaming an outfit in the editor updates its filename. Characters Windows disallows in filenames are replaced by underscores on disk. The outfit's display name and stable ID stay intact. `selection.json` holds the default and rules by ID. Copy the whole character directory to transfer both outfits and settings.

The mod writes the game's SILC envelope with a private outfit payload. It never saves the base definition or adds entries to the vanilla roster. Outfits containing descriptions require Alternative Outfits 1.1.0 or newer. Art-only outfits retain the original format. Listing outfits reads the headers only. The character selector loads the selected preview. Active NPCs load movement sprites and descriptions first and request portrait and expression art for dialogue. Characters sharing the same outfit reuse its loaded images. Large images are released on the native final release. These steps work with or without Parallel Definition Loader.

## Installation and removal

With the game closed, place `AlternativeOutfits.dll` in `BepInEx/plugins/AlternativeOutfits/`. Keep the existing shared Modding Tools installation. Removing the plugin restores normal game behavior and leaves saved outfits available for reinstalling.

## Build and isolated checks

Build with `dotnet build "Plugin Development/AlternativeOutfits/AlternativeOutfits.csproj" -c Release` from the game root. Install only the release DLL. The test project and isolation patcher are exclusively for disposable game copies.

Build `Tests/RuntimeChecks.csproj` in Release, run `Tests/Prepare-IsolatedGame.ps1` with or without `-ParallelLoader`, then run `Tests/Run-Checks.ps1 -Instance AltOutfits-xxxxxxxxxx` with the generated artifact directory name. The runner uses the game's bundled example character, a separate profile and disabled inference. It checks editing, native archive compatibility, large rosters, failure recovery, shared NPC artwork, dialogue loading and release, rule precedence, live selection, save reloads and returning to the main menu. When `preview.glb` is available at the game root the runner also tests left and right rotation, texture cleanup and reopening the rotated artwork without its GLB. Run twice to exercise persistence across launches.

Use the optional `-CharacterTextLimits` switch on the preparation script to test advisory counters and longer descriptions. The checks cover the native filters, NPC variables, public and private contexts, copying from one or more linked NPCs, cancellation and restoring the original descriptions. Import checks exercise mismatched selections, changed or incomplete source files, missing owners, duplicate protection, legacy filenames and rename recovery. Results appear in the isolated copy's `report.txt`. The test deliberately supplies one malformed header and temporarily removes one NPC outfit. These cases produce two expected warnings. The measured times cover the synchronous save and menu-opening calls and exclude rendering the next frame.
