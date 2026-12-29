using System.Text.RegularExpressions;

namespace MoniMS.Avalonia.Tests;

/// <summary>화면 문구는 모두 리소스({l:T 키})에서 와야 한다. XAML에 글자를 직접 쓰면 번역되지 않는다.</summary>
public partial class NoLiteralTextTests
{
    /// <summary>번역하지 않는 글자 (앱 이름, 위젯 창 제목, 아이콘 글꼴 이름, 화살표). 위젯 창 제목은 화면에 보이지 않는다.</summary>
    private static readonly string[] Allowed = ["MoniMS", "MoniMS Widget", "MoniMS Image Widget", "MoniMS Media Widget", "MoniMS File Widget", "Segoe Fluent Icons, Segoe MDL2 Assets", "▲", "▼"];

    // 화면에 보이는 속성에 글자(문자)로 시작하는 값이 있으면 직접 쓴 문구다. {로 시작하면 바인딩·리소스다.
    [GeneratedRegex(@"\s(?<attr>Text|Content|Header|Title|ToolTip\.Tip|Watermark|AutomationProperties\.Name)=""(?<value>[^""]*)""")]
    private static partial Regex TextAttribute();

    // 요소 안에 직접 쓴 글자: <TextBlock>Hello</TextBlock>
    [GeneratedRegex(@">(?<value>[^<>]*\p{L}[^<>]*)<")]
    private static partial Regex ElementText();

    [GeneratedRegex(@"<!--.*?-->", RegexOptions.Singleline)]
    private static partial Regex Comment();

    [Fact]
    public void Views_have_no_literal_ui_text()
    {
        var views = Directory.GetFiles(Path.Combine(RepoRoot(), "src", "MoniMS.Avalonia", "Views"), "*.axaml");
        Assert.NotEmpty(views);

        var problems = new List<string>();
        foreach (var file in views)
        {
            var xaml = Comment().Replace(File.ReadAllText(file), "");
            foreach (Match m in TextAttribute().Matches(xaml))
            {
                var value = m.Groups["value"].Value;
                if (value.Length > 0 && char.IsLetter(value[0]) && !Allowed.Contains(value))
                    problems.Add($"{Path.GetFileName(file)}: {m.Groups["attr"].Value}=\"{value}\"");
            }
            foreach (Match m in ElementText().Matches(xaml))
            {
                var value = m.Groups["value"].Value.Trim();
                if (!Allowed.Contains(value))
                    problems.Add($"{Path.GetFileName(file)}: >{value}<");
            }
        }

        Assert.Empty(problems);
    }

    [Fact]
    public void Literal_text_is_detected()
    {
        // 검사 자체가 동작하는지: 직접 쓴 문구는 걸리고, 바인딩과 허용 목록은 걸리지 않는다
        Assert.Matches(TextAttribute(), "<Button Content=\"Apply\" />");
        Assert.Matches(TextAttribute(), "<Border ToolTip.Tip=\"Move up\" />");
        Assert.Equal("{l:T Common.Apply}", TextAttribute().Match("<Button Content=\"{l:T Common.Apply}\" />").Groups["value"].Value);
        Assert.Matches(ElementText(), "<TextBlock>Hello</TextBlock>");
        Assert.DoesNotMatch(ElementText(), "<TextBlock>\n    </TextBlock>");
        Assert.Contains("MoniMS", Allowed);
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "MoniMS.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("MoniMS.sln not found above " + AppContext.BaseDirectory);
    }
}
