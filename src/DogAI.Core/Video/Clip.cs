using DogAI.Core.Images;

namespace DogAI.Core.Video;

/// <summary>
/// What a kept clip can belong to. The kind is plain text in the database, as for kept pictures. Clips kept in the
/// Video section belong to <see cref="Video"/>; for the other three kinds the database itself removes the clips when
/// their owner is deleted (triggers in the Clips migration), so nothing that is deleted can leave a clip behind.
/// </summary>
public static class ClipOwners
{
    /// <summary>Clips kept in the Video section, with owner id <see cref="VideoOwner"/>. Every Keep adds a row; only Remove takes one away.</summary>
    public const string Video = "video";

    /// <summary>The owner id of every clip kept in the Video section.</summary>
    public const long VideoOwner = 0;

    public const string Message = PictureOwners.Message;
    public const string Character = PictureOwners.Character;
    public const string Persona = PictureOwners.Persona;

    public const int MaxKindLength = PictureOwners.MaxKindLength;
}

/// <summary>
/// A kept clip: the video itself (WebM), a small still of it for lists, the picture it started from when it had one,
/// and everything needed to make it again. Lives in the database's Clips table, so the lock, backups, restore and a
/// portable move cover it like any other row. A clip that was made and not kept never becomes one of these: it exists
/// only in memory.
/// </summary>
/// <remarks>
/// Files are named by their path inside their own folder, never by a full path. The three large values are the last
/// columns of the table, the video last of all (the Clips migration says why; ClipsFaster shows how a column is added).
/// </remarks>
public sealed class Clip
{
    public long Id { get; set; }

    /// <summary>One of <see cref="ClipOwners"/>.</summary>
    public string OwnerKind { get; set; } = "";

    public long OwnerId { get; set; }

    // ---- Everything needed to make it again ----

    public string Prompt { get; set; } = "";
    public string NegativePrompt { get; set; } = "";
    public int Width { get; set; }
    public int Height { get; set; }
    public int Frames { get; set; }
    public int Fps { get; set; }
    public long Seed { get; set; }
    public int Steps { get; set; }
    public string Sampler { get; set; } = "";
    public double Guidance { get; set; }
    public double FlowShift { get; set; }
    public VideoDecoder Decoder { get; set; }
    public int Compression { get; set; }

    /// <summary>
    /// Made with the choice "Faster" (<see cref="VideoRequest.Faster"/>; M21). It changes the clip's frames, so it is
    /// kept with the clip. False on every clip kept before M21.
    /// </summary>
    public bool Faster { get; set; }

    /// <summary>
    /// How many clips <see cref="Video"/> holds (M22): 1 for a clip as it was made, 2 or 3 for a clip joined with the
    /// clips it continues (<see cref="WebmJoin"/>). 1 on every clip kept before M22. Everything else in the row is
    /// the <b>last</b> part's: its sentence, seed, settings and first frame, and <see cref="Frames"/> is one part's
    /// frames. The earlier parts' sentences, seeds and first frames are not kept (the owner's decision, 2026-11-18).
    /// </summary>
    public int Parts { get; set; } = 1;

    /// <summary>
    /// True for a video DOG.ai made in pieces as one clip asked for (M41): <see cref="Parts"/> equal pieces, each
    /// continued from the last frame of the one before. The row's sentence, seed, settings and first frame are then the
    /// <b>first</b> piece's, so the whole video can be made again (<see cref="VideoLike"/>). False on every clip kept
    /// before M41 and on clips joined by hand, whose row is their last part's.
    /// </summary>
    public bool InPieces { get; set; }

    /// <summary>
    /// Which model made it (M37), saved by name. <see cref="VideoModelKind.Wan22Ti2v5B"/> on every clip kept before.
    /// </summary>
    public VideoModelKind Kind { get; set; }

    /// <summary>A two-expert kind's high-noise expert, as its path inside its folder; null for the 5B, whose <see cref="Vae"/> is set instead (a two-expert kind's is empty).</summary>
    public string? HighNoise { get; set; }

    /// <summary>A two-expert kind's steps on its high-noise expert (<see cref="VideoRequest.HighNoiseSteps"/>); 0 for the 5B.</summary>
    public int HighNoiseSteps { get; set; }

    /// <summary>
    /// The LoRA files it was made with, as <see cref="VideoLoras.ToJson"/> writes them (each by its path inside the
    /// video LoRA folder, with its strength and its expert); null for none, as on every clip kept before M37.
    /// </summary>
    public string? Loras { get; set; }

    /// <summary>
    /// The clip was asked for with sound (<see cref="VideoRequest.Sound"/>; M40): the request's side of it. A clip joined
    /// by hand from one with and one without has a <see cref="Sound"/> whatever its last part was asked for with. False on
    /// every clip kept before M40.
    /// </summary>
    public bool WithSound { get; set; }

    /// <summary>The model's files, each as its path inside its own folder (<see cref="VideoFiles"/>).</summary>
    public string Model { get; set; } = "";
    public string Vae { get; set; } = "";
    public string TextEncoder { get; set; } = "";
    public string FastDecoder { get; set; } = "";

    /// <summary>How many bytes <see cref="Video"/> has, known without reading it.</summary>
    public int VideoBytes { get; set; }

    /// <summary>How many bytes <see cref="StartFrame"/> has; 0 for a clip made from the sentence alone.</summary>
    public int StartFrameBytes { get; set; }

    /// <summary>How many bytes <see cref="Sound"/> has; 0 for a silent clip.</summary>
    public int SoundBytes { get; set; }

    /// <summary>How many bytes <see cref="LeadClip"/> has; 0 for a clip that didn't go on from another's last second.</summary>
    public int LeadBytes { get; set; }

    public DateTime CreatedAt { get; set; }

    /// <summary>
    /// A small WebP of the first frame for lists (the rules of <see cref="PicturePreview"/>), made in the page; null
    /// when none could be made. Never a file.
    /// </summary>
    public byte[]? Still { get; set; }

    /// <summary>
    /// The model's sound data for the clip's last second (M40, 12,800 bytes; <see cref="SoundData"/>): what Continue the
    /// clip needs to carry the sound on. Null for a clip whose end has no sound, and on clips that came from a list.
    /// </summary>
    public byte[]? SoundEnd { get; set; }

    /// <summary>The sound data the clip went on from (<see cref="VideoLead.Sound"/>), with <see cref="LeadClip"/>; null without, and on clips from a list.</summary>
    public byte[]? LeadSound { get; set; }

    /// <summary>The second of frames the clip went on from (<see cref="VideoLead.Webm"/>), needed to make it again; null without, and on clips from a list.</summary>
    public byte[]? LeadClip { get; set; }

    /// <summary>The picture the clip started from, as it was sent; null without one, and on clips that came from a list.</summary>
    public byte[]? StartFrame { get; set; }

    /// <summary>
    /// The clip's sound as the engine's WAV (<see cref="ClipSound"/>; M40), kept beside the video, which stays silent: the
    /// two are put together only for the player and a saved file. Null for a silent clip, and on clips from a list.
    /// </summary>
    public byte[]? Sound { get; set; }

    /// <summary>The clip as WebM, always without sound. Null on clips that came from a list, which leaves it out; ask the store for it.</summary>
    public byte[]? Video { get; set; }

    public bool HasStartFrame => StartFrameBytes > 0;

    public bool HasSound => SoundBytes > 0;

    /// <summary>True for a clip that went on from another's last second (M40).</summary>
    public bool HasLead => LeadBytes > 0;

    /// <summary>True for a clip joined by hand from two or three (not for a video DOG.ai made in pieces).</summary>
    public bool Joined => Parts > 1 && !InPieces;

    /// <summary>How many frames the video holds: <see cref="Frames"/> for a single clip, 241 or 361 for a joined one.</summary>
    public int TotalFrames => VideoClips.FramesOf(Frames, Parts);

    /// <summary>How long the video plays, in seconds (all of its parts).</summary>
    public double Seconds => VideoClips.SecondsOf(Frames, Fps, Parts);

    /// <summary>Its length as the Length slider names it (M41): from its first frame to its last (81 frames at 16 a second are 5 seconds).</summary>
    public double Played => VideoClips.LastFrameSeconds(Frames, Fps, Parts);

    public VideoFiles Files => new(Model, Vae, TextEncoder, FastDecoder, HighNoise, Kind);

    /// <summary>The LoRAs it was made with, read back; none when it had none.</summary>
    public IReadOnlyList<VideoLora> LoraList => VideoLoras.Read(Loras) ?? [];

    /// <summary>
    /// A finished clip, ready to keep. <paramref name="files"/> names the model it was made with. For a joined clip
    /// <paramref name="request"/> is its last part's and <paramref name="parts"/> says how many clips the video holds.
    /// With <paramref name="inPieces"/> (M41) the video is one DOG.ai made in that many pieces, and
    /// <paramref name="request"/> and the result's seed are the first one's.
    /// </summary>
    public static Clip Of(string ownerKind, long ownerId, VideoFiles files, VideoRequest request, VideoResult result, byte[]? still = null, int parts = 1, bool inPieces = false)
    {
        var named = files.Normalised();
        var sound = result.Sound?.FromFirstFrame().Wav;
        return new Clip
        {
            OwnerKind = ownerKind,
            OwnerId = ownerId,
            Prompt = request.Prompt,
            NegativePrompt = request.NegativePrompt,
            Width = request.Width,
            Height = request.Height,
            Frames = request.Frames,
            Fps = request.Fps,
            Seed = result.Seed,
            Steps = request.Steps,
            Sampler = request.Sampler,
            Guidance = request.Guidance,
            FlowShift = request.FlowShift,
            Decoder = request.Decoder,
            Compression = request.Compression,
            Faster = request.Faster,
            Parts = parts,
            InPieces = inPieces,
            Kind = request.Kind,
            HighNoise = named.HighNoise,
            HighNoiseSteps = request.HighNoiseSteps,
            Loras = VideoLoras.ToJson(request.Loras),
            WithSound = request.Sound,
            Model = named.Model,
            Vae = named.Vae,
            TextEncoder = named.TextEncoder,
            FastDecoder = named.FastDecoder,
            VideoBytes = result.Webm.Length,
            StartFrameBytes = request.StartFrame?.Length ?? 0,
            SoundBytes = sound?.Length ?? 0,
            LeadBytes = request.Lead?.Webm.Length ?? 0,
            Still = still,
            SoundEnd = result.SoundEnd,
            LeadSound = request.Lead?.Sound,
            LeadClip = request.Lead?.Webm,
            StartFrame = request.StartFrame,
            Sound = sound,
            Video = result.Webm,
        };
    }

    /// <summary>
    /// The request that makes this clip again: same seed, settings and first frame. Needs <see cref="StartFrame"/>
    /// read when the clip had one (<see cref="LeadClip"/> and <see cref="LeadSound"/> the same). For a joined clip it makes the <b>last part</b> again, never the whole video; for one
    /// made in pieces it is the <b>first</b> piece's, from which the session makes the rest.
    /// </summary>
    public VideoRequest ToRequest() =>
        new(Prompt, Width, Height, Seed, Decoder, StartFrame, NegativePrompt, Frames, Fps, Steps, Sampler, Guidance, FlowShift, Compression)
        {
            Faster = Faster,
            Kind = Kind,
            HighNoiseSteps = HighNoiseSteps,
            Loras = VideoLoras.Read(Loras),
            // A checkpoint kind's clip names its checkpoint in Model (M38 step 3).
            Checkpoint = VideoKinds.Of(Kind) is { FromCheckpoint: true } && Model.Length > 0 ? Model : null,
            Sound = WithSound,
            Lead = LeadClip is { } lead && LeadSound is { } heard ? new VideoLead(lead, heard) : null,
        };

    /// <summary>The model to make it again with. <paramref name="videoRoot"/> is the video models folder as it is now.</summary>
    public VideoModel ModelIn(string videoRoot) => VideoFolders.ModelFor(videoRoot, Files);

    /// <summary>What stops this clip from being kept, in plain words, or nothing.</summary>
    public IReadOnlyList<string> Problems()
    {
        var problems = new List<string>();
        if (string.IsNullOrWhiteSpace(OwnerKind) || OwnerKind.Length > ClipOwners.MaxKindLength)
            problems.Add("The video doesn’t say what it belongs to.");
        if (VideoClips.Problem(Video, Width, Height, Frames, Parts) is { } video) problems.Add(video);
        if (InPieces && Parts < 2) problems.Add("A video made in pieces has at least two.");
        // The same rules as a kept picture's preview: a small WebP of the clip's shape with nothing in it but the picture.
        if (Still is not null && PicturePreview.Problem(Still, Width, Height) is not null)
            problems.Add("The still isn’t a small WebP of the video’s first frame.");
        // A full path would tie the clip to one PC and one folder, and would say where the owner keeps things.
        problems.AddRange(Files.Problems());
        // The LoRAs must be readable: else it could not be made again as it was.
        VideoLoras.Read(Loras, out var damaged);
        if (damaged) problems.Add("The video’s LoRAs can’t be read.");
        // The sound (M40): a plain WAV as long as the video, and the two halves of what it went on from.
        if (Sound is not null && new ClipSound(Sound).Problem(TotalFrames, Fps) is { } unsound) problems.Add(unsound);
        if (WithSound && Sound is null) problems.Add("The video’s sound is missing.");
        if (SoundEnd is not null && (Sound is null ? "The video’s sound is missing." : SoundData.LeadProblem(SoundEnd)) is { } end) problems.Add(end);
        if ((LeadClip is null) != (LeadSound is null)) problems.Add("The last second of the clip before can’t be read.");
        if (Seed < 0) problems.Add("The video’s seed isn’t known.");
        // The first frame is checked with the request it is part of.
        problems.AddRange(ToRequest().Problems());
        return problems;
    }
}

/// <summary>One page of kept clips, newest first, each with its still and without its video or first frame.</summary>
/// <param name="Total">How many clips the owner has in all, whatever the page.</param>
/// <param name="Skip">How many were passed over to reach this page.</param>
public sealed record ClipPage(IReadOnlyList<Clip> Clips, int Total, int Skip)
{
    public const int PageSize = 24;
    public const int MaxTake = 100;

    /// <summary>True when there are older clips after this page.</summary>
    public bool HasMore => Skip + Clips.Count < Total;

    /// <summary>The skip that gives the page after this one.</summary>
    public int Next => Skip + Clips.Count;
}

/// <summary>
/// Kept clips. The real one is <c>SqliteClipStore</c> (DogAI.Data). Nothing here makes a clip: one is made through
/// <see cref="IVideoEngine"/>, lives in memory, and reaches the disk only through <see cref="AddAsync"/>.
/// </summary>
public interface IClipStore
{
    /// <summary>
    /// Keeps a clip and returns it with its id and time. Throws <see cref="InvalidOperationException"/> with
    /// <see cref="Clip.Problems"/> when it cannot be kept (not a plain WebM, a full path where a file name belongs).
    /// </summary>
    Task<Clip> AddAsync(Clip clip, CancellationToken ct = default);

    /// <summary>The clip with its video, still and first frame, or null when it is gone.</summary>
    Task<Clip?> GetAsync(long id, CancellationToken ct = default);

    /// <summary>The clip's facts and still, without its video or first frame, or null when it is gone.</summary>
    Task<Clip?> FactsAsync(long id, CancellationToken ct = default);

    /// <summary>Only the video (WebM), or null when the clip is gone.</summary>
    Task<byte[]?> VideoAsync(long id, CancellationToken ct = default);

    /// <summary>Only the picture the clip started from, or null when it had none or is gone.</summary>
    Task<byte[]?> StartFrameAsync(long id, CancellationToken ct = default);

    /// <summary>One page of an owner's clips, newest first, each with its still and without its video or first frame.</summary>
    Task<ClipPage> PageAsync(string ownerKind, long ownerId, int skip = 0, int take = ClipPage.PageSize, CancellationToken ct = default);

    /// <summary>
    /// Gives a kept clip its still, or a new one. False when the clip is gone. Throws
    /// <see cref="InvalidOperationException"/> when the bytes cannot be one.
    /// </summary>
    Task<bool> SetStillAsync(long id, byte[] still, CancellationToken ct = default);

    /// <summary>Removes one clip. Removing one that is already gone does nothing.</summary>
    Task DeleteAsync(long id, CancellationToken ct = default);

    /// <summary>Removes all of an owner's clips and says how many there were.</summary>
    Task<int> DeleteForAsync(string ownerKind, long ownerId, CancellationToken ct = default);
}
