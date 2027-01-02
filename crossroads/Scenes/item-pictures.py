#!/usr/bin/env python3
"""Generates cohesive, richly shaded fantasy RPG item icons for Crossroads:
content/pictures/<thing>.svg (128x128 transparent SVGs with gradients, rim lighting,
contact shadows, metallic glints, and crisp dark outlines for readability on dark or parchment UI).
"""
from pathlib import Path

INTO = Path(__file__).resolve().parent.parent / "content" / "pictures"

DEFS = """<defs>
  <radialGradient id="gGlow" cx="50%" cy="46%" r="52%">
    <stop offset="0%" stop-color="#ffe7a3" stop-opacity=".42"/>
    <stop offset="100%" stop-color="#ffe7a3" stop-opacity="0"/>
  </radialGradient>
  <radialGradient id="gShadow" cx="50%" cy="50%" r="50%">
    <stop offset="0%" stop-color="#050608" stop-opacity=".42"/>
    <stop offset="100%" stop-color="#050608" stop-opacity="0"/>
  </radialGradient>
  <linearGradient id="gSteel" x1="0" y1="0" x2="1" y2="1">
    <stop offset="0%" stop-color="#f2f5fa"/>
    <stop offset="48%" stop-color="#adb5c2"/>
    <stop offset="100%" stop-color="#5d6572"/>
  </linearGradient>
  <linearGradient id="gBrass" x1="0" y1="0" x2="1" y2="1">
    <stop offset="0%" stop-color="#ffea9c"/>
    <stop offset="50%" stop-color="#cf9b3c"/>
    <stop offset="100%" stop-color="#785219"/>
  </linearGradient>
  <linearGradient id="gSilver" x1="0" y1="0" x2="1" y2="1">
    <stop offset="0%" stop-color="#ffffff"/>
    <stop offset="50%" stop-color="#c9cfd9"/>
    <stop offset="100%" stop-color="#6e7682"/>
  </linearGradient>
  <linearGradient id="gCopper" x1="0" y1="0" x2="1" y2="1">
    <stop offset="0%" stop-color="#f0ad82"/>
    <stop offset="50%" stop-color="#c06b35"/>
    <stop offset="100%" stop-color="#6b3414"/>
  </linearGradient>
  <linearGradient id="gWood" x1="0" y1="0" x2="1" y2="1">
    <stop offset="0%" stop-color="#b8844c"/>
    <stop offset="55%" stop-color="#7f542c"/>
    <stop offset="100%" stop-color="#482c14"/>
  </linearGradient>
  <linearGradient id="gLeather" x1="0" y1="0" x2="0" y2="1">
    <stop offset="0%" stop-color="#a87042"/>
    <stop offset="100%" stop-color="#57341b"/>
  </linearGradient>
  <linearGradient id="gCloth" x1="0" y1="0" x2="1" y2="1">
    <stop offset="0%" stop-color="#5c7fa3"/>
    <stop offset="55%" stop-color="#36506e"/>
    <stop offset="100%" stop-color="#1e2d3f"/>
  </linearGradient>
  <radialGradient id="gRed" cx="38%" cy="32%" r="65%">
    <stop offset="0%" stop-color="#f0725b"/>
    <stop offset="55%" stop-color="#b92d25"/>
    <stop offset="100%" stop-color="#69120f"/>
  </radialGradient>
  <linearGradient id="gBread" x1="0" y1="0" x2="0" y2="1">
    <stop offset="0%" stop-color="#efc178"/>
    <stop offset="55%" stop-color="#c27f35"/>
    <stop offset="100%" stop-color="#7a4618"/>
  </linearGradient>
  <radialGradient id="gFlame" cx="50%" cy="62%" r="55%">
    <stop offset="0%" stop-color="#fffde0"/>
    <stop offset="42%" stop-color="#ffd24d"/>
    <stop offset="85%" stop-color="#ea761c"/>
    <stop offset="100%" stop-color="#c73910" stop-opacity="0"/>
  </radialGradient>
  <linearGradient id="gHorn" x1="0" y1="0" x2="1" y2="1">
    <stop offset="0%" stop-color="#f3e8ce"/>
    <stop offset="60%" stop-color="#c9b489"/>
    <stop offset="100%" stop-color="#7c6848"/>
  </linearGradient>
  <linearGradient id="gSack" x1="0" y1="0" x2="1" y2="1">
    <stop offset="0%" stop-color="#f0e8d4"/>
    <stop offset="60%" stop-color="#cbbf9e"/>
    <stop offset="100%" stop-color="#8b7d5d"/>
  </linearGradient>
  <radialGradient id="gGem" cx="36%" cy="32%" r="65%">
    <stop offset="0%" stop-color="#b8f4ff"/>
    <stop offset="55%" stop-color="#3798b8"/>
    <stop offset="100%" stop-color="#17445c"/>
  </radialGradient>
  <linearGradient id="gMeat" x1="0" y1="0" x2="1" y2="1">
    <stop offset="0%" stop-color="#d64f52"/>
    <stop offset="65%" stop-color="#9e262e"/>
    <stop offset="100%" stop-color="#5c1319"/>
  </linearGradient>
</defs>"""

ICONS = {
    "apple": """
      <ellipse cx="64" cy="108" rx="34" ry="8" fill="url(#gShadow)"/>
      <path d="M64 34c-2-10 3-17 9-19" stroke="#5a381d" stroke-width="5" stroke-linecap="round" fill="none"/>
      <path d="M69 27c11-10 26-8 31 0-10 8-22 10-31 0Z" fill="#639a3e" stroke="#223815" stroke-width="2.5" stroke-linejoin="round"/>
      <path d="M64 39c-10-8-34-4-36 22-2 27 16 49 36 45 20 4 38-18 36-45-2-26-26-30-36-22Z" fill="url(#gRed)" stroke="#3b0c09" stroke-width="3.2" stroke-linejoin="round"/>
      <ellipse cx="47" cy="57" rx="8" ry="15" transform="rotate(-14 47 57)" fill="#ffd1c4" opacity=".42"/>
      <circle cx="44" cy="48" r="3" fill="#fff4f0" opacity=".8"/>
    """,
    "antlers": """
      <ellipse cx="64" cy="108" rx="40" ry="7" fill="url(#gShadow)"/>
      <path d="M52 96C36 86 20 70 12 46M30 74L18 66M23 62L36 52M18 52L12 30M26 42L24 22M76 96C92 86 108 70 116 46M98 74L110 66M105 62L92 52M110 52L116 30M102 42L104 22" fill="none" stroke="#261c11" stroke-width="10.5" stroke-linecap="round" stroke-linejoin="round"/>
      <path d="M52 96C36 86 20 70 12 46M30 74L18 66M23 62L36 52M18 52L12 30M26 42L24 22M76 96C92 86 108 70 116 46M98 74L110 66M105 62L92 52M110 52L116 30M102 42L104 22" fill="none" stroke="url(#gHorn)" stroke-width="6" stroke-linecap="round" stroke-linejoin="round"/>
      <path d="M46 88h36l-5 18H51Z" fill="url(#gWood)" stroke="#24160a" stroke-width="3" stroke-linejoin="round"/>
      <circle cx="64" cy="96" r="4.5" fill="url(#gBrass)" stroke="#2a1907" stroke-width="1.5"/>
    """,
    "berries": """
      <ellipse cx="64" cy="108" rx="34" ry="8" fill="url(#gShadow)"/>
      <path d="M64 42c4-14 14-22 25-22-3 12-10 21-25 22ZM64 42c-6-13-16-20-27-19 4 12 12 19 27 19Z" fill="#5e963d" stroke="#203814" stroke-width="2.6" stroke-linejoin="round"/>
      <path d="M64 26v18M64 44L44 64M64 44l20 20M64 44v26" stroke="#3c2614" stroke-width="3.5" stroke-linecap="round"/>
      <circle cx="44" cy="68" r="16" fill="url(#gRed)" stroke="#380812" stroke-width="3"/>
      <circle cx="84" cy="68" r="16" fill="url(#gRed)" stroke="#380812" stroke-width="3"/>
      <circle cx="64" cy="86" r="17" fill="url(#gRed)" stroke="#380812" stroke-width="3"/>
      <circle cx="64" cy="62" r="16" fill="url(#gRed)" stroke="#380812" stroke-width="3"/>
      <circle cx="39" cy="62" r="4" fill="#ffd8de" opacity=".75"/>
      <circle cx="79" cy="62" r="4" fill="#ffd8de" opacity=".75"/>
      <circle cx="59" cy="56" r="4" fill="#ffd8de" opacity=".78"/>
      <circle cx="58" cy="80" r="4.5" fill="#ffd8de" opacity=".75"/>
    """,
    "bread": """
      <ellipse cx="64" cy="96" rx="46" ry="10" fill="url(#gShadow)"/>
      <path d="M16 74c0-24 22-40 48-40s48 16 48 40c0 12-10 20-24 20H40c-14 0-24-8-24-20Z" fill="url(#gBread)" stroke="#3d210b" stroke-width="3.4" stroke-linejoin="round"/>
      <path d="M36 44c4 9 7 15 10 24M58 38c4 10 7 18 10 28M81 44c4 9 7 15 9 23" stroke="#f7dca4" stroke-width="4.2" stroke-linecap="round"/>
      <path d="M37 44c4 9 7 15 10 24M59 38c4 10 7 18 10 28M82 44c4 9 7 15 9 23" stroke="#6c3a12" stroke-width="1.8" stroke-linecap="round" opacity=".55"/>
    """,
    "coin": """
      <ellipse cx="64" cy="105" rx="42" ry="9" fill="url(#gShadow)"/>
      <ellipse cx="46" cy="88" rx="22" ry="10" fill="url(#gBrass)" stroke="#3e2708" stroke-width="3"/>
      <ellipse cx="46" cy="78" rx="22" ry="10" fill="url(#gBrass)" stroke="#3e2708" stroke-width="3"/>
      <ellipse cx="46" cy="68" rx="22" ry="10" fill="url(#gBrass)" stroke="#3e2708" stroke-width="3"/>
      <ellipse cx="78" cy="84" rx="22" ry="10" fill="url(#gBrass)" stroke="#3e2708" stroke-width="3"/>
      <circle cx="72" cy="52" r="24" fill="url(#gBrass)" stroke="#3e2708" stroke-width="3.2"/>
      <circle cx="72" cy="52" r="17" fill="none" stroke="#fff3be" stroke-width="1.8" opacity=".7"/>
      <path d="M72 40l4 8 8 4-8 4-4 8-4-8-8-4 8-4Z" fill="#fff3be" opacity=".75"/>
    """,
    "copper": """
      <ellipse cx="64" cy="104" rx="40" ry="9" fill="url(#gShadow)"/>
      <ellipse cx="52" cy="86" rx="23" ry="10" fill="url(#gCopper)" stroke="#3a1806" stroke-width="3"/>
      <ellipse cx="76" cy="78" rx="23" ry="10" fill="url(#gCopper)" stroke="#3a1806" stroke-width="3"/>
      <circle cx="58" cy="54" r="22" fill="url(#gCopper)" stroke="#3a1806" stroke-width="3.2"/>
      <circle cx="58" cy="54" r="15" fill="none" stroke="#ffd2b0" stroke-width="1.6" opacity=".65"/>
    """,
    "silver": """
      <ellipse cx="64" cy="104" rx="40" ry="9" fill="url(#gShadow)"/>
      <ellipse cx="50" cy="88" rx="22" ry="10" fill="url(#gSilver)" stroke="#262b33" stroke-width="3"/>
      <ellipse cx="50" cy="76" rx="22" ry="10" fill="url(#gSilver)" stroke="#262b33" stroke-width="3"/>
      <ellipse cx="78" cy="82" rx="22" ry="10" fill="url(#gSilver)" stroke="#262b33" stroke-width="3"/>
      <circle cx="70" cy="50" r="23" fill="url(#gSilver)" stroke="#262b33" stroke-width="3.2"/>
      <circle cx="70" cy="50" r="16" fill="none" stroke="#ffffff" stroke-width="1.8" opacity=".8"/>
    """,
    "coat": """
      <ellipse cx="64" cy="112" rx="38" ry="7" fill="url(#gShadow)"/>
      <path d="M44 22l20 9 20-9 22 18-8 24-12-4v48H42V60l-12 4-8-24 22-18Z" fill="url(#gCloth)" stroke="#111923" stroke-width="3.4" stroke-linejoin="round"/>
      <path d="M64 31v77M52 24l12 18 12-18" stroke="#111923" stroke-width="3" fill="none"/>
      <path d="M46 66h14v12H46ZM68 66h14v12H68Z" fill="#23374d" stroke="#d9a44b" stroke-width="1.8"/>
      <circle cx="58" cy="52" r="2.6" fill="#e6b85c"/>
      <circle cx="58" cy="66" r="2.6" fill="#e6b85c"/>
      <circle cx="58" cy="80" r="2.6" fill="#e6b85c"/>
    """,
    "cup": """
      <ellipse cx="64" cy="110" rx="28" ry="7" fill="url(#gShadow)"/>
      <path d="M44 102h40l-4 7H48Z" fill="url(#gSilver)" stroke="#252930" stroke-width="3" stroke-linejoin="round"/>
      <rect x="57" y="74" width="14" height="29" rx="3" fill="url(#gSilver)" stroke="#252930" stroke-width="3"/>
      <path d="M36 28h56l-5 34c-2 11-11 16-23 16s-21-5-23-16Z" fill="url(#gSilver)" stroke="#252930" stroke-width="3.2" stroke-linejoin="round"/>
      <ellipse cx="64" cy="28" rx="28" ry="8" fill="#8b2032" stroke="#252930" stroke-width="3"/>
      <path d="M44 42l4 24" stroke="#ffffff" stroke-width="3.5" stroke-linecap="round" opacity=".55"/>
    """,
    "flour": """
      <ellipse cx="64" cy="108" rx="36" ry="8" fill="url(#gShadow)"/>
      <path d="M42 26l10 10h24l10-10c-5-8-14-12-22-12s-17 4-22 12Z" fill="url(#gSack)" stroke="#443826" stroke-width="3" stroke-linejoin="round"/>
      <path d="M42 36c-14 14-20 40-12 62 4 10 18 14 34 14s30-4 34-14c8-22 2-48-12-62Z" fill="url(#gSack)" stroke="#443826" stroke-width="3.2" stroke-linejoin="round"/>
      <rect x="44" y="34" width="40" height="8" rx="4" fill="#9c6a36" stroke="#3c2612" stroke-width="2.4"/>
      <path d="M52 72c6-4 18-4 24 0" stroke="#9e8e6e" stroke-width="2.5" stroke-linecap="round" fill="none"/>
    """,
    "hide": """
      <ellipse cx="64" cy="102" rx="46" ry="9" fill="url(#gShadow)"/>
      <path d="M24 30c10-6 22-4 28 4 8-4 16-4 24 0 6-8 18-10 28-4l-10 20c4 10 4 20 0 30l12 20c-12 6-24 2-32-6-6 6-14 6-20 0-8 8-20 12-32 6l12-20c-4-10-4-20 0-30Z" fill="url(#gLeather)" stroke="#2b1709" stroke-width="3.4" stroke-linejoin="round"/>
      <path d="M64 38v50" stroke="#3c200e" stroke-width="4" stroke-linecap="round" opacity=".5"/>
      <path d="M44 50c12 4 28 4 40 0M42 74c14 4 30 4 44 0" stroke="#c99562" stroke-width="2" stroke-linecap="round" opacity=".45" fill="none"/>
    """,
    "house-key": """
      <ellipse cx="64" cy="106" rx="40" ry="7" fill="url(#gShadow)"/>
      <g transform="rotate(-38 64 64)">
        <circle cx="34" cy="64" r="19" fill="none" stroke="#22252b" stroke-width="11"/>
        <circle cx="34" cy="64" r="19" fill="none" stroke="url(#gBrass)" stroke-width="6.5"/>
        <path d="M53 64h54M89 64v16M101 64v12" stroke="#22252b" stroke-width="11" stroke-linecap="round"/>
        <path d="M53 64h54M89 64v16M101 64v12" stroke="url(#gBrass)" stroke-width="6.5" stroke-linecap="round"/>
      </g>
    """,
    "knife": """
      <ellipse cx="64" cy="106" rx="42" ry="7" fill="url(#gShadow)"/>
      <g transform="rotate(-42 64 64)">
        <path d="M18 58h30v12H18a6 6 0 0 1 0-12Z" fill="url(#gWood)" stroke="#20140a" stroke-width="3"/>
        <rect x="46" y="51" width="8" height="26" rx="3" fill="url(#gBrass)" stroke="#261909" stroke-width="2.8"/>
        <path d="M54 55h46l18 9-18 9H54Z" fill="url(#gSteel)" stroke="#1e2228" stroke-width="3" stroke-linejoin="round"/>
        <path d="M58 60h42" stroke="#ffffff" stroke-width="2" opacity=".7"/>
      </g>
    """,
    "lantern": """
      <circle cx="64" cy="68" r="46" fill="url(#gGlow)"/>
      <ellipse cx="64" cy="112" rx="30" ry="7" fill="url(#gShadow)"/>
      <path d="M48 28c0-11 7-18 16-18s16 7 16 18" fill="none" stroke="url(#gBrass)" stroke-width="5"/>
      <path d="M36 42l10-12h36l10 12Z" fill="url(#gBrass)" stroke="#2b1b06" stroke-width="3" stroke-linejoin="round"/>
      <rect x="42" y="42" width="44" height="50" rx="4" fill="#ffe588" stroke="#2b1b06" stroke-width="3.2"/>
      <ellipse cx="64" cy="69" rx="13" ry="19" fill="url(#gFlame)"/>
      <path d="M52 42v50M76 42v50" stroke="#5e3e12" stroke-width="3.5"/>
      <path d="M36 92h56l-5 14H41Z" fill="url(#gBrass)" stroke="#2b1b06" stroke-width="3" stroke-linejoin="round"/>
    """,
    "meat": """
      <ellipse cx="64" cy="102" rx="42" ry="9" fill="url(#gShadow)"/>
      <path d="M22 66c0-22 20-34 44-34 26 0 42 14 40 36-2 20-18 32-44 32-24 0-40-12-40-34Z" fill="url(#gMeat)" stroke="#38090c" stroke-width="3.4"/>
      <path d="M30 65c2-14 16-24 36-24 18 0 30 9 31 24" fill="none" stroke="#f2d6c8" stroke-width="3.5" opacity=".75"/>
      <circle cx="58" cy="68" r="11" fill="#f2e6d3" stroke="#7d5b4a" stroke-width="2.5"/>
      <circle cx="58" cy="68" r="5" fill="#d6b49d"/>
    """,
    "oil": """
      <ellipse cx="64" cy="110" rx="30" ry="7" fill="url(#gShadow)"/>
      <rect x="53" y="16" width="22" height="16" rx="4" fill="url(#gWood)" stroke="#261608" stroke-width="3"/>
      <path d="M50 32h28l-2 16c18 10 24 28 20 48-2 10-12 14-32 14s-30-4-32-14c-4-20 2-38 20-48Z" fill="url(#gBrass)" stroke="#2d1b06" stroke-width="3.2" stroke-linejoin="round"/>
      <path d="M44 68c12-5 28-5 40 0" stroke="#ffeeb3" stroke-width="3" opacity=".6" fill="none"/>
      <ellipse cx="48" cy="74" rx="5" ry="14" transform="rotate(-8 48 74)" fill="#fff8de" opacity=".45"/>
    """,
    "ring": """
      <ellipse cx="64" cy="108" rx="30" ry="7" fill="url(#gShadow)"/>
      <circle cx="64" cy="70" r="30" fill="none" stroke="#2d1c06" stroke-width="17"/>
      <circle cx="64" cy="70" r="30" fill="none" stroke="url(#gBrass)" stroke-width="11"/>
      <circle cx="64" cy="70" r="30" fill="none" stroke="#fff3be" stroke-width="2" opacity=".55"/>
      <polygon points="64,16 82,32 74,48 54,48 46,32" fill="url(#gGem)" stroke="#0f2533" stroke-width="3" stroke-linejoin="round"/>
      <polygon points="64,19 73,31 64,39 55,31" fill="#e6fbff" opacity=".6"/>
    """,
    "sword": """
      <ellipse cx="64" cy="110" rx="38" ry="7" fill="url(#gShadow)"/>
      <g transform="rotate(-45 64 64)">
        <circle cx="14" cy="64" r="9" fill="url(#gBrass)" stroke="#231708" stroke-width="2.8"/>
        <rect x="22" y="59" width="24" height="10" rx="3" fill="url(#gWood)" stroke="#20130a" stroke-width="2.8"/>
        <rect x="44" y="42" width="10" height="44" rx="4" fill="url(#gBrass)" stroke="#231708" stroke-width="2.8"/>
        <path d="M54 55h48l20 9-20 9H54Z" fill="url(#gSteel)" stroke="#1b2028" stroke-width="3" stroke-linejoin="round"/>
        <path d="M58 64h48" stroke="#535c69" stroke-width="2.4" opacity=".65"/>
        <path d="M58 59h44" stroke="#ffffff" stroke-width="1.8" opacity=".82"/>
      </g>
    """,
    "torch": """
      <circle cx="80" cy="40" r="34" fill="url(#gGlow)"/>
      <ellipse cx="64" cy="112" rx="28" ry="7" fill="url(#gShadow)"/>
      <g transform="rotate(28 64 68)">
        <rect x="57" y="46" width="14" height="62" rx="4" fill="url(#gWood)" stroke="#24160a" stroke-width="3"/>
        <path d="M50 42h28l-4 14H54Z" fill="#4f3723" stroke="#1e120a" stroke-width="2.8" stroke-linejoin="round"/>
        <path d="M64 8c14 14 20 24 14 36H50C44 32 50 22 64 8Z" fill="url(#gFlame)" stroke="#8c260a" stroke-width="2"/>
        <path d="M64 21c6 8 8 14 5 21H59c-3-7-1-13 5-21Z" fill="#fff8c4" opacity=".9"/>
      </g>
    """,
    "used-torch": """
      <ellipse cx="64" cy="110" rx="28" ry="7" fill="url(#gShadow)"/>
      <g transform="rotate(28 64 68)">
        <rect x="57" y="48" width="14" height="58" rx="4" fill="url(#gWood)" stroke="#24160a" stroke-width="3"/>
        <path d="M52 38h24l-3 16H55Z" fill="#2e2420" stroke="#130f0d" stroke-width="3" stroke-linejoin="round"/>
        <path d="M56 38c3-7 13-7 16 0" fill="#181311"/>
        <path d="M58 29c-2-5 2-9 5-13M68 31c2-5 0-9-2-12" stroke="#8f8c86" stroke-width="2.2" stroke-linecap="round" opacity=".5" fill="none"/>
      </g>
    """,
}

INTO.mkdir(exist_ok=True)
for name, body in ICONS.items():
    svg = (
        '<svg xmlns="http://www.w3.org/2000/svg" width="128" height="128" viewBox="0 0 128 128">\n'
        f"{DEFS}\n{body.strip()}\n</svg>\n"
    )
    (INTO / f"{name}.svg").write_text(svg)
print(f"Generated {len(ICONS)} painterly RPG item SVGs in {INTO}")
