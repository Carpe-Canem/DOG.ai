using DogAI.Core.Images;

namespace DogAI.Engine.Images;

/// <summary>
/// Measures the main graphics card for the card coordinator: total and free memory from nvidia-smi, and what the chat
/// engine, the picture engine and the voice servers each hold from Windows' per-program counters. With it, the PC's
/// own free memory: a video made on part of the card keeps its model there (<see cref="DogAI.Core.Video.VideoMemory.PlannedRamNeed"/>).
/// </summary>
/// <param name="voices">
/// The voice servers' process ids (null when one does not run), asked at each reading. Given as a function because
/// the voice servers themselves are built with this meter (they measure the card before they start).
/// </param>
public sealed class CardMeter(HardwareProbe probe, EngineManager chat, ImageServer pictures, Func<IEnumerable<int?>>? voices = null) : ICardMeter
{
    public async Task<CardMemory?> ReadAsync(CancellationToken ct = default)
    {
        var gpu = await probe.MainGpuAsync(ct).ConfigureAwait(false);
        if (gpu is null || gpu.TotalBytes <= 0) return null;
        var chatBytes = chat.ProcessId is int c ? await probe.VramOfProcessAsync(c, ct).ConfigureAwait(false) : 0;
        var pictureBytes = pictures.ProcessId is int p ? await probe.VramOfProcessAsync(p, ct).ConfigureAwait(false) : 0;
        long voiceBytes = 0, voiceRam = 0;
        foreach (var id in voices?.Invoke() ?? [])
        {
            if (id is not int v) continue;
            voiceBytes += await probe.VramOfProcessAsync(v, ct).ConfigureAwait(false);
            voiceRam += HardwareProbe.RamOfProcess(v);
        }
        var pictureRam = pictures.ProcessId is int q ? HardwareProbe.RamOfProcess(q) : 0;
        return new CardMemory(gpu.TotalBytes, gpu.FreeBytes, pictureBytes, chatBytes, HardwareProbe.FreeRam(), voiceBytes, voiceRam, pictureRam, HardwareProbe.FreeCommit());
    }
}
