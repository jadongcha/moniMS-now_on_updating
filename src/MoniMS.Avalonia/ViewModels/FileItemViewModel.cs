using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using MoniMS.Avalonia.Services;
using MoniMS.Core.Files;

namespace MoniMS.Avalonia.ViewModels;

/// <summary>파일 위젯 목록의 한 줄 (파일 또는 폴더).</summary>
public sealed partial class FileItemViewModel : ObservableObject
{
    private readonly FileIconCache _icons;
    private Bitmap? _icon;
    private bool _iconRequested;

    public FileItemViewModel(FileEntry entry, FileIconCache icons)
    {
        Entry = entry;
        _icons = icons;
    }

    public FileEntry Entry { get; private set; }
    public string Path => Entry.FullPath;
    public string Name => Entry.Name;
    public string DisplayName => Entry.BaseName;
    public string Extension => Entry.Extension;
    public bool IsFolder => Entry.IsFolder;
    public bool IsHidden => Entry.IsHidden;

    /// <summary>숨김 항목은 흐리게 보인다.</summary>
    public double RowOpacity => IsHidden ? 0.6 : 1;

    /// <summary>화면에 보일 때 처음 읽는다 (목록은 보이는 줄만 만들므로 큰 폴더도 빠르다).</summary>
    public Bitmap? Icon
    {
        get
        {
            if (!_iconRequested)
            {
                _iconRequested = true;
                _icon = _icons.Get(Entry.FullPath, Entry.IsFolder, Entry.Attributes, icon =>
                {
                    _icon = icon;
                    OnPropertyChanged(nameof(Icon));
                });
            }
            return _icon;
        }
    }

    /// <summary>이름을 바꾸는 중 (이름 칸이 입력 상자로 바뀐다).</summary>
    [ObservableProperty] private bool _isRenaming;

    /// <summary>파일을 끌어 이 폴더 위에 올려 둔 상태.</summary>
    [ObservableProperty] private bool _isDropTarget;

    /// <summary>목록 상자의 글자 찾기가 쓰는 문자열.</summary>
    public override string ToString() => Name;

    /// <summary>다시 읽었을 때 같은 항목인데 속성(숨김 등)이나 이름의 대소문자만 바뀐 경우 (a.txt → A.txt).</summary>
    internal void Update(FileEntry entry)
    {
        if (entry.Attributes == Entry.Attributes && string.Equals(entry.FullPath, Entry.FullPath, StringComparison.Ordinal))
            return;
        Entry = entry;
        OnPropertyChanged(string.Empty); // 모든 표시 값
    }
}
