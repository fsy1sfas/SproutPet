# 构建与开发

## 本机构建

在 Windows x64 安装 .NET Framework 4.8、Visual Studio 2022（或 Build Tools 的 C# 组件）、Windows SDK 10.0.19041 或更新版本。脚本用 vswhere 定位 Roslyn，通过 Windows SDK 的 Windows.winmd 引用 WinML。若需要手动指定编译器，确保当前路径能找到支持 C# 7.3 的 csc.exe。

```powershell
.\build.ps1
.\build.ps1 -Test
.\tests\smoke.ps1
```

`build.ps1 -Run` 在构建后启动工坊。第一次构建不需要 Python、包管理器或网络。编译结果、自动截图和测试作品位于被 Git 忽略的 `bin` 目录。

如需运行较慢的动态 GIF 编码回读测试，在同一 PowerShell 窗口执行以下命令。

```powershell
$env:SPROUT_FULL = '1'
.\build.ps1 -Test
```

测试需要图形桌面。它创建短暂的 WPF 窗口以执行界面布局、导入、切图、模型推理和桌面交互测试。网络部分使用本地模拟处理器，不读取真实密钥。进程启动测试只检查本次由脚本创建的窗口，结束时关闭这些实例。

## 分享包

在项目根目录执行 `.\tools\release.ps1`，可依次构建、执行完整测试、单独启动并关闭测试程序，最后创建用户版 ZIP。默认保存在 `bin\release`。如果同名文件已存在，请通过 `-Destination` 指定一个新的输出目录。脚本不访问 GitHub，也不会向外投稿。

## 工程布局

| 模块 | 职责 |
| --- | --- |
| src/Core.cs | 工程模型、帧时长、读写和输入限制 |
| src/Editor.xaml、Editor.cs、Studio.cs | WPF 控件样式、编辑状态、快捷键、撤销、预览和属性页 |
| src/Artwork.cs、Cutout.cs | 图像与 GIF 解码、透明区域裁边、纯色去底、离线主体识别 |
| src/PetView.cs、DesktopPet.cs | 编辑器和导出程序共用的绘制、运动、鼠标与托盘 |
| src/Dialogs.cs、Spots.cs | 修边、逐帧编辑、网格切分和点击区域 |
| src/Share.cs、Export.cs | GIF、参考图、动态图标和独立 EXE |
| src/ImageApi.cs | 用户主动触发的图片服务请求，仅编译进制作器 |
| src/Player.cs | 读取本程序尾部的角色包，启动单个桌宠窗口 |

新增一个角色只需要图像、配置和动作帧。一个工程由 ZIP 容器里的 `pet.json` 及编号 PNG 组成，版本为 1。解码时按编号从流读取图片，不提取任意路径，也不执行工程内的脚本。角色包不包含付款信息、密钥或本机绝对路径。

导出时从程序资源取出预编译的播放器，尝试写入角色图标，再追加角色包、四字节小端长度和结束标记 `SPROUTPET01!`。保存前会再次读取工程，最后才替换目标文件。播放器不包含工坊、图片服务、原始示例图集或抠图模型。

## 更新抠图模型

[第三方说明](../THIRD_PARTY.md) 中有下载来源与摘要。一般构建直接使用仓库的兼容版本，不要重新转换。仅需调试转换时，在独立 Python 环境中安装 numpy、onnx 和 onnxruntime，将上游原件作为唯一参数传给 `tools/convert_model.py`。它会先核对原件摘要，比较转换前后的输出，再生成仓库中的模型。

## 目前的验证边界

已在一台 Windows 10 专业版 x64、.NET Framework 4.8 系列运行环境中构建和测试。未实测 Windows 11、不同厂商显卡、混合缩放多显示器、所有 WebP 解码扩展或商业代码签名。在线服务测试为模拟响应，不表示账号权限、余额和实际生成质量已经验证。
