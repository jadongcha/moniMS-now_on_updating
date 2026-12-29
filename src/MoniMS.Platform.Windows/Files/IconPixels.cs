namespace MoniMS.Platform.Windows.Files;

/// <summary>아이콘 비트맵의 BGRA 픽셀을 화면에 그릴 수 있는 모양(미리 곱한 알파)으로 바꾸는 순수 함수.</summary>
internal static class IconPixels
{
    /// <summary>각 색을 알파로 미리 곱한다 (제자리).</summary>
    public static void Premultiply(byte[] bgra)
    {
        for (var i = 0; i + 3 < bgra.Length; i += 4)
        {
            var a = bgra[i + 3];
            if (a == 255)
                continue;
            bgra[i] = (byte)((bgra[i] * a + 127) / 255);
            bgra[i + 1] = (byte)((bgra[i + 1] * a + 127) / 255);
            bgra[i + 2] = (byte)((bgra[i + 2] * a + 127) / 255);
        }
    }

    /// <summary>
    /// 옛 아이콘은 알파 없이 AND 마스크로 모양을 정한다. 알파가 전부 0일 때만 마스크로 알파를 만든다
    /// (마스크가 검정이면 불투명, 흰색이면 투명). 알파가 하나라도 있으면 그대로 둔다.
    /// </summary>
    public static void ApplyMaskIfOpaqueMissing(byte[] bgra, byte[] andMask32)
    {
        if (andMask32.Length != bgra.Length)
            return;
        for (var i = 3; i < bgra.Length; i += 4)
        {
            if (bgra[i] != 0)
                return;
        }
        for (var i = 0; i + 3 < bgra.Length; i += 4)
            bgra[i + 3] = andMask32[i] == 0 ? (byte)255 : (byte)0;
    }
}
