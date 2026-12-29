using MoniMS.Core.SystemInfo;
using MoniMS.Platform.Linux.SystemInfo;

namespace MoniMS.Platform.Linux.Tests;

public class LinuxDiskSourceTests
{
    private const string MountsPath = "proc/self/mounts";

    /// <summary>실제 WSL2(Ubuntu 24.04)의 /proc/self/mounts.</summary>
    private const string Wsl2Mounts = """
        none /usr/lib/modules/6.6.87.2-microsoft-standard-WSL2 overlay rw,nosuid,nodev,noatime,lowerdir=/modules,upperdir=/lib/modules/6.6.87.2-microsoft-standard-WSL2/rw/upper,workdir=/lib/modules/6.6.87.2-microsoft-standard-WSL2/rw/work,uuid=on 0 0
        none /mnt/wsl tmpfs rw,relatime 0 0
        drivers /usr/lib/wsl/drivers 9p ro,nosuid,nodev,noatime,aname=drivers;fmask=222;dmask=222,cache=5,access=client,msize=65536,trans=fd,rfd=8,wfd=8 0 0
        /dev/sdd / ext4 rw,relatime,discard,errors=remount-ro,data=ordered 0 0
        none /mnt/wslg tmpfs rw,relatime 0 0
        /dev/sdd /mnt/wslg/distro ext4 ro,relatime,discard,errors=remount-ro,data=ordered 0 0
        none /usr/lib/wsl/lib overlay rw,nosuid,nodev,noatime,lowerdir=/gpu_lib_packaged:/gpu_lib_inbox,upperdir=/gpu_lib/rw/upper,workdir=/gpu_lib/rw/work,uuid=on 0 0
        rootfs /init rootfs ro,size=8055996k,nr_inodes=2013999 0 0
        none /dev devtmpfs rw,nosuid,relatime,size=8055996k,nr_inodes=2013999,mode=755 0 0
        sysfs /sys sysfs rw,nosuid,nodev,noexec,noatime 0 0
        proc /proc proc rw,nosuid,nodev,noexec,noatime 0 0
        devpts /dev/pts devpts rw,nosuid,noexec,noatime,gid=5,mode=620,ptmxmode=000 0 0
        none /run tmpfs rw,nosuid,nodev,mode=755 0 0
        cgroup2 /sys/fs/cgroup cgroup2 rw,nosuid,nodev,noexec,relatime,nsdelegate 0 0
        none /mnt/wslg/versions.txt overlay rw,relatime,lowerdir=/systemvhd,upperdir=/system/rw/upper,workdir=/system/rw/work,uuid=on 0 0
        none /tmp/.X11-unix tmpfs ro,relatime 0 0
        C:\134 /mnt/c 9p rw,noatime,aname=drvfs;path=C:\;uid=1000;gid=1000;symlinkroot=/mnt/,cache=5,access=client,msize=65536,trans=fd,rfd=6,wfd=6 0 0
        D:\134 /mnt/d 9p rw,noatime,aname=drvfs;path=D:\;uid=1000;gid=1000;symlinkroot=/mnt/,cache=5,access=client,msize=65536,trans=fd,rfd=6,wfd=6 0 0
        hugetlbfs /dev/hugepages hugetlbfs rw,nosuid,nodev,relatime,pagesize=2M 0 0
        tmpfs /run/user/1000 tmpfs rw,nosuid,nodev,relatime,size=1612204k,nr_inodes=403051,mode=700,uid=1000,gid=1000 0 0
        """;

    private static (ulong Total, ulong Free)? Capacity(string _) => (100, 40);

    private static string[] Names(FakeRoot root, string mounts)
    {
        root.Write(MountsPath, mounts);
        return new LinuxDiskSource(root.Root, Capacity).Read().Select(d => d.Name).ToArray();
    }

    [Fact]
    public void Wsl2_shows_only_the_root_disk()
    {
        using var root = new FakeRoot();

        Assert.Equal(["/"], Names(root, Wsl2Mounts));
    }

    [Fact]
    public void Disk_has_the_mount_point_as_name_and_no_label()
    {
        using var root = new FakeRoot().Write(MountsPath, "/dev/sda1 / ext4 rw 0 0\n");

        var disk = Assert.Single(new LinuxDiskSource(root.Root, Capacity).Read());

        Assert.Equal(new DiskUsage("/", "", 100, 40), disk);
    }

    [Theory]
    [InlineData("tmpfs /run tmpfs rw 0 0")]
    [InlineData("/dev/loop3 /snap/core/1 squashfs ro 0 0")]
    [InlineData("overlay /var/lib/docker/overlay2/x/merged overlay rw 0 0")]
    [InlineData("server:/share /mnt/nas nfs4 rw 0 0")]
    [InlineData("portal /run/user/1000/doc fuse.portal rw 0 0")]
    public void Virtual_and_network_filesystems_are_hidden(string mount)
    {
        using var root = new FakeRoot();

        Assert.Empty(Names(root, mount + "\n"));
    }

    [Theory]
    [InlineData("/dev/sda1 /boot ext4 rw 0 0")]
    [InlineData("/dev/sda2 /boot/efi vfat rw 0 0")]
    [InlineData("/dev/sda3 /efi vfat rw 0 0")]
    [InlineData("/dev/loop0 /mnt/image ext4 rw 0 0")]
    public void Boot_partitions_and_loop_devices_are_hidden(string mount)
    {
        using var root = new FakeRoot();

        Assert.Empty(Names(root, mount + "\n"));
    }

    [Theory]
    [InlineData("ext4")]
    [InlineData("btrfs")]
    [InlineData("xfs")]
    [InlineData("zfs")]
    [InlineData("f2fs")]
    [InlineData("ntfs3")]
    [InlineData("fuseblk")]
    [InlineData("exfat")]
    public void Real_local_filesystems_are_shown(string type)
    {
        using var root = new FakeRoot();

        Assert.Equal(["/data"], Names(root, $"/dev/sdb1 /data {type} rw 0 0\n"));
    }

    [Fact]
    public void Same_device_keeps_only_the_shortest_mount_point()
    {
        using var root = new FakeRoot();

        Assert.Equal(["/"], Names(root, "/dev/sda2 /home btrfs rw 0 0\n/dev/sda2 / btrfs rw 0 0\n/dev/sda2 /var/log btrfs rw 0 0\n"));
    }

    [Fact]
    public void Escaped_characters_in_mount_points_are_decoded()
    {
        using var root = new FakeRoot();

        Assert.Equal(["/mnt/my disk\\1"], Names(root, "/dev/sdb1 /mnt/my\\040disk\\1341 ext4 rw 0 0\n"));
    }

    [Fact]
    public void Disks_are_sorted_by_mount_point()
    {
        using var root = new FakeRoot();

        Assert.Equal(["/", "/data", "/home"], Names(root, "/dev/sdc /home ext4 rw 0 0\n/dev/sda / ext4 rw 0 0\n/dev/sdb /data ext4 rw 0 0\n"));
    }

    [Fact]
    public void Disks_without_readable_capacity_are_skipped()
    {
        using var root = new FakeRoot().Write(MountsPath, "/dev/sda / ext4 rw 0 0\n/dev/sdb /locked ext4 rw 0 0\n/dev/sdc /empty ext4 rw 0 0\n");
        (ulong, ulong)? Capacity(string path) => path switch
        {
            "/locked" => null,
            "/empty" => (0, 0),
            _ => (100, 40),
        };

        var disk = Assert.Single(new LinuxDiskSource(root.Root, Capacity).Read());

        Assert.Equal("/", disk.Name);
    }

    [Fact]
    public void Missing_mounts_file_gives_no_disks()
    {
        using var root = new FakeRoot();

        Assert.Empty(new LinuxDiskSource(root.Root, Capacity).Read());
    }

    [Fact]
    public void Malformed_lines_are_ignored()
    {
        using var root = new FakeRoot();

        Assert.Equal(["/"], Names(root, "garbage\n\n/dev/sda / ext4 rw 0 0\n"));
    }
}
