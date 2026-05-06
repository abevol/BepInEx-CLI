# Il2CppInterop CLI

从 Unity IL2CPP 游戏中提取并生成 Interop Assemblies 的独立命令行工具。

从 [BepInEx](https://github.com/BepInEx/BepInEx) 的 `Il2CppInteropManager` 中提取核心逻辑，去掉 BepInEx 框架依赖，支持 Windows 和 Linux。

## 安装

```bash
git clone <repo-url>
cd BepInEx-CLI/src/Il2CppInteropCli
dotnet build -c Release
```

生成的二进制文件位于 `bin/Release/net8.0/il2cpp-interop-cli`。

## 用法

```bash
il2cpp-interop-cli -g <game-path> -m <module-name> [options]
```

### 基本示例

```bash
il2cpp-interop-cli \
  -g "/mnt/d/SteamLibrary/steamapps/common/Kingdom Two Crowns/" \
  -m KingdomTwoCrowns
```

### 完整参数

| 参数 | 简写 | 说明 | 默认值 |
|------|------|------|--------|
| `--game-path` | `-g` | 游戏根目录 | **必需** |
| `--game-module` | `-m` | 游戏模块名（`{Name}_Data`） | **必需** |
| `--metadata-path` | `-d` | `global-metadata.dat` 路径 | `{game-path}/{module}_Data/il2cpp_data/Metadata/global-metadata.dat` |
| `--game-assembly` | `-a` | `GameAssembly` 路径 | 自动检测：`GameAssembly.dll`（Windows 游戏）或 `GameAssembly.so`（Linux 游戏） |
| `--unity-libs-url` | `-u` | Unity 基础库 URL（含 `{VERSION}`） | `https://unity.bepinex.dev/libraries/{VERSION}.zip` |
| `--unity-libs-dir` | `-l` | 本地 unity-libs 目录（跳过下载） | — |
| `--output-dir` | `-o` | 输出目录 | `./interop` |
| `--no-download` | `-n` | 禁止下载 Unity 基础库 | — |
| `--scan-method-refs` | `-x` | 扫描方法交叉引用（需要 GameAssembly） | — |
| `--deobfuscation-regex` | `-r` | 反混淆正则表达式 | — |
| `--dump-dummy` | — | 保存 Cpp2IL 中间产物到 `./dummy/` | — |
| `--verbose` | `-v` | 详细日志 | — |
| `--help` | `-h` | 显示帮助 | — |

### 更多示例

```bash
# 详细输出 + 保存中间产物
il2cpp-interop-cli -g ./game -m MyGame --dump-dummy -v

# 使用本地 Unity 基础库（跳过下载）
il2cpp-interop-cli -g ./game -m MyGame -l ./unity-libs

# 自定义 metadata 路径
il2cpp-interop-cli -g ./game -m MyGame -d /path/to/global-metadata.dat

# 启用方法 xref 扫描
il2cpp-interop-cli -g ./game -m MyGame -x

# 自定义输出目录
il2cpp-interop-cli -g ./game -m MyGame -o ./my-interop-assemblies
```

## 原理

三步生成流程：

```
Unity base libraries (*.dll)
        │
        ▼
Cpp2IL ──► dummy assemblies (AsmResolver)
        │
        ▼
Il2CppInterop.Generator ──► interop assemblies (*.dll)
```

1. **Unity 基础库**：从 BepInEx CDN 下载对应版本的 `{VERSION}.zip`，包含 `UnityEngine.dll` 等 managed DLL
2. **Cpp2IL**：解析 `GameAssembly.dll` + `global-metadata.dat`，还原出带有类型签名的 dummy assemblies
3. **Il2CppInterop.Generator**：基于 dummy assemblies + Unity 基础库，生成最终可被 BepInEx 插件引用的 interop assemblies

### 游戏平台检测

工具自动检测游戏的发行平台，而非依赖工具自身的运行平台：

- **Windows 游戏**：`GameAssembly.dll` + `UnityPlayer.dll`
- **Linux 游戏**：`GameAssembly.so` + `UnityPlayer.so`

检测逻辑：先检查 `GameAssembly.so` / `UnityPlayer.so` 是否存在 → 再检查 `GameAssembly.dll` / `UnityPlayer.dll` → 最后通过 `--game-assembly` 参数指定的文件扩展名推断。因此，在 **WSL / Linux 下也能正常处理 Windows 版游戏**。

## 依赖

### Git Submodule

核心依赖通过 Git Submodule 引用源码项目，直接编译到本工具中：

| Submodule | 仓库 | 分支 | 用途 |
|-----------|------|------|------|
| `deps/Cpp2IL` | [abevol/Cpp2IL](https://github.com/abevol/Cpp2IL) | `backtrack/asmresolver-6.0.0-beta.5` | IL2CPP 二进制反编译 |
| `deps/Il2CppInterop` | [abevol/Il2CppInterop](https://github.com/abevol/Il2CppInterop) | `improve/genericmethod-signatures-and-xref` | Interop assembly 生成 |

> 由于最新版本的 `Cpp2IL` 依赖的 `AsmResolver.DotNet-6.0.0-rc1` 并不被 `Il2CppInterop` 支持，且无法简单升级。
> 因此，回退到 `Cpp2IL` 最后依赖 `AsmResolver.DotNet-6.0.0-beta.5` 的版本，确保与 `Il2CppInterop` 兼容。

克隆时需一并拉取 submodule：
```bash
git clone --recurse-submodules <repo-url>
```

### NuGet 包（仅日志基础设施）

| 包 | 用途 |
|----|------|
| `Microsoft.Extensions.Logging` | 日志抽象层 |
| `Microsoft.Extensions.Logging.Console` | 控制台日志输出 |

### .NET 运行时

- 运行时 ≥ 8.0（通过 `RollForward` 策略可运行于更高版本）
- 支持 Windows x64 / Linux x64

## 构建

```bash
# 恢复依赖
dotnet restore

# Debug 构建
dotnet build

# Release 构建
dotnet build -c Release

# 单文件发布（推荐，无需安装 .NET 运行时）
dotnet publish -c Release -r win-x64   --self-contained true
dotnet publish -c Release -r linux-x64 --self-contained true
```

`PublishSingleFile` 和 `IncludeNativeLibrariesForSelfExtract` 已在 `.csproj` 中预设，命令行无需重复指定。原生反汇编引擎库（`libcapstone.so` / `capstone.dll`）会被自动嵌入到单一可执行文件中。

## 项目结构

```
Il2CppInteropCli/
├── Program.cs                  # CLI 入口
├── CliOptions.cs               # 命令行参数解析、验证、游戏平台检测
├── InteropGenerator.cs         # 核心生成管线
│   ├── PrepareUnityBaseLibraries()    # 下载/解压 Unity 基础库
│   ├── RunCpp2Il()                    # Cpp2IL 调用
│   └── RunIl2CppInteropGenerator()    # Il2CppInterop 调用
├── UnityVersionDetector.cs     # Unity 版本检测
├── Il2CppInteropCli.csproj     # 项目文件（Git Submodule 项目引用）
└── ../../deps/                  # Git Submodule
    ├── Cpp2IL/                  # abevol/Cpp2IL (fix/property-null-reference-defensive-guards)
    └── Il2CppInterop/           # abevol/Il2CppInterop (temp-combined-branch)
```

## 与 BepInEx 的区别

| BepInEx | 本工具 |
|---------|--------|
| 集成于 Preloader，自动在游戏启动时运行 | 独立 CLI，手动调用 |
| 配置通过 `BepInEx.cfg` | 配置通过命令行参数 |
| 运行时启动 Il2CppInterop Runtime | 仅生成 assemblies，不启动运行时 |
| 日志输出到 BepInEx 控制台 | 日志输出到标准控制台 |
| 依赖 BepInEx 框架 | 零 BepInEx 依赖 |
