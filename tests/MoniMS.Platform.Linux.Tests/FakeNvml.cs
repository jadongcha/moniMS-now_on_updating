using MoniMS.Platform.Linux.SystemInfo;

namespace MoniMS.Platform.Linux.Tests;

internal sealed class FakeNvml(params NvmlGpu[] gpus) : INvml
{
    public int Reads { get; private set; }
    public int Closes { get; private set; }

    public IReadOnlyList<NvmlGpu> Read()
    {
        Reads++;
        return gpus;
    }

    public void Close() => Closes++;
}
