// ==WindhawkMod==
// @id              macintosh-lockscreen-wallpaper
// @name            Macintosh Lock Screen Wallpaper
// @name:zh-CN      Macintosh 锁屏动态壁纸
// @description     Displays the live Macintosh Dynamic Wallpaper on the Windows 11 lock screen and sign-in screen.
// @description:zh-CN 在 Windows 11 锁屏与登录界面显示实时 Macintosh 动态壁纸。
// @version         1.0.0
// @author          pplayerr999
// @github          https://github.com/pplayerr999/macintosh-wallpaper-windows
// @license         MIT
// @include         LogonUI.exe
// @architecture    x86-64
// @compilerOptions -lole32 -loleaut32 -lruntimeobject -luser32
// ==/WindhawkMod==

// ==WindhawkModReadme==
/*
# Macintosh 锁屏动态壁纸 (Macintosh Lock Screen Wallpaper)

将运行中的 **MacintoshWallpaper.exe** 实时画面零延迟同步至 Windows 11 原生锁屏与登录（PIN/密码）界面。

## 前置步骤 (Required Setup)

`LogonUI.exe` 属于受保护的系统锁屏进程，Windhawk 默认不会注入。首次使用请执行一次以下配置：

1. 打开 **Windhawk** → **设置 (Settings)** → **高级设置 (Advanced settings)** → **更多高级设置 (More advanced settings)**。
2. 在 **进程包含列表 (Process inclusion list)** 中添加一行 `LogonUI.exe` 并保存。
3. 打开 **MacintoshWallpaper.exe**，勾选 **锁屏同步 (Windhawk)**。

## 安全机制 (Safety & Fail-Safe)

- 仅读取同一会话的只读 BGRA8 帧共享内存（`Local\MacintoshWallpaper.LockScreen.v1.<SessionId>`），不触碰任何凭据控件。
- 当主程序退出、关闭锁屏同步、心跳超时（>5 秒）或进入关机/重启状态页时，自动恢复 Windows 原生锁屏壁纸。
*/
// ==/WindhawkModReadme==

// ==WindhawkModSettings==
/*
- playOnPasswordScreen: true
  $name: Animate on sign-in screen
  $name:zh-CN: 登录/密码界面保持动态
  $description: Keep animating behind the PIN/password prompt (refreshes Acrylic blur automatically).
  $description:zh-CN: 在输入 PIN 或密码界面继续播放动态背景（自动刷新毛玻璃模糊层）。
- dimPercent: 0
  $name: Dim wallpaper (%)
  $name:zh-CN: 背景暗化百分比 (0-80)
  $description: 0 = original colors, 1-80 = darken wallpaper for higher clock contrast.
  $description:zh-CN: 0 为原始色彩，1-80 可适度压暗背景以提升锁屏白色时钟可读性。
- debugLog: false
  $name: Verbose debug log
  $name:zh-CN: 详细调试日志
*/
// ==/WindhawkModSettings==

#include <windows.h>
#undef GetCurrentTime

#include <atomic>
#include <cstddef>
#include <cstdint>
#include <cstring>
#include <cwchar>
#include <utility>
#include <vector>

#include <winrt/Windows.Foundation.h>
#include <winrt/Windows.Storage.Streams.h>
#include <winrt/Windows.UI.Xaml.h>
#include <winrt/Windows.UI.Xaml.Controls.h>
#include <winrt/Windows.UI.Xaml.Media.h>
#include <winrt/Windows.UI.Xaml.Media.Imaging.h>

using namespace winrt::Windows::UI::Xaml;

namespace {

// ---------- Shared-Memory Protocol ('MWL1' v1, 64-byte Seqlock header) ----------
constexpr uint32_t kBridgeMagic   = 0x314C574Du; // 'MWL1'
constexpr uint32_t kBridgeVersion = 1u;
constexpr int      kMaxWidth      = 2560;
constexpr int      kMaxHeight     = 1440;
constexpr size_t   kHeaderBytes   = 64;
constexpr size_t   kMaxPayload    = static_cast<size_t>(kMaxWidth) * kMaxHeight * 4;
constexpr uint64_t kStaleTimeoutMs = 5000ULL;

constexpr uint32_t kFlagEnabled = 1u << 0;

struct alignas(8) FrameHeader {
    int32_t  sequence;        // 0x00: odd = writing, even (>0) = committed frame
    uint32_t magic;           // 0x04: 0x314C574D ('MWL1')
    uint32_t version;         // 0x08: 1
    int32_t  width;           // 0x0C
    int32_t  height;          // 0x10
    int32_t  stride;          // 0x14: width * 4
    uint32_t producerPid;     // 0x18
    uint32_t flags;           // 0x1C
    uint64_t heartbeatTick64; // 0x20: GetTickCount64()
    uint64_t frameNumber;     // 0x28
    uint32_t payloadBytes;    // 0x30: width * height * 4
    uint32_t reserved0;       // 0x34
    uint64_t reserved1;       // 0x38
};
static_assert(sizeof(FrameHeader) == kHeaderBytes, "FrameHeader must be 64 bytes");
static_assert(offsetof(FrameHeader, heartbeatTick64) == 0x20, "Heartbeat offset mismatch");
static_assert(offsetof(FrameHeader, payloadBytes) == 0x30, "PayloadBytes offset mismatch");

struct IBufferByteAccess : ::IUnknown {
    virtual HRESULT __stdcall Buffer(uint8_t** value) = 0;
};
constexpr GUID kIID_IBufferByteAccess = {
    0x905a0fef, 0xbc53, 0x11df, { 0x8c, 0x49, 0x00, 0x1e, 0x4f, 0xc6, 0x86, 0xda }
};

// ---------- Mod Settings & Synchronization State ----------
bool g_playOnPassword = true;
int  g_dimPercent     = 0;
bool g_debugLog       = false;

std::atomic<bool>  g_stop{false};
std::atomic<bool>  g_teardown{false};
std::atomic<bool>  g_tornDown{false};
std::atomic<bool>  g_failed{false};
std::atomic<bool>  g_bridgeActive{false};
std::atomic<HHOOK> g_msgHook{nullptr};

HWND   g_logonWnd     = nullptr;
HANDLE g_workerThread = nullptr;
HANDLE g_readerThread = nullptr;

SRWLOCK              g_frameLock = SRWLOCK_INIT;
std::vector<uint8_t> g_framePixels;
int                  g_frameW = 0;
int                  g_frameH = 0;
uint64_t             g_publishedSerial = 0;
uint64_t             g_displayedSerial = 0;

// ---------- UI-Thread-Only XAML State ----------
[[clang::no_destroy]] Media::Imaging::WriteableBitmap g_bmpPrimary{nullptr};
[[clang::no_destroy]] Media::Imaging::WriteableBitmap g_bmpSecondary{nullptr};
uint8_t* g_pxPrimary   = nullptr;
uint8_t* g_pxSecondary = nullptr;
int      g_bmpW        = 0;
int      g_bmpH        = 0;

[[clang::no_destroy]] Controls::Image    g_imgLock{nullptr};
[[clang::no_destroy]] Controls::Image    g_imgSwap{nullptr};
[[clang::no_destroy]] Media::ImageSource g_origSrcLock{nullptr};
[[clang::no_destroy]] Media::ImageSource g_origSrcSwap{nullptr};
Media::Stretch g_origStretchLock = Media::Stretch::UniformToFill;
Media::Stretch g_origStretchSwap = Media::Stretch::UniformToFill;
bool g_savedLock = false;
bool g_savedSwap = false;

bool  g_pwScene        = false;
DWORD g_pwClosedTick   = 0;
DWORD g_lastTreeLookup = 0;
int   g_errCount       = 0;
DWORD g_errWindowTick  = 0;
DWORD g_lastErrTick    = 0;

#define DbgLog(fmt, ...) \
    do { if (g_debugLog) Wh_Log(L"[MacintoshLock] " fmt, ##__VA_ARGS__); } while (0)

void LoadSettings() {
    g_playOnPassword = Wh_GetIntSetting(L"playOnPasswordScreen") != 0;
    int dim = Wh_GetIntSetting(L"dimPercent");
    g_dimPercent = dim < 0 ? 0 : (dim > 80 ? 80 : dim);
    g_debugLog = Wh_GetIntSetting(L"debugLog") != 0;
}

void UnhookSafe() {
    HHOOK hk = g_msgHook.exchange(nullptr);
    if (hk) UnhookWindowsHookEx(hk);
}

bool IsOurBitmap(Media::ImageSource const& src) {
    if (!src) return false;
    return (g_bmpPrimary && src == g_bmpPrimary) || (g_bmpSecondary && src == g_bmpSecondary);
}

// Restores original Windows lock-screen ImageSource on UI thread without unloading the mod
void RestoreOriginalImages() {
    try {
        if (g_imgLock && g_savedLock && IsOurBitmap(g_imgLock.Source())) {
            g_imgLock.Source(g_origSrcLock);
            g_imgLock.Stretch(g_origStretchLock);
        }
        if (g_imgSwap && g_savedSwap && IsOurBitmap(g_imgSwap.Source())) {
            g_imgSwap.Source(g_origSrcSwap);
            g_imgSwap.Stretch(g_origStretchSwap);
        }
    } catch (...) {}
}

// Full XAML cleanup on UI thread before DLL unload or fail-safe
void TeardownOnUiThread() {
    RestoreOriginalImages();
    g_imgLock       = nullptr;
    g_imgSwap       = nullptr;
    g_origSrcLock   = nullptr;
    g_origSrcSwap   = nullptr;
    g_bmpPrimary    = nullptr;
    g_bmpSecondary  = nullptr;
    g_pxPrimary     = nullptr;
    g_pxSecondary   = nullptr;
    g_bmpW          = 0;
    g_bmpH          = 0;
    g_savedLock     = false;
    g_savedSwap     = false;
    g_tornDown      = true;
}

void RecordUiError(const wchar_t* reason) {
    DWORD now = GetTickCount();
    if (g_pwClosedTick && now - g_pwClosedTick < 8000) return;
    if (g_lastErrTick && now - g_lastErrTick < 500) return;
    g_lastErrTick = now;

    if (g_errCount == 0 || now - g_errWindowTick > 30000) {
        g_errWindowTick = now;
        g_errCount = 0;
    }
    if (++g_errCount >= 3) {
        if (!g_failed.exchange(true)) {
            Wh_Log(L"[MacintoshLock] Fail-safe triggered (%s); restoring native lock screen.", reason);
            if (!g_tornDown) TeardownOnUiThread();
            g_stop = true;
        }
    }
}

struct XamlSceneNodes {
    DependencyObject msgCtrl{nullptr};
    DependencyObject lockCtrl{nullptr};
    DependencyObject credCtrl{nullptr};
    DependencyObject lockImg{nullptr};
    DependencyObject swapImg{nullptr};
};

void CollectXamlNodes(DependencyObject const& node, int depth, XamlSceneNodes& out) {
    if (!node || depth > 60) return;
    if (auto fe = node.try_as<FrameworkElement>()) {
        auto name = fe.Name();
        if (!name.empty()) {
            if (!out.msgCtrl && name == L"DisplayMessageUserControl") out.msgCtrl = node;
            else if (!out.lockCtrl && name == L"LockScreenUserControl") out.lockCtrl = node;
            else if (!out.credCtrl && name == L"RequestCredentialUserControl") out.credCtrl = node;
            else if (!out.lockImg && name == L"LockLogonImage") out.lockImg = node;
            else if (!out.swapImg && name == L"SwapLockLogonImage") out.swapImg = node;
        }
    }
    int count = Media::VisualTreeHelper::GetChildrenCount(node);
    for (int i = 0; i < count; i++) {
        CollectXamlNodes(Media::VisualTreeHelper::GetChild(node, i), depth + 1, out);
    }
}

bool CreateWriteableBitmapBuffer(int w, int h, Media::Imaging::WriteableBitmap& outBmp, uint8_t*& outPx) {
    Media::Imaging::WriteableBitmap bmp(w, h);
    winrt::com_ptr<IBufferByteAccess> access;
    HRESULT hr = winrt::get_unknown(bmp.PixelBuffer())->QueryInterface(kIID_IBufferByteAccess, access.put_void());
    if (FAILED(hr) || !access) return false;
    uint8_t* px = nullptr;
    if (FAILED(access->Buffer(&px)) || !px) return false;
    outBmp = bmp;
    outPx = px;
    return true;
}

bool EnsureBitmapsOnUiThread(int w, int h, bool needSecondary) {
    if (w <= 0 || h <= 0) return false;
    if (g_bmpPrimary && (g_bmpW != w || g_bmpH != h)) {
        g_bmpPrimary   = nullptr;
        g_bmpSecondary = nullptr;
        g_pxPrimary    = nullptr;
        g_pxSecondary  = nullptr;
        g_bmpW = 0;
        g_bmpH = 0;
    }
    if (!g_bmpPrimary) {
        if (!CreateWriteableBitmapBuffer(w, h, g_bmpPrimary, g_pxPrimary))
            return false;
        g_bmpW = w;
        g_bmpH = h;
        DbgLog(L"Created primary WriteableBitmap %dx%d", w, h);
    }
    if (needSecondary && !g_bmpSecondary) {
        if (!CreateWriteableBitmapBuffer(w, h, g_bmpSecondary, g_pxSecondary))
            return false;
        DbgLog(L"Created secondary WriteableBitmap %dx%d for credential blur refresh", w, h);
    }
    return true;
}

void BindBitmapToImage(Controls::Image const& img, bool isLockImg) {
    if (!img || !g_bmpPrimary) return;
    auto cur = img.Source();
    if (cur && cur == g_bmpPrimary) return;

    if (!IsOurBitmap(cur)) {
        if (isLockImg && !g_savedLock) {
            g_origSrcLock = cur;
            g_origStretchLock = img.Stretch();
            g_savedLock = true;
        } else if (!isLockImg && !g_savedSwap) {
            g_origSrcSwap = cur;
            g_origStretchSwap = img.Stretch();
            g_savedSwap = true;
        }
    }
    img.Stretch(Media::Stretch::UniformToFill);
    img.Source(g_bmpPrimary);
}

void StepOnUiThread() {
    if (g_failed) return;

    if (!g_bridgeActive.load(std::memory_order_acquire)) {
        if (g_displayedSerial != 0) {
            RestoreOriginalImages();
            g_displayedSerial = 0;
        }
        return;
    }

    try {
        DWORD now = GetTickCount();
        bool haveBothImages = (g_imgLock != nullptr && g_imgSwap != nullptr);
        DWORD lookupInterval = haveBothImages ? 400u : 40u;

        bool shuttingDown = GetSystemMetrics(SM_SHUTTINGDOWN) != 0;
        bool statusMessageVisible = false;

        if (now - g_lastTreeLookup >= lookupInterval) {
            g_lastTreeLookup = now;
            auto window = Window::Current();
            auto content = window ? window.Content() : nullptr;
            if (content) {
                XamlSceneNodes nodes;
                CollectXamlNodes(content, 0, nodes);

                auto msgFe = nodes.msgCtrl ? nodes.msgCtrl.try_as<FrameworkElement>() : nullptr;
                statusMessageVisible = msgFe && msgFe.Visibility() == Visibility::Visible && msgFe.ActualWidth() > 0;

                auto credFe = nodes.credCtrl ? nodes.credCtrl.try_as<FrameworkElement>() : nullptr;
                auto lockFe = nodes.lockCtrl ? nodes.lockCtrl.try_as<FrameworkElement>() : nullptr;
                bool credVisible = credFe && credFe.Visibility() == Visibility::Visible && credFe.ActualWidth() > 0;
                bool pwNow = credVisible && (!lockFe || lockFe.Visibility() != Visibility::Visible);

                if (g_pwScene && !pwNow) g_pwClosedTick = now;
                g_pwScene = pwNow;

                g_imgLock = nodes.lockImg ? nodes.lockImg.try_as<Controls::Image>() : nullptr;
                g_imgSwap = nodes.swapImg ? nodes.swapImg.try_as<Controls::Image>() : nullptr;
            } else {
                g_imgLock = nullptr;
                g_imgSwap = nullptr;
            }
        }

        if (shuttingDown || statusMessageVisible) {
            RestoreOriginalImages();
            return;
        }

        if (g_pwScene && !g_playOnPassword && g_displayedSerial > 0) {
            return;
        }

        // Snapshot frame metadata and upload new pixels when available
        int targetW = 0, targetH = 0;
        uint64_t latestSerial = 0;
        {
            AcquireSRWLockShared(&g_frameLock);
            targetW = g_frameW;
            targetH = g_frameH;
            latestSerial = g_publishedSerial;
            ReleaseSRWLockShared(&g_frameLock);
        }

        if (latestSerial == 0 || targetW <= 0 || targetH <= 0)
            return;

        bool alternateForBlur = g_pwScene && g_playOnPassword;
        if (!EnsureBitmapsOnUiThread(targetW, targetH, alternateForBlur))
            return;

        if (latestSerial != g_displayedSerial) {
            if (TryAcquireSRWLockShared(&g_frameLock)) {
                size_t expectedBytes = static_cast<size_t>(g_bmpW) * g_bmpH * 4;
                bool copied = false;
                if (g_frameW == g_bmpW && g_frameH == g_bmpH && g_framePixels.size() == expectedBytes) {
                    if (alternateForBlur && g_bmpSecondary && g_pxSecondary) {
                        std::swap(g_bmpPrimary, g_bmpSecondary);
                        std::swap(g_pxPrimary, g_pxSecondary);
                    }
                    std::memcpy(g_pxPrimary, g_framePixels.data(), expectedBytes);
                    g_displayedSerial = g_publishedSerial;
                    copied = true;
                }
                ReleaseSRWLockShared(&g_frameLock);

                if (copied) {
                    g_bmpPrimary.Invalidate();
                }
            }
        }

        if (g_displayedSerial > 0) {
            if (g_imgLock) BindBitmapToImage(g_imgLock, true);
            if (g_imgSwap) BindBitmapToImage(g_imgSwap, false);
        }
    } catch (winrt::hresult_error const& e) {
        g_imgLock = nullptr;
        g_imgSwap = nullptr;
        RecordUiError(e.message().c_str());
    } catch (...) {
        g_imgLock = nullptr;
        g_imgSwap = nullptr;
        RecordUiError(L"unexpected UI exception");
    }
}

LRESULT CALLBACK GetMsgHookProc(int code, WPARAM wParam, LPARAM lParam) {
    if (code >= 0) {
        if (g_teardown.load(std::memory_order_acquire)) {
            if (!g_tornDown.load(std::memory_order_acquire))
                TeardownOnUiThread();
        } else if (!g_stop.load(std::memory_order_relaxed) && !g_failed.load(std::memory_order_relaxed)) {
            StepOnUiThread();
        }
    }
    return CallNextHookEx(g_msgHook.load(std::memory_order_relaxed), code, wParam, lParam);
}

// ---------- Producer Shared-Memory Reader Thread ----------
bool IsProducerProcessAlive(uint32_t pid) {
    if (pid == 0) return false;
    HANDLE hProc = OpenProcess(SYNCHRONIZE, FALSE, pid);
    if (!hProc) {
        // If access check differs, rely on 5-second heartbeat freshness
        return GetLastError() == ERROR_ACCESS_DENIED;
    }
    DWORD waitRes = WaitForSingleObject(hProc, 0);
    CloseHandle(hProc);
    return waitRes == WAIT_TIMEOUT;
}

void ApplyDimInPlace(uint8_t* bgra, size_t byteCount, int dimPercent) {
    if (dimPercent <= 0) return;
    const uint32_t scale = static_cast<uint32_t>((100 - dimPercent) * 256 / 100);
    uint32_t* px = reinterpret_cast<uint32_t*>(bgra);
    size_t count = byteCount / 4;
    for (size_t i = 0; i < count; i++) {
        uint32_t p = px[i];
        uint32_t r = (((p >> 16) & 0xFFu) * scale) >> 8;
        uint32_t g = (((p >> 8) & 0xFFu) * scale) >> 8;
        uint32_t b = ((p & 0xFFu) * scale) >> 8;
        px[i] = 0xFF000000u | (r << 16) | (g << 8) | b;
    }
}

DWORD WINAPI BridgeReaderThread(LPVOID) {
    DWORD sessionId = 0;
    ProcessIdToSessionId(GetCurrentProcessId(), &sessionId);

    wchar_t mapName[128] = {};
    wchar_t evtName[128] = {};
    swprintf_s(mapName, L"Local\\MacintoshWallpaper.LockScreen.v1.%lu", sessionId);
    swprintf_s(evtName, L"Local\\MacintoshWallpaper.LockScreen.Event.v1.%lu", sessionId);

    HANDLE hMap = nullptr;
    const uint8_t* mapBase = nullptr;
    HANDLE hEvt = nullptr;
    uint64_t lastFrameNum = 0;
    std::vector<uint8_t> scratch;

    auto disconnectBridge = [&]() {
        if (g_bridgeActive.exchange(false)) {
            DbgLog(L"Producer disconnected; restoring native lock screen.");
            HWND w = g_logonWnd;
            if (w) PostMessageW(w, WM_NULL, 0, 0);
        }
        if (mapBase) { UnmapViewOfFile(mapBase); mapBase = nullptr; }
        if (hMap) { CloseHandle(hMap); hMap = nullptr; }
        if (hEvt) { CloseHandle(hEvt); hEvt = nullptr; }
        lastFrameNum = 0;
    };

    while (!g_stop.load(std::memory_order_relaxed)) {
        if (!mapBase) {
            hMap = OpenFileMappingW(FILE_MAP_READ, FALSE, mapName);
            if (!hMap) {
                Sleep(250);
                continue;
            }
            mapBase = static_cast<const uint8_t*>(
                MapViewOfFile(hMap, FILE_MAP_READ, 0, 0, kHeaderBytes + kMaxPayload));
            if (!mapBase) {
                CloseHandle(hMap);
                hMap = nullptr;
                Sleep(250);
                continue;
            }
            hEvt = OpenEventW(SYNCHRONIZE, FALSE, evtName);
            DbgLog(L"Connected to shared memory %s (event=%p)", mapName, hEvt);
        }

        const auto* hdrPtr = reinterpret_cast<const FrameHeader*>(mapBase);

        // Validate Seqlock snapshot
        bool snapshotValid = false;
        bool producerStopped = false;
        FrameHeader snap{};

        for (int attempt = 0; attempt < 4 && !g_stop.load(std::memory_order_relaxed); attempt++) {
            int32_t seq1 = __atomic_load_n(&hdrPtr->sequence, __ATOMIC_ACQUIRE);
            uint32_t flags = __atomic_load_n(&hdrPtr->flags, __ATOMIC_ACQUIRE);
            if ((flags & kFlagEnabled) == 0) {
                producerStopped = true;
                break;
            }
            if (seq1 <= 0 || (seq1 & 1) != 0) {
                SwitchToThread();
                continue;
            }

            std::memcpy(&snap, hdrPtr, sizeof(FrameHeader));
            __atomic_thread_fence(__ATOMIC_ACQUIRE);

            if (snap.magic != kBridgeMagic || snap.version != kBridgeVersion ||
                snap.width < 320 || snap.width > kMaxWidth || (snap.width & 1) != 0 ||
                snap.height < 180 || snap.height > kMaxHeight || (snap.height & 1) != 0 ||
                snap.stride != snap.width * 4 ||
                snap.payloadBytes != static_cast<uint32_t>(snap.width * snap.height * 4)) {
                producerStopped = true;
                break;
            }

            uint64_t nowTick = GetTickCount64();
            if (snap.heartbeatTick64 == 0 ||
                (nowTick > snap.heartbeatTick64 && nowTick - snap.heartbeatTick64 > kStaleTimeoutMs) ||
                !IsProducerProcessAlive(snap.producerPid)) {
                producerStopped = true;
                break;
            }

            if (snap.frameNumber == lastFrameNum && g_bridgeActive.load(std::memory_order_relaxed)) {
                snapshotValid = true;
                break;
            }

            if (scratch.size() != snap.payloadBytes)
                scratch.resize(snap.payloadBytes);

            std::memcpy(scratch.data(), mapBase + kHeaderBytes, snap.payloadBytes);
            __atomic_thread_fence(__ATOMIC_ACQUIRE);

            int32_t seq2 = __atomic_load_n(&hdrPtr->sequence, __ATOMIC_ACQUIRE);
            if (seq1 == seq2) {
                if (g_dimPercent > 0)
                    ApplyDimInPlace(scratch.data(), snap.payloadBytes, g_dimPercent);

                // Force opaque alpha channel for WinRT WriteableBitmap composition
                uint32_t* px32 = reinterpret_cast<uint32_t*>(scratch.data());
                size_t pxCount = snap.payloadBytes / 4;
                for (size_t i = 0; i < pxCount; i++)
                    px32[i] |= 0xFF000000u;

                AcquireSRWLockExclusive(&g_frameLock);
                g_frameW = snap.width;
                g_frameH = snap.height;
                if (g_framePixels.size() != snap.payloadBytes)
                    g_framePixels.resize(snap.payloadBytes);
                std::memcpy(g_framePixels.data(), scratch.data(), snap.payloadBytes);
                g_publishedSerial++;
                ReleaseSRWLockExclusive(&g_frameLock);

                lastFrameNum = snap.frameNumber;
                g_bridgeActive.store(true, std::memory_order_release);
                snapshotValid = true;

                HWND w = g_logonWnd;
                if (w) PostMessageW(w, WM_NULL, 0, 0);
                break;
            }
        }

        if (producerStopped) {
            disconnectBridge();
            Sleep(250);
            continue;
        }

        if (hEvt) {
            WaitForSingleObject(hEvt, snapshotValid ? 80 : 16);
        } else {
            Sleep(16);
        }
    }

    disconnectBridge();
    return 0;
}

// ---------- LogonUI Window Discovery & Hook Thread ----------
BOOL CALLBACK FindLogonWindowProc(HWND hwnd, LPARAM) {
    DWORD pid = 0;
    GetWindowThreadProcessId(hwnd, &pid);
    if (pid != GetCurrentProcessId()) return TRUE;

    wchar_t cls[128] = {};
    GetClassNameW(hwnd, cls, ARRAYSIZE(cls));
    if (wcscmp(cls, L"LogonUI Logon Window") == 0) {
        g_logonWnd = hwnd;
        return FALSE;
    }
    return TRUE;
}

DWORD WINAPI UiHookWorkerThread(LPVOID) {
    for (int i = 0; i < 2000 && !g_stop.load(std::memory_order_relaxed); i++) {
        g_logonWnd = nullptr;
        EnumWindows(FindLogonWindowProc, 0);
        if (g_logonWnd) break;
        Sleep(10);
    }
    if (!g_logonWnd) {
        DbgLog(L"LogonUI Logon Window not found.");
        return 0;
    }

    DWORD uiTid = GetWindowThreadProcessId(g_logonWnd, nullptr);
    HHOOK hk = SetWindowsHookExW(WH_GETMESSAGE, GetMsgHookProc, nullptr, uiTid);
    if (!hk) {
        Wh_Log(L"[MacintoshLock] SetWindowsHookExW failed (err=%lu)", GetLastError());
        g_stop = true;
        return 0;
    }
    g_msgHook.store(hk, std::memory_order_release);
    DbgLog(L"Hooked LogonUI window=%p uiTid=%lu", g_logonWnd, uiTid);

    while (!g_stop.load(std::memory_order_relaxed) && IsWindow(g_logonWnd)) {
        if (g_bridgeActive.load(std::memory_order_relaxed))
            PostMessageW(g_logonWnd, WM_NULL, 0, 0);
        Sleep(g_bridgeActive.load(std::memory_order_relaxed) ? 100 : 300);
    }

    UnhookSafe();
    g_logonWnd = nullptr;
    return 0;
}

} // namespace

// ---------- Windhawk Mod Entrypoints ----------
BOOL Wh_ModInit() {
    LoadSettings();
    g_stop         = false;
    g_teardown     = false;
    g_tornDown     = false;
    g_failed       = false;
    g_bridgeActive = false;

    g_readerThread = CreateThread(nullptr, 0, BridgeReaderThread, nullptr, 0, nullptr);
    g_workerThread = CreateThread(nullptr, 0, UiHookWorkerThread, nullptr, 0, nullptr);
    return TRUE;
}

BOOL Wh_ModSettingsChanged(BOOL* bReload) {
    if (bReload) *bReload = FALSE;
    LoadSettings();
    return TRUE;
}

void Wh_ModUninit() {
    g_teardown.store(true, std::memory_order_release);
    HWND w = g_logonWnd;
    for (int i = 0; i < 50 && !g_tornDown.load(std::memory_order_acquire) && w && IsWindow(w); i++) {
        PostMessageW(w, WM_NULL, 0, 0);
        Sleep(20);
    }

    g_stop.store(true, std::memory_order_release);

    if (g_workerThread) {
        WaitForSingleObject(g_workerThread, 3000);
        CloseHandle(g_workerThread);
        g_workerThread = nullptr;
    }
    if (g_readerThread) {
        WaitForSingleObject(g_readerThread, 3000);
        CloseHandle(g_readerThread);
        g_readerThread = nullptr;
    }

    UnhookSafe();
    if (w && IsWindow(w)) {
        DWORD_PTR res = 0;
        SendMessageTimeoutW(w, WM_NULL, 0, 0, SMTO_ABORTIFHUNG, 1000, &res);
    }
}
