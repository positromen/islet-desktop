"""Builds Assets/Fonts/IsletIcons.ttf: Google's Material Symbols Rounded (Apache 2.0), filled,
weight 400, cut down to the icons Islet draws and mapped onto the Segoe Fluent code points Islet
already uses. The island's views keep their glyph strings and only change the font family
("Islet Icons, Segoe Fluent Icons"), so anything not mapped here still falls back to Segoe.

Usage: python -E -P scripts/make-icon-font.py <source.ttf> <.codepoints> <out.ttf>
The source is either the full variable font from github.com/google/material-design-icons, or
(much smaller) the static cut Google Fonts serves for
fonts.googleapis.com/css2?family=Material+Symbols+Rounded:opsz,wght,FILL,GRAD@24,400,1,0&icon_names=<the names below, sorted>

Needs fontTools. Changes from the original font: instanced (FILL 1, wght 400, GRAD 0, opsz 24),
subset, ligatures dropped, cmap remapped, renamed to "Islet Icons".
"""

import sys

from fontTools import subset
from fontTools.ttLib import TTFont
from fontTools.varLib import instancer

# Segoe Fluent code point -> Material Symbols icon name (the prototype's icon where it has one).
MAP = {
    0xE73E: "check",
    0xE783: "priority_high",
    0xE7BA: "warning",
    0xE895: "sync",
    0xE9CE: "help",
    0xE8FD: "checklist",
    0xE99A: "smart_toy",
    0xE8D6: "music_note",
    0xE892: "skip_previous",
    0xE893: "skip_next",
    0xE769: "pause",
    0xE768: "play_arrow",
    0xE70D: "expand_more",
    0xE74F: "volume_off",
    0xE993: "volume_mute",
    0xE994: "volume_down",
    0xE995: "volume_up",
    0xE767: "volume_up",
    0xE7F3: "speaker",
    0xE7F6: "headphones",
    0xE701: "wifi",
    0xEB5E: "wifi_off",
    0xE702: "bluetooth",
    0xEC54: "mic_off",
    0xE720: "mic",
    0xE708: "do_not_disturb_on",
    0xEBB5: "energy_savings_leaf",
    0xE706: "light_mode",
    0xEC8A: "brightness_low",
    0xE9E9: "tune",
    0xE772: "devices",
    0xE88E: "usb",
    0xE72B: "arrow_back",
    0xE713: "toggle_on",
    0xE9D9: "monitoring",
    0xE787: "calendar_month",
    0xE76B: "chevron_left",
    0xE76C: "chevron_right",
    0xE76E: "mood",
    # Clipboard history (M8).
    0xE8C8: "content_copy",
    0xE71B: "link",
    0xEB9F: "image",
    0xE8B7: "folder",
    0xE718: "keep",
    0xE790: "palette",
    # isletctl notify --icon names and other banners.
    0xEA8F: "notifications",
    0xE946: "info",
    0xEA39: "error",
    0xE90F: "build",
    0xF3B1: "rocket_launch",
    0xE715: "mail",
    0xE8BD: "chat",
    0xE823: "schedule",
    0xEB51: "favorite",
    0xE734: "star",
    0xE896: "download",
    0xE916: "timer",
    0xE950: "memory",
    0xE964: "memory_alt",
    0xE738: "remove",
    0xE710: "add",
    0xE711: "close",
    0xE83E: "battery_charging_full",
    0xE83F: "battery_full",
    # Battery0..Battery9 (U+E850..E859): tenths of charge.
    0xE850: "battery_alert",
    0xE851: "battery_1_bar",
    0xE852: "battery_2_bar",
    0xE853: "battery_2_bar",
    0xE854: "battery_3_bar",
    0xE855: "battery_4_bar",
    0xE856: "battery_4_bar",
    0xE857: "battery_5_bar",
    0xE858: "battery_5_bar",
    0xE859: "battery_6_bar",
}


def by_ligature(font: TTFont) -> dict[str, str]:
    """Icon name -> glyph, read from the ligatures (Google Fonts' icon_names cut has no code points)."""
    letters = {glyph: chr(cp) for cp, glyph in font.getBestCmap().items()}
    found = {}
    for lookup in font["GSUB"].table.LookupList.Lookup:
        for table in lookup.SubTable:
            table = getattr(table, "ExtSubTable", table)
            for first, ligatures in getattr(table, "ligatures", {}).items():
                for lig in ligatures:
                    name = "".join(letters.get(g, "?") for g in [first, *lig.Component])
                    found.setdefault(name, lig.LigGlyph)
    return found


def main(source: str, codepoints_path: str, out: str) -> None:
    font = TTFont(source)
    if "fvar" in font:
        # The full variable font from github.com/google/material-design-icons.
        names = {}
        with open(codepoints_path, encoding="utf-8") as f:
            for line in f:
                parts = line.split()
                if len(parts) == 2:
                    names[parts[0]] = int(parts[1], 16)

        font = instancer.instantiateVariableFont(font, {"FILL": 1, "wght": 400, "GRAD": 0, "opsz": 24})
        cmap = font.getBestCmap()
        glyph_for = {name: cmap[cp] for name, cp in names.items() if cp in cmap}
    else:
        # Already static and cut down (fonts.googleapis.com css2 ... FILL 1 ... &icon_names=...).
        glyph_for = by_ligature(font)

    missing = sorted({n for n in MAP.values() if n not in glyph_for})
    if missing:
        sys.exit(f"not in the source font: {', '.join(missing)}")

    options = subset.Options()
    options.layout_features = []
    options.name_IDs = ["*"]
    options.notdef_outline = True
    sub = subset.Subsetter(options)
    sub.populate(glyphs=sorted({glyph_for[n] for n in MAP.values()}))
    sub.subset(font)

    # Remap: each Segoe code point gets the Material glyph.
    mapping = {segoe: glyph_for[name] for segoe, name in MAP.items()}
    for table in font["cmap"].tables:
        if table.isUnicode():
            table.cmap = dict(mapping)

    for record in font["name"].names:
        if record.nameID in (1, 16):
            record.string = "Islet Icons"
        elif record.nameID == 4:
            record.string = "Islet Icons Regular"
        elif record.nameID == 6:
            record.string = "IsletIcons-Regular"
        elif record.nameID in (2, 17):
            record.string = "Regular"

    font.save(out)
    print(f"{out}: {len(mapping)} code points, {len(set(mapping.values()))} glyphs")


if __name__ == "__main__":
    main(*sys.argv[1:4])
