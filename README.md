<p align="center">
  <img src="logo.png" alt="FX Porter logo" width="140">
</p>

<h1 align="center">BO2 → BO3 FX Porter</h1>
<p align="center"><b>by MrLednor</b></p>

<p align="center">
Pick a Black Ops II fastfile, tick the effects you want, and export them ready for the Black Ops III Mod Tools:<br>
<code>.efx</code> files, their images, the GDTs and your zone lines, all in one go.
</p>

---

## Download

Get **FxPorter.zip** from the [Releases](../../releases) page, unzip it anywhere, and double-click `FxPorter.exe`.

**You need:**
- Windows 10 or 11 (.NET Framework 4 is already part of Windows)
- Your own copy of **Black Ops II**
- **Black Ops III** with the **Mod Tools** installed

## What it does

- Reads a BO2 fastfile and lists every effect in it. Filter by folder, search by name, and tick what you want.
- Exports the ticked effects for BO3:

| What | Where |
|---|---|
| the effects (runner effects included) | `share\raw\fx\...\*.efx` |
| their images | `texture_assets\t6\fx\*.png` |
| one GDT per effect category (zombie, vehicle, weapon ...) | `source_data\t6_fx_<category>.gdt` |
| the lines for your zone file | `zone_lines.txt` |
| a report: material types used, and anything to check by eye | `report_<zone>_<time>.txt` |

- **FX Editor**: open and edit `.efx` files inside the app.
- **View exported FX**: see what you have already exported.
- Every export adds to the same folder and GDTs. A material or image is only written once. If its name is already in one of the app's GDTs or in any GDT in your BO3 `source_data`, it is reused.

## How to use

1. Double-click `FxPorter.exe`.
2. Open **Settings** and set:
   - your BO2 zone folder (`Black Ops II\zone\all`)
   - your BO3 folder
   - an output folder
   - optionally, **Also search these fastfiles**: shared materials and images are often in `common_zm.ff`.
3. Pick a fastfile and press **Load fx list**.
4. Tick the effects you want, then press **Export ticked FX for BO3**.
5. Copy `share`, `texture_assets` and `source_data` from `<output>\bo3_fx_package` into your BO3 folder.
6. Add the lines from `zone_lines.txt` to your map's zone file.

## How effects are converted

These rules were tested in BO3 Radiant.

- Every name gets a prefix (`t6_` by default), so ports never clash with stock BO3 assets or with each other.
- BO2 blend materials (`srcAlpha` / `invSrcAlpha`) become `effect_lit_blend`, or `effect_lit_blend_nocull` where BO2 has cull none.
- BO2 additive materials (`one` / `one`, `invDestColor` / `one`) become `effect_lit_emissive_add`.
- `levelsInputMax` is set to 255 and `scaleRGB` to 8. Feather and atlas rows and columns are copied from BO2.
- Additive images with no transparency get their alpha from their brightness (premultiply off).
- Cloud elements are written as billboard sprites, because the BO3 tools can't draw cloud materials.
- Material and image entries are copies of stock BO3 entries from `source_data\black_ops_3_fx.gdt`.
- Child effects are exported too: runners, and the effects an element starts on impact, on death or by emission (`fxOnImpact`, `fxOnDeath`, `emission`), however deep they go.
- A material with no colour map uses its first texture as the colour, and the report says so, so check those by eye.
- Effects that draw a model (model elements) are listed in the report. Those models must be in BO3 as xmodels too.

## Changes

**17 Dec 2026** (source only - the download is still v1.0 until the next release)
- Child effects (`fxOnImpact`, `fxOnDeath`, `emission`) are now exported with their parent. Before, BO3's linker stopped with "Effect '...' not found".
- Materials with no colour map (some BO2 lens flares) are now converted using their first texture, instead of being skipped.
- The report lists the models that effects draw.

## Building from source

- **The app:** double-click `build.bat` (it uses the C# compiler that comes with .NET Framework 4.x). `make_release.bat` makes `release\FxPorter.zip`.
- **Unlinker.exe:** this is [OpenAssetTools](https://github.com/Laupetin/OpenAssetTools) with changes for this app (FX dumping to BO3 `.efx`, PNG output, and an asset list). Every changed or added file is in `source/OpenAssetTools`, in the same folders as in OpenAssetTools. `BASE_COMMIT.txt` names the OpenAssetTools commit they were made on. To build it:
  1. Get OpenAssetTools at that commit.
  2. Copy these files over it.
  3. Run `generate.bat` and build Release x64.

## Credits

- **MrLednor**: FX Porter and the changes to OpenAssetTools.
- **[OpenAssetTools](https://github.com/Laupetin/OpenAssetTools)** by Laupetin and contributors: reading the BO2 fastfiles (Unlinker).

## License

GPL-3.0, the same as OpenAssetTools. See [LICENSE](LICENSE).

This tool is for modding games you own. Call of Duty, Black Ops II and Black Ops III are trademarks of Activision. This project is not made by or connected to Activision or Treyarch.

## Support

Found a problem? Open an [issue](../../issues) and include the `report_*.txt` from your export.

If the tool helped you: [buy me a coffee](https://paypal.me/MRlednorThankyou) · [mrlednor.wixsite.com/mrlednor](https://mrlednor.wixsite.com/mrlednor)
