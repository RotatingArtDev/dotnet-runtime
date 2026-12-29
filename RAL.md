# RAL：Android CoreCLR 控制台接入

本仓库的 Android 版 `System.Console` 复用 .NET 的 Unix 实现。启动器只需要收集日志、发送命令时，用独立管道；需要逐键输入、颜色或动态窗口尺寸时，用伪终端（PTY）。在初始化 hostfxr 之前完成配置，运行期间不要切换描述符。

## 1. 用独立管道接入 stdin、stdout 和 stderr

启动器可以分别指定三路流的文件描述符（fd），不必用 `dup2` 改动整个进程的标准流。以下环境变量只影响本仓库 Android 版的 `System.Console`，不会重定向原生库的 `printf` 或 Logcat。

| 环境变量 | 传给 .NET 的管道端 | 启动器使用的另一端 | 默认 fd |
| --- | --- | --- | ---: |
| `DOTNET_ANDROID_STDIN_FD` | 读端 | 写入命令 | 0 |
| `DOTNET_ANDROID_STDOUT_FD` | 写端 | 读取标准输出 | 1 |
| `DOTNET_ANDROID_STDERR_FD` | 写端 | 读取错误输出 | 2 |

变量值为当前进程中有效的非负十进制 fd。未设置或无法解析时，各路分别使用默认值。**默认输出不再转发到 Logcat**；如果 Android 将 fd 1、2 指向 `/dev/null`，启动器必须接管输出才能看到日志。

例如，已成功创建三组 `pipe()` 后，在同一进程中配置：

```cpp
#include <cstdlib>
#include <string>

bool configureConsole(const int input[2], const int output[2], const int error[2]) {
    return setenv("DOTNET_ANDROID_STDIN_FD",  std::to_string(input[0]).c_str(), 1) == 0 &&
           setenv("DOTNET_ANDROID_STDOUT_FD", std::to_string(output[1]).c_str(), 1) == 0 &&
           setenv("DOTNET_ANDROID_STDERR_FD", std::to_string(error[1]).c_str(), 1) == 0;
}
```

- 如果启动器已经把输入管道读端映射到 fd 0，可以省略 `DOTNET_ANDROID_STDIN_FD`。不要传入启动器用来发送命令的写端。
- 启动器向 `input[1]` 写入 UTF-8 文本，行尾加 `\n` 供 `Console.ReadLine()` 读取。关闭所有输入写端后，读完剩余数据的 `ReadLine()` 返回 `null`。
- 并发读取 `output[0]` 和 `error[0]`，避免任一管道写满后阻塞托管线程。`Console.Write()` 可以不带换行，读取时也要处理跨块的 UTF-8 字符。
- 启动器拥有原始 fd。`Console.OpenStandard*()` 会复制对应 fd，释放返回的流不会关闭原始 fd。运行期间保持原始 fd 有效，结束后由启动器关闭。

## 2. 用 PTY 获得 Linux 式交互行为

与 Linux 一样，管道输入属于重定向输入，`Console.ReadKey()` 和 `Console.KeyAvailable` 会抛出 `InvalidOperationException`。需要交互式终端时：

1. 创建 PTY，启动器持有主端，在承载 CoreCLR 的进程中用 `dup2` 将从端映射到 fd 0、1、2。清除上节的 fd 覆盖变量。原生终端读取和 `termios` 固定使用 fd 0，单独指定非零输入 fd 即使指向 PTY 也会按重定向处理。
2. 设置 `TERM` 为启动器支持的终端类型。Android 通常不自带 terminfo；例如使用 `TERM=xterm-256color` 时，提供 `$TERMINFO/x/xterm-256color` 数据文件，并将 `TERMINFO` 设为其上两级的目录。启动器负责解析和显示 ANSI 控制序列。
3. 从主端发送按键并读取输出。用 `ioctl(TIOCSWINSZ)` 设置和更新行列数，供 `Console.WindowWidth`、`Console.WindowHeight` 查询。若要让 Ctrl+C 触发 `Console.CancelKeyPress`，需正确配置控制终端和前台进程组，并保持 `Console.TreatControlCAsInput` 为 `false`。

`dup2` 会影响整个进程。stdout 和 stderr 接到同一个 PTY 后，主端无法区分两者；需要单独收集错误时，可将 stderr 接到独立管道。

## 构建与验证

设置 `ANDROID_SDK_ROOT`（Android SDK）和 `ANDROID_NDK_ROOT`（NDK 版本目录），在仓库根目录运行 `./build-android-arm64-coreclr-hostfxr.sh Release`。未设置 `ANDROID_NDK_ROOT` 时，脚本会选择 `$ANDROID_SDK_ROOT/ndk` 下的最新版本。已有同一配置的 corehost 和 NuGet 构建产物时，可运行 `./build-android-arm64-coreclr-hostfxr.sh --package-only Release` 仅重新生成布局和导入包。

在启动器的 CoreCLR 版本管理页直接导入 `artifacts/layout/android-arm64-dotnet.zip`（自定义布局时为 `${ANDROID_LAYOUT_ROOT}.zip`）。ZIP 以 STORE 模式保存 `runtime.json` 和 `runtime.tar.xz`，清单版本与包内的 `host/fxr`、`shared/Microsoft.NETCore.App` 目录一致。请部署整套运行时，信号处理和窗口尺寸查询还依赖 CoreLib 与 `libSystem.Native.so` 的修改。

已在 Android ARM64 真机上用独立 CoreCLR 验证管道输入输出、EOF、UTF-8 分段输入、PTY 按键、ANSI 颜色、窗口尺寸变化和 Ctrl+C。启动器内嵌 CoreCLR 时，还需确认宿主进程的标准流和信号处理配置。
