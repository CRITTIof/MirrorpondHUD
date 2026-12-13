using System.Runtime.CompilerServices;

// 宿主与契约分属两个程序集：Log / Json 仍是内部实现，只对宿主开放。
[assembly: InternalsVisibleTo("MirrorpondHUD")]
// A2-05：ScreenInfo / ScreenGeometry 下沉后，测试工程（FreeLayoutModelTests 用假屏验证布局换算）
// 需要直接构造这些内部类型。只对测试开放，插件仍然看不到它们。
[assembly: InternalsVisibleTo("MirrorpondHUD.Tests")]
