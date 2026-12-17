BO2 -> BO3 FX Porter
====================
Pick a Black Ops 2 fastfile, tick fx, and export them ready for Black Ops 3.

What is in this folder
----------------------
  FxPorter.exe     the app (needs .NET Framework 4, which is built into Windows 10 and 11)
  Unlinker.exe     OpenAssetTools Unlinker with changes for this app (reads the BO2 fastfiles)
  raw\             files Unlinker.exe needs - keep it next to Unlinker.exe
  LICENSE.txt      OpenAssetTools license (GPL-3.0)
  source\          source code of the changes and of this app
You need your own Black Ops II and Black Ops III (with the mod tools) installed.

How to use
----------
1. Double-click FxPorter.exe.
2. Settings: Unlinker.exe (OpenAssetTools build with --asset-list and PNG output),
   BO2 zone folder (Black Ops II\zone\all), BO3 folder, output folder.
   "Also search these fastfiles": shared materials/images often live in common_zm.ff.
3. Pick a .ff, press "Load fx list". Filter by folder with the buttons, search, tick.
4. Press "Export ticked FX for BO3".
5. Copy share, texture_assets and source_data from <output>\bo3_fx_package into your BO3 folder.
   Add the lines from zone_lines.txt to your zone file.

What it writes
--------------
  share\raw\fx\...\*.efx                    the fx (runner fx included)
  texture_assets\t6\fx\*.png                 the images
  source_data\t6_fx_<category>.gdt          one GDT per fx category (zombie, vehicle, weapon, ...)
  zone_lines.txt                             fx lines for your zone file
  report_<zone>_<time>.txt                   material types used and anything to check by eye

Every export adds to the same folder and GDTs. A material or image is only written once:
if its name is already in another GDT (one of ours, or any GDT in BO3 source_data), it is reused.

Conversion rules (tested in BO3 Radiant)
----------------------------------------
- Names get the prefix (default t6_) so they never clash with other ports.
- BO2 blend srcAlpha/invSrcAlpha -> effect_lit_blend (effect_lit_blend_nocull if BO2 has cull none)
- BO2 additive (one/one, invDestColor/one) -> effect_lit_emissive_add
- levelsInputMax 255, scaleRGB 8; feather and atlas rows/columns copied from BO2.
- Additive images with no transparency get alpha from brightness (premultiply off).
- cloud elements are written as billboard sprites (BO3 tools can't draw cloud materials).
- Material and image entries are copies of stock BO3 entries read from
  source_data\black_ops_3_fx.gdt (gfx_bio_blood_spatter_lit, fxt_fx_distortion_water_droplet).

Building from source: double-click build.bat (C# compiler included with .NET Framework 4.x).
License: GPL-3.0, same as OpenAssetTools.
