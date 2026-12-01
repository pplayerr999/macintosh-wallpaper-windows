# Windhawk 锁屏动态壁纸模块 (`macintosh-lockscreen.wh.cpp`)

通过只读会话共享内存（`Local\MacintoshWallpaper.LockScreen.v1.<SessionId>`，64 字节 Seqlock 帧头 + BGRA8 像素缓冲 + 自动重置唤醒事件）将 `MacintoshWallpaper.exe` 的实时画面接入 Windows 11 原生锁屏与登录界面（`LogonUI.exe`）。

## 安装步骤

1. **添加进程白名单（仅首次需要）**  
   打开 **Windhawk** → **Settings (设置)** → **Advanced settings (高级设置)** → **More advanced settings**，在 **Process inclusion list (进程包含列表)** 中添加：
   ```text
   LogonUI.exe
   ```
   点击保存。

2. **创建并编译 Mod**  
   - 在 Windhawk 右上角点击 **Create a new mod (创建新模块)**。
   - 将 [macintosh-lockscreen.wh.cpp](./macintosh-lockscreen.wh.cpp) 的全部代码粘贴覆盖编辑器内容。
   - 点击左上角 **Compile Mod (编译模块)** 并退出编辑模式。

3. **开启锁屏同步**  
   打开 `MacintoshWallpaper.exe` 设置界面（或右键系统托盘图标），勾选 **锁屏同步 (Windhawk)**，按 `Win + L` 即可看到实时 60 FPS 动态锁屏效果。
