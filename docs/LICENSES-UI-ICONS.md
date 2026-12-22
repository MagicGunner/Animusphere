# Animusphere V1.1 UI Icons & Visual Assets License Notice

## 1. Standard UI Vector Icons — Lucide Icons (ISC License)

Standard desktop interface iconography in `src/Animusphere.Desktop/Themes/Icons.axaml`
(file actions, undo/redo, copy, delete, zoom/fit, grid, play/pause/stop, settings,
chevrons, theme sun/moon, panel toggles, export) is adapted from **Lucide Icons**
(https://lucide.dev), distributed under the **ISC License**:

```text
ISC License

Copyright (c) for portions of Lucide are held by Cole Bemis 2013-2022 as part of Feather (MIT).
All other copyright (c) for Lucide are held by Lucide Contributors 2022.

Permission to use, copy, modify, and/or distribute this software for any
purpose with or without fee is hereby granted, provided that the above
copyright notice and this permission notice appear in all copies.

THE SOFTWARE IS PROVIDED "AS IS" AND THE AUTHOR DISCLAIMS ALL WARRANTIES
WITH REGARD TO THIS SOFTWARE INCLUDING ALL IMPLIED WARRANTIES OF
MERCHANTABILITY AND FITNESS. IN NO EVENT SHALL THE AUTHOR BE LIABLE FOR
ANY SPECIAL, DIRECT, INDIRECT, OR CONSEQUENTIAL DAMAGES OR ANY DAMAGES
WHATSOEVER RESULTING FROM LOSS OF USE, DATA OR PROFITS, WHETHER IN AN
ACTION OF CONTRACT, NEGLIGENCE OR OTHER TORTIOUS ACTION, ARISING OUT OF
OR IN CONNECTION WITH THE USE OR PERFORMANCE OF THIS SOFTWARE.
```

All icons are compiled directly into the application binary as offline Avalonia
`StreamGeometry` vector paths — zero network requests and zero third-party runtime
dependencies are added.

## 2. Original Engineering & Brand Vector Icons

The Animusphere octagonal brand emblem (`Icon.AppLogo`) and domain-specific structural
engineering icons (open thin-walled section, closed octagonal tube, custom polygon
section, interactive mesh subdivision grid, strip IDs, wall thickness, centroid &
dimensions, boundary restraints, stress distribution, buckling signature curve, 3D mode
cube, camera view presets, slice plane, and direction flip) are original vector paths
authored for Animusphere.

## 3. Existing Third-Party Dependencies

No new NuGet packages or external runtimes were added in `V1.1-UI-REDESIGN`.
Existing packages (`Avalonia 12.2.1`, `Avalonia.Themes.Fluent 12.2.1`,
`Avalonia.Fonts.Inter 12.2.1`, `MathNet.Numerics 5.0.0`,
`Microsoft.Extensions.DependencyInjection 10.0.15`, `DocumentFormat.OpenXml 3.5.1`)
and their MIT / Apache-2.0 licenses remain unchanged.
