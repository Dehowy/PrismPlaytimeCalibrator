# Prism Launcher 游玩时间校准工具

一个基于 **C# WPF / .NET 8**（零外部 NuGet 依赖）的 Windows 桌面工具，用于自动扫描 Prism Launcher 整合包实例与存档统计文件（`stats/*.json`），将游玩刻数换算为秒并与 `instance.cfg` 中的 `totalTimePlayed` 对比，支持**覆盖**与**累加**两种校准方式。

## 主要功能

- **自动定位 Prism Launcher**：自动检测安装目录（如 `%LOCALAPPDATA%\Programs\PrismLauncher`、注册表、常见目录及 `PATH`）与实例目录（支持 `prismlauncher.cfg` 中的 `InstanceDir` 及便携模式 `portable.txt`）。
- **多版本统计文件解析**：
  - **1.17 及以后**：`stats["minecraft:custom"]["minecraft:play_time"]`
  - **1.13–1.16**：`stats["minecraft:custom"]["minecraft:play_one_minute"]`
  - **1.12.2 及更老（如 NovaEngineering）**：顶层扁平 `stat.playOneMinute`（同时兼容纯数字与 `{"value": number}` 格式）
- **兼容多种目录布局**：自动扫描 `minecraft\saves` 与 `.minecraft\saves`，并从实例内的 `usernamecache.json` / `usercache.json` 解析玩家名（绝不读取 Prism 的 `accounts.json`）。
- **精确刻转秒与多世界汇总**：勾选多个世界时，先累加总刻数再按 `20 刻 = 1 秒` 四舍五入换算，避免逐个舍入误差。
- **两种更改方式**：
  - **覆盖 (Overwrite)**：直接用已勾选世界的游玩时长总和替换 `totalTimePlayed`。
  - **累加 (Accumulate)**：在 Prism 原有 `totalTimePlayed` 基础上加上已勾选世界的游玩时长总和。
- **安全写入与自动备份**：
  - 写入前自动检测 `prismlauncher.exe` 是否正在运行并给出警告。
  - 行级原地替换 `instance.cfg` 中 `[General]` 节的 `totalTimePlayed`，字节级保留 `[UI]` 节转义内容、换行符与 BOM 状态。
  - 每次修改前自动备份原始 `instance.cfg` 到程序目录下的 `backups\` 文件夹，支持一键恢复上次备份。
- **单实例与批量操作**：支持按名称/版本/分组筛选、勾选多个实例批量校准。
- **跨整合包游玩时间转移**：以源整合包 `instance.cfg` 中的 `totalTimePlayed` 为转移量（不使用存档统计），支持**移动 (Move)**（源归零、目标累加）与**复制 (Copy)**（目标累加、源不变）；转移前自动检查外部修改冲突并为源/目标生成备份。

## 运行方式

### 方式一：直接运行 Release 程序
双击项目根目录快捷方式 `PrismPlaytimeCalibrator.lnk`，或直接运行：
```
src\PrismPlaytimeCalibrator.App\bin\Release\net8.0-windows\PrismPlaytimeCalibrator.exe
```

### 方式二：命令行构建与运行
```powershell
dotnet build PrismPlaytimeCalibrator.sln -c Release
dotnet run --project src\PrismPlaytimeCalibrator.App\PrismPlaytimeCalibrator.App.csproj -c Release
```

### 运行测试
```powershell
# 单元测试
dotnet run --project tests\PrismPlaytimeCalibrator.Tests\PrismPlaytimeCalibrator.Tests.csproj -c Release

# 只读扫描本机真实 Prism 目录（不修改任何文件）
dotnet run --project tests\PrismPlaytimeCalibrator.Tests\PrismPlaytimeCalibrator.Tests.csproj -c Release -- --smoke-real
```

## 注意事项

- 校准前建议**先关闭 Prism Launcher**，否则 Prism 退出时可能会用内存缓存覆写 `instance.cfg`。
- 所有自动备份均存放在可执行文件同级的 `backups\` 目录中，可通过界面右下角“打开备份目录”直接查看。
