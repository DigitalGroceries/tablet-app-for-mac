# Third-party notices

OpenTabletArtist release builds may include redistributed third-party components.
This file satisfies attribution and license-awareness obligations for bundled artifacts (#386).

## Bundled in release artifacts

### Windows Ink plugin (Kuuube / VoiDPlugins)

- **License:** GPL-3.0
- **Source:** https://github.com/Kuuuube/VoiDPlugins (Windows Ink plugin)
- **Shipped as:** `BundledPlugins/WindowsInk/` (DLLs + `metadata.json`)
- **GPL note:** You may obtain source code for the GPL-licensed plugin from the upstream repository above.

### VMulti virtual pen driver package

- **Driver files (`vmulti.sys`, `vmulti.inf`, etc.):** MIT — https://github.com/djpnewton/vmulti
- **Packaged zip:** https://github.com/X9VoiD/vmulti-bin (release v1.0)
- **WDK tools in package (`devcon.exe`, `DIFxCmd.exe`, …):** Microsoft Windows Driver Kit — used under upstream packaging; redistribution terms are upstream's responsibility.
- **Shipped as:** `Bundled/VMulti.Driver.zip`

### OpenTabletDriver daemon

- **License:** LGPL-3.0 (submodule / bundled executable)
- **Source:** https://github.com/OpenTabletDriver/OpenTabletDriver

### HidSharpCore (inside the OpenTabletDriver daemon)

- **License:** Apache-2.0 (`external/HidSharpCore/LICENSE`, `NOTICE.txt`: "HIDSharp, Copyright 2010-2019 James F. Bellinger")
- **Source:** https://github.com/OpenTabletDriver/HidSharpCore at `bca4aee` (version 1.3.0), vendored in `external/HidSharpCore`
- **Modified:** yes, for #118 (macOS devices keyed by registry entry ID); see `external/HidSharpCore/VENDORED.md`

### OpenTabletArtist Dynamics plugin

- **License:** Same as OpenTabletArtist (first-party)
- **Shipped as:** `BundledPlugins/OpenTabletArtistDynamics/`

### libwacom tablet names (OpenTabletArtist/Domain/TabletFamilyNames.cs)

The product names of Wacom tablets (the Name for each ModelName in libwacom's data files) come from libwacom, https://github.com/linuxwacom/libwacom. The oldest models' names come from the Linux kernel's drivers/hid/wacom_wac.c (facts only, no code copied). libwacom licence (HPND):

```
Copyright © 2011 Red Hat, Inc.

Permission to use, copy, modify, distribute, and sell this software
and its documentation for any purpose is hereby granted without
fee, provided that the above copyright notice appear in all copies
and that both that copyright notice and this permission notice
appear in supporting documentation, and that the name of Red Hat
not be used in advertising or publicity pertaining to distribution
of the software without specific, written prior permission.  Red
Hat makes no representations about the suitability of this software
for any purpose.  It is provided "as is" without express or implied
warranty.

THE AUTHORS DISCLAIM ALL WARRANTIES WITH REGARD TO THIS SOFTWARE,
INCLUDING ALL IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS, IN
NO EVENT SHALL THE AUTHORS BE LIABLE FOR ANY SPECIAL, INDIRECT OR
CONSEQUENTIAL DAMAGES OR ANY DAMAGES WHATSOEVER RESULTING FROM LOSS
OF USE, DATA OR PROFITS, WHETHER IN AN ACTION OF CONTRACT,
NEGLIGENCE OR OTHER TORTIOUS ACTION, ARISING OUT OF OR IN
CONNECTION WITH THE USE OR PERFORMANCE OF THIS SOFTWARE.
```

## Download-only fallbacks (not redistributed by us)

When bundles are absent or fail, the app may download:

- Windows Ink plugin from the OpenTabletDriver Plugin-Repository
- VMulti package from X9VoiD/vmulti-bin on GitHub

Those downloads are fetched at runtime from upstream; OpenTabletArtist does not republish them in that path.
