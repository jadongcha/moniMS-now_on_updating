using MoniMS.Platform.Windows.Media;

namespace MoniMS.Platform.Windows.Tests;

public class MediaAppsTests
{
    [Theory]
    [InlineData("Spotify.exe", "Spotify", "Spotify")]
    [InlineData("SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify", "Spotify", "Spotify")] // 스토어판
    [InlineData("Chrome", "Chrome", "chrome")]
    [InlineData("MSEdge", "Edge", "msedge")]
    [InlineData("308046B0AF4A39CB", "Firefox", "firefox")]
    [InlineData("Chrome._crx_cinhimbnkkaeohfgghhklpknlkffjgod", "YouTube Music", "chrome")] // Chrome에 설치한 YouTube Music
    [InlineData("MSEdge._crx_cinhimbnkkaeohfgghhklpknlkffjgod", "YouTube Music", "msedge")]
    [InlineData("com.github.th-ch.youtube-music", "YouTube Music", "YouTube Music")] // YouTube Music 데스크톱 앱
    [InlineData(@"C:\Program Files\foobar2000\foobar2000.exe", "foobar2000", "foobar2000")]
    [InlineData("Microsoft.ZuneMusic_8wekyb3d8bbwe!Microsoft.ZuneMusic", "Media Player", "Microsoft.Media.Player")]
    [InlineData("Contoso.Player_abc123!Player", "Player", "Player")]
    public void Apps_are_recognized_from_their_app_id(string appId, string name, string process)
    {
        var app = MediaApps.Describe(appId);
        Assert.Equal(name, app.Name);
        Assert.Equal([process], app.ProcessNames);
    }

    [Fact]
    public void Store_app_named_App_uses_the_package_name_and_has_no_process_guess()
    {
        var app = MediaApps.Describe("Contoso.MusicPlayer_abc123!App");
        Assert.Equal("MusicPlayer", app.Name);
        Assert.Empty(app.ProcessNames); // 음량은 바꿀 수 없다고 안내
    }

    [Fact]
    public void Unknown_app_id_is_shown_as_is()
    {
        Assert.Equal("Unknown app", MediaApps.Describe("").Name);
        Assert.Equal("SomePlayer", MediaApps.Describe("SomePlayer").Name);
        Assert.Empty(MediaApps.Describe("SomePlayer").ProcessNames);
    }
}
