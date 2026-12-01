# Macintosh Dynamic Wallpaper for Windows

1:1 native Direct3D 11 recreation of the **macOS Sequoia "Macintosh" Dynamic Wallpaper & Screen Saver** for Windows 10 & Windows 11 (including **24H2 / 25H2+ layered desktop composition** and optional **Windows 11 live lock screen sync**).

![Icon Garden Rainbow](docs/preview_rainbow.png)

| Icon Garden (Lime) | System 6 Control Panel (Live Clock) | 1984 Macintosh Launch |
| :---: | :---: | :---: |
| ![Lime](docs/preview_icongarden.png) | ![System 6](docs/preview_sys6.png) | ![1984](docs/preview_1984.png) |

## Features

- **15 Classic `512 × 342` Scenes & 17 Animated Sprites**: Icon Garden (Clarus the Dogcow, Happy Mac, ResEdit, Bomb, Trash, Disks), System 6 & System 1 Control Panels, MacWrite (`1984` & `Crazy Ones`), MacPaint FatBits & progressive `"hello"` calligraphy, Desk Accessories (Calculator & sliding 15-Puzzle), Finder Trash drag-and-drop, Alert Sounds, Startup & Welcome screens.
- **Real-Time System Clock & Date**: Live time and date rendered directly inside classic Control Panels using pixel-accurate `Geneva 12` and `Chicago 12` bitmap fonts.
- **Native Direct3D 11 Shader Engine**: Orthographic isometric camera (`±22.5°`, `45°`), screen-space `fwidth` anti-aliased pixel tiles, 4-way wave transitions, and soft floating drop shadows.
- **High-Refresh Hardware VSync (`DwmFlush` + PLL)**: Dedicated VBlank-locked render thread supporting 60 / 120 / 144 / 170 / 240Hz displays with zero tearing, zero micro-judder, and zero per-frame GC allocations.
- **18 Color Palettes**: Spectrum, Spectrum Dark, Auto Light/Dark, Windows Accent Color sync, Six-Color Apple Rainbow (Auto / Light / Dark), Lime, Classic 1984 Beige, Blue, Green, Orange, Red, Pink, Purple, Gray, Dark Gray, and Random.
- **Desktop, Screensaver & Optional Lock Screen Integration**:
  - Compatible with both Windows 10/11 `WorkerW` and Windows 11 24H2+ `Progman` (`WS_EX_NOREDIRECTIONBITMAP`) desktop architectures.
  - Set current frame or custom image directly as Windows default static wallpaper.
  - Auto-pause (`0% GPU`) when fullscreen/maximized apps or games are active.
  - Standalone **1.5 MB zero-dependency `.exe` & `.scr` screensaver** + 6K (`6400 × 3552`) lossless PNG export.
  - **Optional Windows 11 Live Lock Screen Sync (via Windhawk)**: Zero-stall non-blocking GPU readback + session-local Seqlock shared memory (`MWL1`), streaming live 60 FPS animation to `LogonUI.exe` (both lock screen and PIN/password Acrylic blur screen) with zero overhead when unchecked.

## Download & Usage (Choose as Needed / 按需下载)

From [**Releases**](../../releases), the **Main App** and the **Windhawk Lock Screen Mod** are provided separately so you only download what you need:

### 1. Main App — Desktop Wallpaper & Screensaver (本体，必选)
Download **`MacintoshWallpaper-v1.1.0-win-x64.zip`** (zero third-party dependencies):
- **Live Desktop Wallpaper**: Run `MacintoshWallpaper.exe`. Double-click the Happy Mac tray icon anytime to open settings.
- **Windows Screen Saver**: Right-click `MacintoshWallpaper.scr` and select **Install (安装)**.

### 2. Optional Windows 11 Live Lock Screen Mod (锁屏动态扩展，可选)
If you also want the live dynamic wallpaper on the native Windows 11 lock screen (`Win + L`) and sign-in screen, download **`MacintoshWallpaper-Windhawk-Mod-v1.1.0.zip`** (or **`macintosh-lockscreen.wh.cpp`** directly):
1. Install [Windhawk](https://windhawk.net/), open **Settings → Advanced settings → More advanced settings**, add `LogonUI.exe` to **Process inclusion list (进程包含列表)**, and save.
2. Click **Create a new mod (创建新模块)** in Windhawk, paste the full contents of [`windhawk/macintosh-lockscreen.wh.cpp`](windhawk/macintosh-lockscreen.wh.cpp), and click **Compile Mod (编译模块)**.
3. In `MacintoshWallpaper.exe`, check **锁屏同步 (Windhawk)**.

## Build from Source

No external SDK or NuGet packages required — compiles directly using the built-in Windows `.NET Framework 4.x` compiler (`csc.exe`):

```powershell
.\build.ps1
```

## Credits & Acknowledgements

- Inspired by Apple's macOS Sequoia `WallpaperMacintoshExtension` & Susan Kare's iconic 1984 Macintosh pixel art.
- Color palette & Rainbow Light/Dark references from [Basic Apple Guy — Macintosh Wallpapers](https://basicappleguy.com/haberdashery/macintoshwallpapers).
