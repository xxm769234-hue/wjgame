# PC 服务器版打包

独立 Windows 64 位发布版本，连接 `https://api.shuyumengxing.com/api` 和 `wss://api.shuyumengxing.com/api/ws/realtime`。账号登录和业务请求仍使用原有服务器认证、隐私与运行策略。

## 构建

1. 执行 `python Tools/pc/prepare_windows_release.py --label 20261202-PC-Server`。
2. 通过 Unity 2022.3.62f3c1，以 `-batchmode -nographics -quit -projectPath <Staging> -buildTarget Win64 -executeMethod WindowsServerBuild.Build -logFile <unity-build.log>` 构建。
3. 对产物运行 `ShuYuMengXing.exe -batchmode -nographics -bookdream-release-check <Checks> -logFile <runtime.log>`，检查进程退出码和 `runtime-check.json`。
4. 去掉 `-batchmode -nographics` 再执行检查探针，使用隐藏窗口和 Direct3D 11 验证登录面板，并保存离屏渲染的 `login-preview.png`。
5. 执行 `python Tools/content/tests/check_client_channels.py --output <Checks>`。
6. 执行 `python Tools/pc/package_windows_release.py <Builds/PC/版本> D:/ShuYuMengXing/Updates/版本`。

准备脚本复制 Assets、Packages、ProjectSettings 到隔离目录，仅在副本中调整 PC 导入设置、服务器地址与发布标识。`--resume` 用于接着配置尚未运行 Unity 的同一份副本。不能对已有正式交付目录覆盖写入。

## 发布模式

`BOOKDREAM_DIRECT_PC` 仅在普通 PC 发布副本定义，跳过 Steam 专用登录渠道目录；`DISABLESTEAMWORKS` 关闭 Steam 入口并排除其适配程序集。现有普通 Windows/Steam 构建与微信行为不变。正式服务器匿名 `/api/client/channels` 返回 401，而 DEFAULT 运行策略可正常获取，因此普通 PC 包沿用原账号认证流程。

四个游戏场景和动态 Resources 资源随包提供，避免 Windows 使用 WebGL 专用资源包。使用 Mono Release、低级别托管剥离、LZ4HC 和 PC DXT5 Crunch 纹理压缩。常规单图最大 1024、静态背景通常最大 2048、图标和角色/特效动画帧最大 512；全屏动态背景通过环境与关卡背景序列的帧引用识别，保留原有尺寸上限，不受动画 512 规则影响。伤害数字、地块序列帧与角色碎片图集保留原尺寸，构建时强制校验。多切片图集保持原上限，CPU 透明度检测贴图保持可读 RGBA32；音频使用 Vorbis。全部尺寸修改限定于 Standalone 平台副本。

检查探针仅在传入 `-bookdream-release-check` 时执行，不会登录、创建账号、修改线上数据或自动进入玩法场景。它验证正式程序的地址、账号渠道、四个场景入口、本地云朵/字体资源和服务器运行策略，并打开账号登录面板检查输入框。启用图形设备时，将当前 UI 临时送到离屏相机，检查画面非空并保存预览；此操作只发生在检查进程退出前。账号业务与 WebSocket 完整连接需要登录后另行验收。

打包器校验文件复制和 ZIP CRC，保留运行必需目录，排除调试符号与 Unity 标记的不交付目录，生成大小和 SHA-256 清单及中文运行说明。

全屏背景新增 `python Tools/pc/check_pc_backgrounds.py` 导入规则回归检查，以及 `ValidatePcBackgrounds.Run` Unity 检查（需要图形设备）。打包前必须生成 `Checks/background-check.json`，覆盖全部 12 组、959 帧的原图/导入尺寸、帧引用与实际背景组件渲染。运行探针另查成品中默认背景 90 帧和天空平台 73 帧，分别为 1920×1080 与 1280×720。背景原素材不是原生 4K，不通过放大图片伪造细节。

## 显示回归验证

`Tools/pc/ValidatePcVisuals.cs` 复制到隔离项目 `Assets/Editor` 后，以 `-batchmode -quit -executeMethod ValidatePcVisuals.Run` 运行，保留图形设备，不加 `-nographics`。检查全部 14 种伤害数字、8 列 5 档角色碎片、6 种地块动画每帧采样边界，以及 16:9、超宽和 4:3 的抽卡背景、重复刷新布局和动画覆盖范围；预览图与结果写入构建目录的 `Checks`。实际 PC 程序探针另外检查发布资源中的数字、碎片和地块动画，避免只验证编辑器资源。
