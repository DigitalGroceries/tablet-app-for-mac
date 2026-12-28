# Tablet App for Mac

> **UNDER CONSTRUCTION**

A free tablet app for Mac: settings for your Wacom drawing tablet (tested by users with Intuos3, Intuos4, Intuos5, Intuos Pro, Intuos and Bamboo tablets) on macOS with Apple silicon. A free alternative to the Wacom driver for Mac, built on OpenTabletDriver.

## [⬇ Download for Mac](https://github.com/DigitalGroceries/tablet-app-for-mac/releases/latest/download/Tablet-App-for-Mac.dmg)

**Permissions:** the two macOS permissions (Input Monitoring and Accessibility, called Device Control and Data Access on macOS 27) are asked for only at the first installation. From Version 18 on, updates keep them. Updating from Version 17 or older: once, remove the old Tablet App for Mac entries with **−** in both lists, add the app with **+** and switch it on.

1. Open the downloaded file, **Tablet-App-for-Mac.dmg**.
2. Drag **Tablet App for Mac** onto the **Applications** folder.
3. Open the app from Applications. If your Mac warns you, right-click the app and choose **Open**. If there is no Open button, go to **System Settings › Privacy & Security**, scroll down and click **Open Anyway**.

When the app asks, allow **Input Monitoring** and **Device Control and Data Access** (called **Accessibility** before macOS 27) so it can read your pen.

> [!CAUTION]
> **On macOS 27.3 and newer**, the permission that lets the pen move the pointer moved to **System Settings › Privacy & Security › System & App Protection Override**. When you add Tablet App for Mac there, macOS asks which apps it may control:
>
> 1. Click **Override System Protections**, not the blue **Choose Apps**. With Choose Apps, the pen moves the pointer only in the apps you pick.
>
>    ![The "Choose Apps for Tablet App for Mac to Control" message, with the Override System Protections, Cancel and Choose Apps buttons](https://digitalgroceries.github.io/tablet-app-for-mac/assets/manual/setup-27-3-1-choose-apps.png)
>
> 2. macOS then lists what an app with this permission could do. Click each of the five locks to unlock it, then click **Allow System & App Protection Override**. The app uses this only to move the pointer, click and press keys for your pen and buttons.
>
>    ![The warning "Your Mac will not be able to protect your data from Tablet App for Mac", with five unlocked items and the Allow System & App Protection Override button](https://digitalgroceries.github.io/tablet-app-for-mac/assets/manual/setup-27-3-3-allow.png)
>
> 3. Tablet App for Mac is now in the list with **Control your entire Mac and all apps**. Click **Restart the app**.
>
>    ![System & App Protection Override, with Tablet App for Mac and the line Control your entire Mac and all apps](https://digitalgroceries.github.io/tablet-app-for-mac/assets/manual/setup-27-3-4-granted.png)

Help and the user manual: https://digitalgroceries.github.io/tablet-app-for-mac/

### Donate

Tablet App for Mac is free. If it helps you and you would like to donate, the ways to give (PayPal, Ko-fi, Bitcoin, Monero) are on the [Support page](https://digitalgroceries.github.io/tablet-app-for-mac/support/). Thank you.

Quit the Wacom driver first.

## Tablets users have tested

People using the app have told us it works with these tablets:

| Tablet | Model | Tested with |
|---|---|---|
| Intuos3 6x11 | PTZ-631W | Version 29 |
| Intuos4 Small | PTK-440 | Every version (our own tablet) |
| Intuos4 Medium | PTK-640 | Version 26, including the ExpressKey displays |
| Intuos5 touch Small | PTH-450 | Version 25 |
| Intuos5 touch Medium | PTH-650 | Version 29 |
| Intuos5 touch Large | PTH-850 | Version 28 |
| Intuos Pro Small (2017) | PTH-460 | Version 34 by cable; Version 35 over Bluetooth |
| Intuos Pro Medium (2013) | PTH-651 | Version 34 on macOS 27.3; Version 21 with the Wireless Kit |
| Intuos Pro Medium (2017) | PTH-660 | Version 34, scrolling with a held pen button |
| Intuos Pro Large | PTH-860 | Version 30, every button |
| Intuos S Bluetooth | CTL-4100WL | Version 28, over USB and Bluetooth |
| Bamboo Fun Small (Pen & Touch) | CTH-461 | Version 28, including finger touch |
| Cintiq 22HD | DTK-2200 | Versions 31 and 32 |
| Cintiq 27QHD | DTH-2700 | Version 30 |

Is your tablet working, or not yet? Tell us on [the Tablets page](https://github.com/DigitalGroceries/tablet-app-for-mac/discussions/categories/tablets), so other artists know too. The full list of tablets the app knows is on [the website](https://digitalgroceries.github.io/tablet-app-for-mac/tablets/).

---

## For developers

A modified version based on [OpenTabletArtist](https://github.com/thesevenpens/OpenTabletArtist) (GPL-3.0) and [OpenTabletDriver](https://github.com/OpenTabletDriver/OpenTabletDriver) (LGPL-3.0). The code keeps the original internal names (`OpenTabletArtist.*`) so existing OpenTabletDriver settings keep working.

### Use it, fork it, improve it

Anyone may use, copy, change and share this code, and publish an improved version on their own page, under the GNU General Public License v3.0 (see [LICENSE](LICENSE) and [NOTICE](NOTICE)). If you share a changed version, share its source under the same licence and say that you changed it. The bundled OpenTabletDriver in `external/OpenTabletDriver` stays under its own LGPL-3.0 licence (`external/OpenTabletDriver/LICENSE`); the patches applied to it are in [patches](patches).

### Build

Needs the .NET 10 SDK. Build on an Apple silicon Mac (or cross-publish from Linux):

```
git clone https://github.com/DigitalGroceries/tablet-app-for-mac.git
cd tablet-app-for-mac
dotnet publish OpenTabletArtist/OpenTabletArtist.csproj -c Release -r osx-arm64 --self-contained true
```

On a Mac this also assembles `dist/OpenTabletArtist.app` (see `scripts/build-macos-app.sh`). The app is unsigned; sign it with your own certificate if you want to keep macOS permissions across builds.

Tests: `dotnet test tests/OpenTabletArtist.Tests` and `dotnet test tests/OpenTabletArtist.UiTests`.

> Working on this code? Read [AGENTS.md](AGENTS.md) first.
