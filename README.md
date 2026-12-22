# 芽伴 SproutPet · 桌宠工坊

把照片、插画或 GIF 拖进来，给角色加上动作和台词，再导出一个朋友能直接运行的 Windows 桌宠。

**[下载 Windows x64 免安装版](https://github.com/fsy1sfas/SproutPet/releases/latest/download/SproutPet-0.2.0-windows-x64.zip)**　·　[使用手册](docs/guide.md)　·　[版本与校验文件](https://github.com/fsy1sfas/SproutPet/releases)　·　[反馈问题](https://github.com/fsy1sfas/SproutPet/issues)

![芽伴桌宠工坊，左侧预览角色和八种动作，右侧可以导入图片、调整大小和固定位置](docs/studio.png)

## 第一次打开

1. 解压下载的 ZIP，双击 **芽伴桌宠工坊.exe**。点一下黑猫头顶的小芽，或者按「喂块饼干」。
2. 把自己的图片拖进「形象」页。确认抠图、取个名字，点 **放到桌面**。
3. 把桌宠拖到喜欢的位置，松手后它会留在那里。按鼠标中键喂饼干，滚轮缩放，右键退出。

默认固定位置，仍可眨眼、睡觉和响应鼠标。想让它自己散步、跟随鼠标或落到任务栏，可以在「互动」页分别开启。隐藏或开启鼠标穿透后，双击系统托盘图标即可找回。

## 让角色有自己的反应

<img src="docs/pat.gif" align="right" width="180" alt="由工坊导出的黑猫摸头动图">

- **动作**　用 GIF、连续 PNG 或九宫格配置动作，编辑单帧时长、顺序和台词。随附黑猫芽芽、草莓兔莓莓和小邮差三套可编辑工程。
- **点击彩蛋**　在耳朵、尾巴或背包上指定区域，设置专属动作和一句话。[看看区域编辑器](docs/spots.png)
- **本地抠图**　自动识别主体，使用擦除和恢复笔修边。[查看照片示例](docs/mask.png)

单张静态图能做呼吸、摇摆和弹跳等基础动效。真实的闭眼和迈步需要对应的姿势帧，可以自己画、[导入动作表](docs/sheet.png)，或使用可选的 AI 生图功能。

<br clear="right">

## 保存与分享

| 想做什么 | 在工坊里怎么做 |
| --- | --- |
| 送给朋友，双击就能运行 | 导出 EXE。单个 Windows 程序内含角色、动作和台词。 |
| 留着以后继续改 | 按 Ctrl+S 保存为 `.sprout`。拖回工坊即可编辑。 |
| 先看看动起来的效果 | 导出循环 GIF，可选透明背景、草地或星夜。 |
| 继续画下一套动作 | 保存透明 PNG 或九宫格参考图。 |

## 隐私和兼容性

制作、抠图、试养和打包都在本机完成，无需账号或密钥。固定位置保存在本机，不随作品导出。

如需在线生图，可复制提示词自行使用，也可配置百炼万相、OpenAI 或兼容接口。只有确认直接生成后，才会向所选服务商发送提示词、所需参考图和密钥。服务商可能收费。密钥不会保存在工程或导出的程序中。[配置说明与测试范围](docs/guide.md)

适用于 Windows x64，需要 .NET Framework 4.8。当前版本在 Windows 10 上测试，Windows 11 和混合缩放多屏环境仍待验证。程序暂未签名，请只运行可信来源的 EXE。静态 WebP 依赖系统解码器。

## 从源码构建

安装 Visual Studio 2022 或 Build Tools 的 C# 编译器，以及 Windows 10/11 SDK。在仓库根目录使用 PowerShell 运行以下命令。

```powershell
.\build.ps1
.\bin\SproutPet.exe
```

[构建与回归测试](docs/development.md)　·　[MIT 许可](LICENSE)　·　[模型与插画来源](THIRD_PARTY.md)

由 [fsy1sfas](https://github.com/fsy1sfas) 使用 AI 辅助开发。
