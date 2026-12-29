using Avalonia.Headless.XUnit;
using Avalonia.Platform;
using MoniMS.App.Services;

namespace MoniMS.App.Tests;

// 리소스 주소(avares://<어셈블리 이름>/...)는 어셈블리 이름을 따른다. 이름을 바꾸고 주소를 놓치면
// 글꼴은 오류 없이 다른 글꼴로 넘어가므로, 주소가 지금 어셈블리를 가리키고 파일이 실제로 있는지 본다.
public sealed class AppAssetsTests
{
    private static string AssemblyName => typeof(Program).Assembly.GetName().Name!;

    [AvaloniaTheory]
    [InlineData("Assets/moniMS.ico")]
    [InlineData("Assets/Fonts/JetBrainsMono-Regular.ttf")]
    [InlineData("Assets/Fonts/JetBrainsMono-Bold.ttf")]
    public void Bundled_asset_exists_under_the_app_assembly(string path) =>
        Assert.True(AssetLoader.Exists(new Uri($"avares://{AssemblyName}/{path}")), path);

    [Fact]
    public void Default_font_points_at_the_app_assembly() =>
        Assert.StartsWith($"avares://{AssemblyName}/Assets/Fonts", Program.MonoFont);

    [AvaloniaFact]
    public void App_icon_bytes_load() =>
        Assert.NotEmpty(AppIcon.ReadBytes());
}
