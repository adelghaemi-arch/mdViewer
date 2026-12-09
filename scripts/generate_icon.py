import io
from pathlib import Path
import resvg_py
from PIL import Image

SVG = '''<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 512 512" width="512" height="512">
  <defs>
    <!-- Deep Sapphire / Royal Indigo Squircle Background -->
    <linearGradient id="bgGrad" x1="0%" y1="0%" x2="100%" y2="100%">
      <stop offset="0%" stop-color="#0f172a"/>
      <stop offset="48%" stop-color="#1e3a8a"/>
      <stop offset="100%" stop-color="#0d9488"/>
    </linearGradient>

    <!-- Subtle top highlight glow -->
    <radialGradient id="topGlow" cx="28%" cy="18%" r="65%">
      <stop offset="0%" stop-color="#38bdf8" stop-opacity="0.35"/>
      <stop offset="100%" stop-color="#0f172a" stop-opacity="0"/>
    </radialGradient>

    <!-- Warm Ivory / Clean Paper Document Gradient -->
    <linearGradient id="docGrad" x1="0%" y1="0%" x2="0%" y2="100%">
      <stop offset="0%" stop-color="#ffffff"/>
      <stop offset="100%" stop-color="#f1f5f9"/>
    </linearGradient>

    <!-- Folded corner gradient -->
    <linearGradient id="foldGrad" x1="0%" y1="100%" x2="100%" y2="0%">
      <stop offset="0%" stop-color="#cbd5e1"/>
      <stop offset="100%" stop-color="#e2e8f0"/>
    </linearGradient>

    <!-- Persian Turquoise / Emerald Accent Badge -->
    <linearGradient id="badgeGrad" x1="0%" y1="0%" x2="100%" y2="100%">
      <stop offset="0%" stop-color="#0284c7"/>
      <stop offset="50%" stop-color="#0d9488"/>
      <stop offset="100%" stop-color="#059669"/>
    </linearGradient>

    <!-- Gold / Amber RTL Accent -->
    <linearGradient id="goldGrad" x1="100%" y1="0%" x2="0%" y2="100%">
      <stop offset="0%" stop-color="#fbbf24"/>
      <stop offset="100%" stop-color="#f59e0b"/>
    </linearGradient>

    <filter id="docShadow" x="-15%" y="-12%" width="130%" height="130%">
      <feDropShadow dx="0" dy="14" stdDeviation="16" flood-color="#020617" flood-opacity="0.42"/>
    </filter>

    <filter id="badgeShadow" x="-20%" y="-20%" width="140%" height="140%">
      <feDropShadow dx="0" dy="8" stdDeviation="8" flood-color="#020617" flood-opacity="0.35"/>
    </filter>
  </defs>

  <!-- Outer Rounded App Icon Base -->
  <rect x="24" y="24" width="464" height="464" rx="108" ry="108" fill="url(#bgGrad)"/>
  <rect x="24" y="24" width="464" height="464" rx="108" ry="108" fill="url(#topGlow)"/>
  <rect x="26" y="26" width="460" height="460" rx="106" ry="106" fill="none" stroke="#ffffff" stroke-opacity="0.16" stroke-width="4"/>

  <!-- Subtle Background Secondary Page (representing Linked Markdown Documents) -->
  <g opacity="0.28" transform="translate(-26, -14) rotate(-5 256 256)">
    <rect x="122" y="86" width="268" height="340" rx="28" fill="#bae6fd"/>
  </g>

  <!-- Main Document Sheet -->
  <g filter="url(#docShadow)">
    <path d="M 132 76
             H 322
             L 392 146
             V 410
             A 28 28 0 0 1 364 438
             H 132
             A 28 28 0 0 1 104 410
             V 104
             A 28 28 0 0 1 132 76 Z"
          fill="url(#docGrad)"/>
    <!-- Folded Top-Right Corner -->
    <path d="M 322 76 V 124 A 22 22 0 0 0 344 146 H 392 Z" fill="url(#foldGrad)"/>
  </g>

  <!-- RTL Heading Indicator & Lines (Right-aligned inside document!) -->
  <!-- Gold RTL pilcrow/accent bar on the right margin -->
  <rect x="352" y="168" width="10" height="58" rx="5" fill="url(#goldGrad)"/>

  <!-- Right-aligned Heading & Text Bars (showing clear RTL visual flow) -->
  <rect x="214" y="172" width="124" height="18" rx="9" fill="#0f172a"/>
  <rect x="164" y="204" width="174" height="12" rx="6" fill="#64748b"/>

  <!-- Mini Markdown Table Preview inside Document -->
  <g transform="translate(134, 236)">
    <rect x="0" y="0" width="228" height="68" rx="10" fill="#f8fafc" stroke="#cbd5e1" stroke-width="3"/>
    <rect x="0" y="0" width="228" height="22" rx="8" fill="#e2e8f0"/>
    <line x1="0" y1="22" x2="228" y2="22" stroke="#cbd5e1" stroke-width="2.5"/>
    <line x1="0" y1="45" x2="228" y2="45" stroke="#e2e8f0" stroke-width="2"/>
    <line x1="76" y1="0" x2="76" y2="68" stroke="#cbd5e1" stroke-width="2"/>
    <line x1="152" y1="0" x2="152" y2="68" stroke="#cbd5e1" stroke-width="2"/>
  </g>

  <!-- Floating Markdown "M↓" Badge (Bottom-Right / Center-Right) -->
  <g filter="url(#badgeShadow)">
    <rect x="172" y="324" width="256" height="132" rx="32" fill="url(#badgeGrad)" stroke="#ffffff" stroke-width="5"/>

    <!-- Official Crisp Markdown 'M' Symbol -->
    <path d="M 206 420
             V 360
             H 226
             L 248 388
             L 270 360
             H 290
             V 420
             H 271
             V 387
             L 248 415
             L 225 387
             V 420
             Z"
          fill="#ffffff"/>

    <!-- Markdown Down-Arrow Symbol -->
    <path d="M 332 358
             H 354
             V 392
             H 373
             L 343 424
             L 313 392
             H 332
             Z"
          fill="#fbbf24"/>

    <!-- Subtle Link Chain / RTL Arrow dot accent -->
    <circle cx="396" cy="364" r="8" fill="#bae6fd" opacity="0.9"/>
  </g>
</svg>
'''

out_dir = Path("/home/user/mdViewer/MdViewer/Assets")
out_dir.mkdir(parents=True, exist_ok=True)

svg_path = out_dir / "app-icon.svg"
svg_path.write_text(SVG, encoding="utf-8")

png_bytes = resvg_py.svg_to_bytes(svg_string=SVG, width=512, height=512)
base_img = Image.open(io.BytesIO(png_bytes)).convert("RGBA")

png_path = out_dir / "app-icon.png"
base_img.save(png_path, format="PNG")

# Multi-resolution Windows .ico (16, 24, 32, 48, 64, 128, 256)
ico_sizes = [(16, 16), (24, 24), (32, 32), (48, 48), (64, 64), (128, 128), (256, 256)]
ico_path = out_dir / "app.ico"
base_img.save(ico_path, format="ICO", sizes=ico_sizes)

print("Generated:", svg_path, png_path, ico_path)
print("ICO size bytes:", ico_path.stat().st_size)
