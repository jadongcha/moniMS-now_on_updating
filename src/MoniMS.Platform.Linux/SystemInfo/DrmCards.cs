namespace MoniMS.Platform.Linux.SystemInfo;

internal sealed record DrmCard(string DevicePath, string VendorId, string Name)
{
    /// <summary>
    /// 전원을 줄이고 자는 중인지. 자는 GPU의 값을 읽으면 깨어날 수 있어서(노트북 배터리 소모) 읽기 전에 확인한다.
    /// 틱마다 바뀔 수 있으므로 저장하지 않고 매번 읽는다.
    /// </summary>
    public bool IsSleeping => SysFs.IsSleeping(DevicePath);
}

/// <summary>/sys/class/drm의 GPU 목록과 이름.</summary>
internal static class DrmCards
{
    public const string AmdVendor = "1002";
    public const string NvidiaVendor = "10de";
    public const string IntelVendor = "8086";

    public static IReadOnlyList<DrmCard> Read(string root)
    {
        var cards = new List<(string DevicePath, string Vendor, string? Device)>();
        foreach (var directory in SysFs.Directories(Path.Combine(root, "sys", "class", "drm")))
        {
            if (!IsCardName(Path.GetFileName(directory)))
                continue;
            var devicePath = Path.Combine(directory, "device");
            if (ReadPciId(Path.Combine(devicePath, "vendor")) is { } vendor) // simpledrm처럼 PCI 장치가 아니면 vendor가 없다
                cards.Add((devicePath, vendor, ReadPciId(Path.Combine(devicePath, "device"))));
        }
        if (cards.Count == 0)
            return [];

        var pciIds = ReadPciIds(root);
        return cards.Select(c => new DrmCard(c.DevicePath, c.Vendor, BuildName(pciIds, c.Vendor, c.Device))).ToList();
    }

    /// <summary>"card0"만 GPU이고, "card0-DP-1"은 연결 단자, "renderD128"은 같은 GPU의 다른 입구다.</summary>
    private static bool IsCardName(string name) =>
        name.Length > 4 && name.StartsWith("card", StringComparison.Ordinal) && name.AsSpan(4).IndexOfAnyExceptInRange('0', '9') < 0;

    /// <summary>"0x1002\n" → "1002"</summary>
    private static string? ReadPciId(string path)
    {
        var text = SysFs.ReadTrimmed(path);
        return text is null ? null : (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? text[2..] : text).ToLowerInvariant();
    }

    private static string? ReadPciIds(string root) =>
        SysFs.ReadText(Path.Combine(root, "usr", "share", "misc", "pci.ids"))
        ?? SysFs.ReadText(Path.Combine(root, "usr", "share", "hwdata", "pci.ids"));

    private static string BuildName(string? pciIds, string vendor, string? device)
    {
        var (vendorText, deviceText) = pciIds is null || device is null ? (null, null) : Lookup(pciIds, vendor, device);
        var shortVendor = ShortVendor(vendor) ?? vendorText;
        if (deviceText is null)
            return ShortVendor(vendor) is { } known ? $"{known} GPU" : $"GPU {vendor}:{device}";

        // "AD102 [GeForce RTX 4090]"처럼 괄호 안이 제품명이다
        var open = deviceText.IndexOf('[', StringComparison.Ordinal);
        var close = deviceText.LastIndexOf(']');
        var product = open >= 0 && close > open ? deviceText[(open + 1)..close] : deviceText;
        return shortVendor is null || product.StartsWith(shortVendor, StringComparison.OrdinalIgnoreCase) ? product : $"{shortVendor} {product}";
    }

    private static string? ShortVendor(string vendor) => vendor switch
    {
        AmdVendor => "AMD",
        NvidiaVendor => "NVIDIA",
        IntelVendor => "Intel",
        _ => null,
    };

    /// <summary>
    /// pci.ids 형식: 줄 맨 앞이 제조사("1002  이름"), 탭 하나가 장치("\t73bf  이름"), 탭 둘은 하위 제품이라 건너뛴다.
    /// </summary>
    private static (string? Vendor, string? Device) Lookup(string pciIds, string vendor, string device)
    {
        string? vendorText = null;
        foreach (var line in pciIds.Split('\n'))
        {
            if (line.Length < 7 || line[0] == '#' || line.StartsWith("\t\t", StringComparison.Ordinal))
                continue;
            if (line[0] != '\t')
            {
                if (vendorText is not null)
                    return (vendorText, null); // 찾던 제조사의 장치 목록이 끝났다
                if (line.StartsWith(vendor + "  ", StringComparison.OrdinalIgnoreCase))
                    vendorText = line[(vendor.Length + 2)..].Trim();
            }
            else if (vendorText is not null && line.AsSpan(1).StartsWith(device + "  ", StringComparison.OrdinalIgnoreCase))
            {
                return (vendorText, line[(device.Length + 3)..].Trim());
            }
        }
        return (vendorText, null);
    }
}
