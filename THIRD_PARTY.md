# 第三方组件和素材

## U²-Netp

后台抠图使用 Xuebin Qin、Zichen Zhang、Chenyang Huang、Masood Dehghan、Osmar R. Zaiane 与 Martin Jagersand 的 U²-Net 工作。模型随制作器提供，独立桌宠不包含模型。

- [原始研究和实现](https://github.com/xuebinqin/U-2-Net) 与 [Apache 2.0 许可证原文](https://github.com/xuebinqin/U-2-Net/blob/master/LICENSE)。仓库也保留了[许可副本](assets/U2Net-LICENSE.txt)。
- [ONNX 来源](https://github.com/danielgatis/rembg/releases/download/v0.0.0/u2netp.onnx) 和 [rembg 的模型记录](https://github.com/danielgatis/rembg/blob/main/rembg/sessions/u2netp.py)。应用没有打包 Python 或 rembg 程序。
- 上游原件的 SHA-256 为 `309c8469258dda742793dce0ebea8e6dd393174f89934733ecc8b14c76f4ddd8`。
- 2026-12-22，SproutPet 对固定 320 像素输入的模型做了兼容性转换。保留权重，折叠静态形状节点，使用可分离矩阵实现半像素双线性插值，保留主掩码输出，目标为旧版 WinML 支持的算子集。转换工具见 [tools/convert_model.py](tools/convert_model.py)。
- 本仓库转换后文件的 SHA-256 为 `2dd07402b5d9ee6397c1fa908ad72aa73c72f0b3ba42214db824dcebb16468f4`。重新运行工具可能因库版本或节点顺序出现不同文件摘要，工具会另行核对数值误差。

## 插画

示例角色、场景和用于测试的柯基图片由内置图像生成工具按本项目的[提示词](docs/art-prompts.md)制作。程序图标根据角色图生成。除另有标注的组件外，项目方将自己有权许可的代码和随附示例按本项目的 MIT 许可提供。用户导入的照片、图画及其权利归属不因使用工坊而改变。请确认有权使用和公开相应素材。

## 平台

应用使用 Windows 自带的 .NET Framework、WPF 和 WinML 接口。在线生图服务独立运营，账号、服务条款与计费由所选服务商管理。程序不包含共享密钥或免费额度。
