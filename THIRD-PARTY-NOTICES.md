# Third-party notices

MoniMS includes or depends on the following third-party components.

| Component | License | Notes |
|---|---|---|
| [JetBrains Mono](https://github.com/JetBrains/JetBrainsMono) | SIL Open Font License 1.1 | Bundled font. Full text: `src/MoniMS.App/Assets/Fonts/JetBrainsMono-OFL.txt` (also shipped next to the app in `Assets/Fonts`). |
| [Velopack](https://github.com/velopack/velopack) | MIT | Installer and auto-update. |
| [CommunityToolkit.Mvvm](https://github.com/CommunityToolkit/dotnet) | MIT | MVVM helpers. |
| [Microsoft.Extensions.DependencyInjection / Logging](https://github.com/dotnet/runtime) | MIT | Dependency injection and logging. |
| [Microsoft.Win32.SystemEvents](https://github.com/dotnet/runtime) | MIT | Detects screen lock and system color changes. |
| [System.Diagnostics.PerformanceCounter](https://github.com/dotnet/runtime) | MIT | Performance information. |
| [C#/WinRT](https://github.com/microsoft/CsWinRT) (Microsoft.Windows.CsWinRT, WinRT.Runtime) | MIT | Calls the Windows media controls for the media widget. |
| [.NET](https://github.com/dotnet/runtime) / [WPF](https://github.com/dotnet/wpf) | MIT | Runtime and UI framework (installed separately). |
| [Avalonia](https://github.com/AvaloniaUI/Avalonia) (Avalonia, Avalonia.Desktop, Avalonia.Themes.Fluent and their platform packages) | MIT | Cross-platform UI framework for the new app (`MoniMS.Avalonia`). |
| [SkiaSharp](https://github.com/mono/SkiaSharp) | MIT | Drawing for Avalonia, and picture/GIF decoding in the picture widget. Its native library includes [Skia](https://github.com/google/skia) (BSD-3-Clause) and other components listed in the package's `THIRD-PARTY-NOTICES.txt`. |
| [HarfBuzzSharp](https://github.com/mono/SkiaSharp) | MIT | Text shaping for Avalonia. Its native library is [HarfBuzz](https://github.com/harfbuzz/harfbuzz) ("Old MIT" license). |
| [ANGLE](https://github.com/AvaloniaUI/angle) (Avalonia.Angle.Windows.Natives) | BSD-3-Clause | OpenGL ES on Direct3D for Avalonia on Windows. |
| [MicroCom.Runtime](https://github.com/kekekeks/MicroCom) | MIT | COM interop used by Avalonia. |
| [Tmds.DBus.Protocol](https://github.com/tmds/Tmds.DBus) | MIT | D-Bus access used by Avalonia on Linux. |
