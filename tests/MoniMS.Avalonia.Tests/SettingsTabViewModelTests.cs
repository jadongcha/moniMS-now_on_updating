using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Microsoft.Extensions.Logging.Abstractions;
using MoniMS.Avalonia.Services;
using MoniMS.Avalonia.ViewModels;
using MoniMS.Core.Localization;
using MoniMS.Core.Media;
using MoniMS.Core.Presets;
using MoniMS.Core.Settings;

namespace MoniMS.Avalonia.Tests;

/// <summary>사진·파일·음악 탭 view model.</summary>
public sealed class SettingsTabViewModelTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "moniMS-tabs-" + Guid.NewGuid().ToString("N"));
    private readonly SettingsStore _settings;
    private readonly FakeDialogs _dialogs = new();

    public SettingsTabViewModelTests()
    {
        Directory.CreateDirectory(_dir);
        _settings = new SettingsStore(Path.Combine(_dir, "settings.json"));
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private MediaWidgetController MediaController() => TestControllers.Media(_settings);

    [AvaloniaFact]
    public void Players_text_is_translated_and_lists_sessions()
    {
        var media = new FakeMedia
        {
            Sessions = [new MediaSessionInfo("1", "Spotify", true, "Song", "Artist"), new MediaSessionInfo("2", "Chrome", false, "", "")],
        };
        var vm = new MediaWidgetSettingsViewModel(MediaController(), media, new FakeTheme());
        try
        {
            Assert.Equal("• Spotify: playing · Song – Artist\n• Chrome: paused", vm.PlayersText);
            Assert.Equal(["The app that's playing", "Windows volume"], vm.VolumeTargets);

            Localizer.Instance.Apply(AppLanguage.Korean);

            Assert.Equal("• Spotify: 재생 중 · Song – Artist\n• Chrome: 일시 정지", vm.PlayersText);
            Assert.Equal(["재생 중인 앱", "Windows 음량"], vm.VolumeTargets);

            media.Sessions = [];
            media.Raise();
            Assert.StartsWith("지금은 없습니다", vm.PlayersText);

            media.IsAvailable = false;
            media.Raise();
            Assert.Equal("이 PC에서는 Windows 미디어 제어를 쓸 수 없습니다.", vm.PlayersText);
        }
        finally
        {
            Localizer.Instance.Apply(AppLanguage.English);
            vm.Detach();
        }
    }

    [AvaloniaFact]
    public void Media_volume_target_survives_a_language_change()
    {
        var controller = MediaController();
        controller.Update(l => l.VolumeTarget = MediaVolumeTarget.System);
        var vm = new MediaWidgetSettingsViewModel(controller, new FakeMedia(), new FakeTheme());
        try
        {
            Assert.Equal(1, vm.VolumeTargetIndex);

            Localizer.Instance.Apply(AppLanguage.Korean);

            Assert.Equal(1, vm.VolumeTargetIndex);
            Assert.Equal(MediaVolumeTarget.System, controller.Layout.VolumeTarget);
        }
        finally
        {
            Localizer.Instance.Apply(AppLanguage.English);
            vm.Detach();
        }
    }

    [Fact]
    public void Media_detach_releases_and_stops_listening()
    {
        var media = new FakeMedia();
        var vm = new MediaWidgetSettingsViewModel(MediaController(), media, new FakeTheme());
        Assert.Equal(1, media.Acquired);

        vm.Detach();
        media.Sessions = [new MediaSessionInfo("1", "Foobar", true, "", "")];
        media.Raise();

        Assert.Equal(1, media.Released);
        Assert.DoesNotContain("Foobar", vm.PlayersText);
    }

    [Fact]
    public async Task Adding_folders_selects_them()
    {
        var folder = Path.Combine(_dir, "docs");
        var controller = new FileWidgetController(_settings, NullLogger<FileWidgetController>.Instance);
        var vm = new FileWidgetSettingsViewModel(controller, _dialogs);
        _dialogs.Folders = [folder];

        await vm.AddFolderCommand.ExecuteAsync(null);

        Assert.Single(vm.Folders);
        Assert.Equal(folder, vm.SelectedFolder?.Path);
        Assert.True(vm.HasFolders);
        vm.Detach();
    }

    [AvaloniaFact]
    public async Task Choosing_an_unreadable_image_shows_the_controller_error()
    {
        var bad = Path.Combine(_dir, "bad.png");
        File.WriteAllText(bad, "not an image");
        var controller = TestControllers.Image(_settings, new ImageStore(Path.Combine(_dir, "images")));
        var vm = new ImageWidgetViewModel(controller, _dialogs, TestLoaders.Create(), maxWidth: 1920);
        _dialogs.Image = bad;

        await vm.ChooseImageCommand.ExecuteAsync(null);

        Assert.Equal("'bad.png' is not an image MoniMS can open.", vm.Error);
        Assert.False(vm.HasImage);
        vm.Detach();
    }

    [Fact]
    public async Task Missing_folder_is_marked_not_available()
    {
        var folder = new SidebarFolderViewModel(Path.Combine(_dir, "nope"));
        await folder.Checked;

        Assert.False(folder.Exists);
        Assert.Equal(folder.Path + "\n(not available)", folder.ToolTip);
    }

    [Fact]
    public async Task Existing_folder_tooltip_is_just_the_path()
    {
        var folder = new SidebarFolderViewModel(_dir);
        await folder.Checked;

        Assert.True(folder.Exists);
        Assert.Equal(_dir, folder.ToolTip);
    }

    [AvaloniaFact]
    public async Task Existing_folder_gets_its_icon_after_the_check()
    {
        var folder = new SidebarFolderViewModel(_dir, new FileIconCache(new FakeFileIcons()));
        Assert.Null(folder.Icon); // 확인하기 전에는 요청하지 않는다
        await folder.Checked;

        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (folder.Icon is null && DateTime.UtcNow < deadline)
        {
            await Task.Delay(10);
            Dispatcher.UIThread.RunJobs();
        }

        Assert.NotNull(folder.Icon);
        Assert.Equal(1.0, folder.RowOpacity);
    }

    [AvaloniaFact]
    public async Task Not_available_tooltip_follows_the_language()
    {
        var controller = new FileWidgetController(_settings, NullLogger<FileWidgetController>.Instance);
        var missing = Path.Combine(_dir, "nope");
        controller.AddFolders([missing]);
        var vm = new FileWidgetSettingsViewModel(controller, _dialogs);
        try
        {
            var folder = vm.Folders.Single();
            await folder.Checked;

            Localizer.Instance.Apply(AppLanguage.Korean);

            Assert.Equal(missing + "\n(사용할 수 없음)", folder.ToolTip);
        }
        finally
        {
            Localizer.Instance.Apply(AppLanguage.English);
            vm.Detach();
        }
    }
}
