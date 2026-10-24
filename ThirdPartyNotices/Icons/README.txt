CustomSkin editor icons
=======================

Drawing, canvas and project action icons: Lucide, ISC license.
Copyright (c) Lucide Contributors; see Lucide-LICENSE.txt for the full notice
and attribution inherited from Feather Icons.

Historical filled body icons (replaced by SVG line art): Delapouite, via
Game-icons.net, Creative Commons Attribution 3.0 Unported (CC BY 3.0).
https://creativecommons.org/licenses/by/3.0/
https://game-icons.net/1x1/delapouite/muscular-torso.html
https://game-icons.net/1x1/delapouite/arm.html
https://game-icons.net/1x1/delapouite/spiked-shoulder-armor.html
https://game-icons.net/1x1/delapouite/leg.html

Historical filled head icon (replaced by SVG line art): Health Icons, CC0 1.0 Universal.
https://healthicons.org/icon/filled/body/head
The upstream README expressly releases the icon artwork under CC0. Its
repository code is separately MIT licensed; both original notices are retained.

Current standalone body icons are original CustomSkin SVG line drawings,
authored specifically for the editor: a round smiling head, T-shirt,
shoulder sleeve, hand outer contour and sneaker. The hand intentionally has
no internal finger dividers or palm details. Its wrist points upward toward
the shoulder and its fingers point downward in the anatomical selector.
The sneaker has only an outer
contour and a sole line, and represents the single existing legs layer;
there are no separate left/right leg assets or layers.
The editable 32x32-viewBox sources are in tools/ui-icons/parts, with a
consistent 2.2px rounded stroke and no fill. They use no filled silhouettes
or complete-person diagram. No raster image-generation
service was used; the editable SVG paths are the source of truth.
They are rendered to transparent 64x64 textures for the game. Front/back
shoulder and arm variants are mirrored. The UI places their inward-facing
variants on the matching screen sides, independently of the editing layer
assigned to each button when the canvas is mirrored.
These original project drawings are not attributed to any third-party library.

Tool icons were recolored white and rendered to transparent 32x32 textures.
The save-and-apply icon combines Lucide save and circle-check artwork.

manifest.json records each asset's source, size and applicable attribution.
Third-party SVGs are retained under source/ at fixed repository revisions.
The historical third-party notices remain to document replaced artwork.
Rebuild with: cd tools/ui-icons; npm ci; npm run build
Rebuild only the seven body-part textures from cached local sources with:
  node tools/ui-icons/build-icons.mjs --parts-only
Node.js and the SVG renderer are developer-only dependencies, not required
by the mod or by players.
