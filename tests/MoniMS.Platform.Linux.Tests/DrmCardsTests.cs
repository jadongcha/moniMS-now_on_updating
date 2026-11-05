using MoniMS.Platform.Linux.SystemInfo;

namespace MoniMS.Platform.Linux.Tests;

public class DrmCardsTests
{
    private const string PciIds = """
        # 주석
        1002  Advanced Micro Devices, Inc. [AMD/ATI]
        	73bf  Navi 21 [Radeon RX 6800/6800 XT / 6900 XT]
        		1002 0e3a  Radeon RX 6900 XT
        	1638  Cezanne
        10de  NVIDIA Corporation
        	2684  AD102 [GeForce RTX 4090]
        8086  Intel Corporation
        	64a0  Lunar Lake [Intel Arc Graphics 130V / 140V]
        15ad  VMware
        	0405  SVGA II Adapter
        """;

    private static FakeRoot AddCard(FakeRoot root, string card, string vendor, string device)
    {
        root.Write($"sys/class/drm/{card}/device/vendor", vendor + "\n");
        root.Write($"sys/class/drm/{card}/device/device", device + "\n");
        return root;
    }

    [Fact]
    public void No_drm_folder_means_no_cards()
    {
        using var root = new FakeRoot();

        Assert.Empty(DrmCards.Read(root.Root));
    }

    [Fact]
    public void Connector_folders_are_not_cards()
    {
        using var root = AddCard(new FakeRoot(), "card0", "0x1002", "0x73bf");
        root.Write("sys/class/drm/card0-DP-1/status", "connected\n");
        root.Write("sys/class/drm/renderD128/device/vendor", "0x1002\n");
        root.Write("sys/class/drm/version", "drm 1.1.0\n");

        var card = Assert.Single(DrmCards.Read(root.Root));

        Assert.Equal(Path.Combine(root.Root, "sys", "class", "drm", "card0", "device"), card.DevicePath);
    }

    [Fact]
    public void Devices_without_a_vendor_are_skipped()
    {
        using var root = new FakeRoot().Write("sys/class/drm/card0/uevent", "DRIVER=simpledrm\n");

        Assert.Empty(DrmCards.Read(root.Root));
    }

    [Theory]
    [InlineData("0x1002", "0x73bf", "AMD Radeon RX 6800/6800 XT / 6900 XT")]
    [InlineData("0x1002", "0x1638", "AMD Cezanne")]
    [InlineData("0x10de", "0x2684", "NVIDIA GeForce RTX 4090")]
    [InlineData("0x8086", "0x64a0", "Intel Arc Graphics 130V / 140V")]
    [InlineData("0x15ad", "0x0405", "VMware SVGA II Adapter")]
    public void Name_comes_from_pci_ids(string vendor, string device, string expected)
    {
        using var root = AddCard(new FakeRoot(), "card0", vendor, device).Write("usr/share/misc/pci.ids", PciIds);

        Assert.Equal(expected, Assert.Single(DrmCards.Read(root.Root)).Name);
    }

    [Fact]
    public void Pci_ids_is_also_found_in_hwdata()
    {
        using var root = AddCard(new FakeRoot(), "card0", "0x10de", "0x2684").Write("usr/share/hwdata/pci.ids", PciIds);

        Assert.Equal("NVIDIA GeForce RTX 4090", Assert.Single(DrmCards.Read(root.Root)).Name);
    }

    [Theory]
    [InlineData("0x1002", "AMD GPU")]
    [InlineData("0x10de", "NVIDIA GPU")]
    [InlineData("0x8086", "Intel GPU")]
    [InlineData("0x1af4", "GPU 1af4:ffff")]
    public void Name_falls_back_without_pci_ids(string vendor, string expected)
    {
        using var root = AddCard(new FakeRoot(), "card0", vendor, "0xffff");

        Assert.Equal(expected, Assert.Single(DrmCards.Read(root.Root)).Name);
    }

    [Fact]
    public void Unknown_device_of_a_known_vendor_gets_the_fallback_name()
    {
        using var root = AddCard(new FakeRoot(), "card0", "0x10de", "0xffff").Write("usr/share/misc/pci.ids", PciIds);

        Assert.Equal("NVIDIA GPU", Assert.Single(DrmCards.Read(root.Root)).Name);
    }

    [Fact]
    public void Runtime_suspended_card_is_reported_as_sleeping()
    {
        using var root = AddCard(new FakeRoot(), "card0", "0x1002", "0x73bf");
        var card = Assert.Single(DrmCards.Read(root.Root));
        Assert.False(card.IsSleeping);

        root.Write("sys/class/drm/card0/device/power/runtime_status", "suspended\n");

        Assert.True(card.IsSleeping);
    }
}
