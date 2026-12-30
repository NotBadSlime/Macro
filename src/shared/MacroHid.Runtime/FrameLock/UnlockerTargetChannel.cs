namespace MacroHid.Runtime;

internal interface IKy3FpsChannel : IDisposable
{
    int Read();
    void Write(int fps);
    void Restore(int fps) => Write(fps);
}

// Retained for legacy diagnostic tests. Playback uses ConfigFpsChannel.
internal sealed class Ky3TargetChannel(IGameFpsMemory memory, nint address) : IKy3FpsChannel
{
    public int Read() => BitConverter.ToInt32(memory.Read(address, 4));
    public void Write(int fps)
    {
        int target = fps == 0 ? 999 : fps;
        if (target is < 1 or > 1000) throw new InvalidOperationException("KY3 目标帧率必须为 1 到 1000，或 0（999 FPS）。");
        if (!memory.IsAlive || !memory.IsWritable(address, 4)) throw new InvalidOperationException("KY3 目标帧率内存已不可访问。");
        if (Read() == target) return;
        memory.Write(address, BitConverter.GetBytes(target));
        if (Read() != target) throw new InvalidOperationException("KY3 目标值写入后未保持，请检查是否有其他控制器。");
        GameFpsDiagnostics.Log($"UNLOCKER KY3 target={target}");
    }
    public void Restore(int fps) { if (memory.IsAlive) Write(fps); }
    public void Dispose() => memory.Dispose();
}
