namespace MoniMS.Avalonia.Services;

/// <summary>설정 창이 쓰는 대화상자. 테스트에서는 가짜로 바꿔 끼운다.</summary>
public interface IDialogService
{
    /// <summary>예/아니요를 묻는다. warning이면 예 버튼을 위험 색으로 보여 준다.</summary>
    Task<bool> ConfirmAsync(string message, bool warning = false);

    /// <summary>오류 메시지를 확인 단추 하나로 보여 준다.</summary>
    Task ShowErrorAsync(string message);

    /// <summary>글자 한 줄을 묻는다. 취소하면 null.</summary>
    Task<string?> AskTextAsync(string title, string label, string initial);

    /// <summary>사진/GIF 한 장을 고른다. 취소하면 null.</summary>
    Task<string?> PickImageAsync();

    /// <summary>폴더를 여러 개 고른다. 취소하면 빈 목록.</summary>
    Task<IReadOnlyList<string>> PickFoldersAsync();
}
