using Avalonia.Headless.XUnit;
using MoniMS.Avalonia.ViewModels;
using MoniMS.Core.Localization;
using MoniMS.Core.Media;
using MoniMS.Core.Presets;
using SkiaSharp;

namespace MoniMS.Avalonia.Tests;

/// <summary>음악 위젯 view model. 타이머는 기다리지 않고 시계 한 번(Tick)을 직접 부른다.</summary>
public sealed class MediaWidgetViewModelTests : IDisposable
{
    private readonly FakeMedia _media = new();
    private readonly FakeVolume _volume = new();

    public void Dispose() => _media.Dispose();

    private MediaWidgetViewModel Create() => new(_media, _volume);

    private static NowPlaying Song(string title = "Song", string artist = "Artist", string album = "Album",
        string app = "Spotify", string sessionId = "s1", string[]? processes = null, byte[]? art = null,
        double positionSeconds = 100, bool canSeek = true) =>
        new(sessionId, new MediaAppInfo(app, processes ?? ["spotify"]), title, artist, album,
            IsPlaying: false, CanPlayPause: true, CanNext: true, CanPrevious: true, CanSeek: canSeek,
            Position: TimeSpan.FromSeconds(positionSeconds), Duration: TimeSpan.FromSeconds(200),
            PositionUpdatedAt: DateTimeOffset.Now, PlaybackRate: 1, Thumbnail: art);

    private static byte[] Png(SKColor color)
    {
        using var bitmap = new SKBitmap(new SKImageInfo(8, 8, SKColorType.Bgra8888, SKAlphaType.Premul));
        bitmap.Erase(color);
        using var data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    [AvaloniaFact]
    public void Empty_state_shows_the_hint_or_unavailable_text()
    {
        using var vm = Create();
        Assert.False(vm.HasMedia);
        Assert.Equal("Nothing playing", vm.Title);
        Assert.Equal("Play music in Spotify, YouTube or YouTube Music", vm.Subtitle);

        _media.IsAvailable = false;
        using var unavailable = Create();
        Assert.Equal("Windows media controls aren't available on this PC", unavailable.Subtitle);
    }

    [AvaloniaFact]
    public void Title_falls_back_to_the_app_name_and_subtitle_skips_duplicates()
    {
        using var vm = Create();
        _media.Current = Song(title: "", artist: "Same", album: "Same");
        vm.SetActive(true);
        Assert.True(vm.HasMedia);
        Assert.Equal("Spotify", vm.Title);
        Assert.Equal("Same", vm.Subtitle);

        _media.Current = Song(artist: "A", album: "B");
        _media.Raise();
        Assert.Equal("Song", vm.Title);
        Assert.Equal("A · B", vm.Subtitle);
    }

    [AvaloniaFact]
    public void SetActive_acquires_once_and_release_is_balanced()
    {
        using var vm = Create();
        vm.SetActive(true);
        vm.SetActive(true);
        Assert.Equal(1, _media.Acquired);
        Assert.Equal(0, _media.Released);

        vm.SetActive(false);
        vm.SetActive(false);
        Assert.Equal(1, _media.Released);

        // 꺼진 뒤에는 미디어 변경을 따라가지 않는다
        _media.Current = Song();
        _media.Raise();
        Assert.False(vm.HasMedia);
    }

    [AvaloniaFact]
    public void Clock_moves_progress_without_seeking()
    {
        using var vm = Create();
        _media.Current = Song(positionSeconds: 100);
        vm.SetActive(true);
        Assert.Equal(0.5, vm.Progress, 3);

        _media.Current = Song(positionSeconds: 150);
        vm.Tick();
        Assert.Equal(0.75, vm.Progress, 3);
        Assert.Equal("2:30", vm.PositionText);
        Assert.Empty(_media.SeekCalls);
    }

    [AvaloniaFact]
    public void Pressing_the_bar_seeks_once_on_release()
    {
        using var vm = Create();
        _media.Current = Song();
        vm.SetActive(true);

        vm.BeginSeek();
        vm.Progress = 0.2;
        vm.Progress = 0.4;
        vm.Progress = 0.6;
        Assert.Empty(_media.SeekCalls);
        vm.EndSeek();

        Assert.Equal([TimeSpan.FromSeconds(120)], _media.SeekCalls);
    }

    [AvaloniaFact]
    public void Releasing_without_moving_does_not_seek()
    {
        using var vm = Create();
        _media.Current = Song();
        vm.SetActive(true);

        vm.BeginSeek();
        vm.EndSeek();

        Assert.Empty(_media.SeekCalls);
    }

    [AvaloniaFact]
    public void Clock_does_not_fight_the_pointer_while_seeking()
    {
        using var vm = Create();
        _media.Current = Song(positionSeconds: 100);
        vm.SetActive(true);

        vm.BeginSeek();
        vm.Progress = 0.9;
        _media.Current = Song(positionSeconds: 20);
        vm.Tick();

        Assert.Equal(0.9, vm.Progress, 3);
        Assert.Equal("3:00", vm.PositionText);
    }

    [AvaloniaFact]
    public void Going_inactive_mid_press_does_not_freeze_the_bar()
    {
        using var vm = Create();
        _media.Current = Song(positionSeconds: 100);
        vm.SetActive(true);
        vm.BeginSeek();
        vm.Progress = 0.9;

        vm.SetActive(false); // 누른 채 창이 닫혔다: 놓음 알림은 오지 않는다
        _media.Current = Song(positionSeconds: 20);
        vm.SetActive(true);

        Assert.Equal(0.1, vm.Progress, 3);
        vm.EndSeek();
        Assert.Empty(_media.SeekCalls);
    }

    [AvaloniaFact]
    public void App_target_uses_the_app_volume_and_system_target_the_system_volume()
    {
        _volume.App = new VolumeState(0.3f, false);
        _volume.System = new VolumeState(0.8f, false);
        using var vm = Create();
        _media.Current = Song();
        vm.SetActive(true);

        Assert.True(vm.VolumeAvailable);
        Assert.Equal(30, vm.VolumeLevel);
        vm.VolumeLevel = 50;
        Assert.Equal(["App 0.5"], _volume.Sets);

        vm.SetVolumeTarget(MediaVolumeTarget.System);
        Assert.Equal(80, vm.VolumeLevel);
        vm.VolumeLevel = 20;
        Assert.Equal(["App 0.5", "System 0.2"], _volume.Sets);
    }

    [AvaloniaFact]
    public void Raising_the_volume_unmutes()
    {
        _volume.App = new VolumeState(0.3f, true);
        using var vm = Create();
        _media.Current = Song();
        vm.SetActive(true);
        Assert.True(vm.IsMuted);

        vm.VolumeLevel = 50;

        Assert.False(vm.IsMuted);
    }

    [AvaloniaFact]
    public void Wheel_moves_two_per_notch_and_stops_at_the_ends()
    {
        _volume.App = new VolumeState(0.5f, false);
        using var vm = Create();
        _media.Current = Song();
        vm.SetActive(true);

        vm.NudgeVolume(3);
        Assert.Equal(56, vm.VolumeLevel);
        vm.NudgeVolume(100);
        Assert.Equal(100, vm.VolumeLevel);
        vm.NudgeVolume(-100);
        Assert.Equal(0, vm.VolumeLevel);
    }

    [AvaloniaFact]
    public void Volume_glyph_follows_mute_and_level()
    {
        using var vm = Create();
        Assert.Equal("\uE992", vm.VolumeGlyph);
        vm.VolumeLevel = 10;
        Assert.Equal("\uE993", vm.VolumeGlyph);
        vm.VolumeLevel = 50;
        Assert.Equal("\uE994", vm.VolumeGlyph);
        vm.VolumeLevel = 90;
        Assert.Equal("\uE995", vm.VolumeGlyph);
        vm.IsMuted = true;
        Assert.Equal("\uE74F", vm.VolumeGlyph);
    }

    [AvaloniaFact]
    public void Volume_tooltip_explains_why_it_is_unavailable()
    {
        using var vm = Create();
        _media.Current = Song(app: "Chrome", processes: []);
        vm.SetActive(true);
        Assert.False(vm.VolumeAvailable);
        Assert.Equal("MoniMS can't change the volume of Chrome. Choose Windows volume in Settings → Media widget.", vm.VolumeToolTip);

        _media.Current = Song(app: "Spotify", sessionId: "s2"); // 프로세스는 알지만 소리 세션이 없다
        _media.Raise();
        Assert.False(vm.VolumeAvailable);
        Assert.Equal("Spotify hasn't played any sound yet", vm.VolumeToolTip);
    }

    [AvaloniaFact]
    public async Task Late_art_is_discarded_and_disposed()
    {
        using var vm = Create();
        var discarded = new List<global::Avalonia.Media.Imaging.Bitmap>();
        vm.ArtDiscarded = discarded.Add;

        _media.Current = Song(sessionId: "a", art: Png(SKColors.Red)); // 곡 A 디코딩 시작
        vm.SetActive(true);
        var first = vm.PendingArt!;
        _media.Current = Song(sessionId: "b", art: Png(SKColors.Blue)); // 끝나기 전에 곡 B
        _media.Raise();
        var second = vm.PendingArt!;
        await Task.WhenAll(first, second);

        Assert.NotNull(vm.Art);
        var late = Assert.Single(discarded);
        Assert.NotSame(vm.Art, late);
        Assert.Throws<ObjectDisposedException>(() => late.PixelSize);
        Assert.Equal(256, vm.Art.PixelSize.Width); // 256 너비로 디코딩 // 화면에 남은 그림은 멀쩡하다
    }

    [AvaloniaFact]
    public async Task Replaced_art_is_disposed_after_the_swap()
    {
        using var vm = Create();
        _media.Current = Song(sessionId: "a", art: Png(SKColors.Red));
        vm.SetActive(true);
        await vm.PendingArt!;
        var old = vm.Art;
        Assert.NotNull(old);

        _media.Current = Song(sessionId: "b", art: Png(SKColors.Blue));
        _media.Raise();
        await vm.PendingArt!;

        Assert.NotNull(vm.Art);
        Assert.NotSame(old, vm.Art);
        Assert.Throws<ObjectDisposedException>(() => old.PixelSize);
        Assert.Equal(256, vm.Art.PixelSize.Width); // 256 너비로 디코딩
    }

    [AvaloniaFact]
    public async Task Corrupt_art_shows_no_picture()
    {
        using var vm = Create();
        _media.Current = Song(art: [1, 2, 3]);
        vm.SetActive(true);

        await vm.PendingArt!;

        Assert.Null(vm.Art);
    }

    [AvaloniaFact]
    public void Language_change_rewrites_the_empty_text()
    {
        using var vm = Create();
        try
        {
            Localizer.Instance.Apply(AppLanguage.Korean);
            Assert.Equal(Localizer.Instance["Media.Widget.Empty.Title"], vm.Title);
            Assert.NotEqual("Nothing playing", vm.Title);
            Assert.Equal(Localizer.Instance["Media.Widget.Play"], vm.PlayPauseToolTip);
        }
        finally
        {
            Localizer.Instance.Apply(AppLanguage.English);
        }
        Assert.Equal("Nothing playing", vm.Title);
    }
}
