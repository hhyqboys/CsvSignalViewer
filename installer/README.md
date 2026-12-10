# 信号绘图（CsvSignalViewer）MSI 打包

本目录是独立的安装包工程，与 TestingSoftware 等其它产品互不影响。

## 隔离设计（装在一起也不冲突）

- 独立 `UpgradeCode` / `ProductCode`：`MajorUpgrade` 只作用于本产品，不会去卸载或覆盖其它产品。
- 独立安装目录：`%ProgramFiles%\CsvSignalViewer`。
- 独立注册表键：`HKLM\Software\CsvSignalViewer`（快捷方式组件的 KeyPath）。
- 独立开始菜单组 `CsvSignalViewer`，快捷方式名固定「信号绘图」，不占据其它产品的菜单项。

## 构建

需要 .NET 8 SDK 与 WiX Toolset（本项目用 WiX v7，`wix.exe` 在 PATH 中）。

```powershell
# 先出程序本体
dotnet build -c Release

# 再出 MSI（输出到 installer\Output）
powershell -ExecutionPolicy Bypass -File installer\build-msi.ps1
```

生成物：`installer\Output\CsvSignalViewer-1.0.0-x64.msi`

## 说明

- MSI 不含 .NET 运行时：目标机需要 .NET 8 Desktop Runtime（WPF）。
- 安装为「所有用户」（perMachine），需要管理员权限。
- 卸载：控制面板 → 程序和功能 → 信号绘图。
- 升级时递增 `Version` 即可，`MajorUpgrade` 会自动移除旧版本，但只针对本产品的 `UpgradeCode`。
