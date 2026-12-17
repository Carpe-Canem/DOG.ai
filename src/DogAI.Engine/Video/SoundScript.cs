using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using DogAI.Core.Video;

namespace DogAI.Engine.Video;

/// <summary>
/// The script an LTX-2.3 clip with sound is asked for with (M40). The engine's plain request writes sound only through
/// FFmpeg, which DOG.ai doesn't use; its script route gives back the silent WebM of today and the sound as a WAV from
/// one run. The text is the engine's own for DOG.ai's request (what a job repeats as <c>generation_info</c>), with only
/// its ending changed, and the picture comes out byte for byte the silent clip's (the M40 trial).
/// <para>
/// <b>Nothing typed is ever in the text.</b> The sentence, and every picture and sound, go beside it as inputs, so a
/// typed quotation mark cannot become script. The files' paths cannot: the engine takes a model's or a LoRA's path only
/// as a literal in the text ("resource arguments must be literals or literal bindings in main"), as its own scripts
/// write them. They are escaped here (<see cref="Literal"/>); a Windows path can hold no quotation mark and no line
/// break, and one with a control character is refused. Besides them only DOG.ai's own numbers are written in. Tests pin
/// every form of the text whole.
/// </para>
/// <para>
/// <c>video::encode</c> always says <c>metadata = ""</c>: left to itself the engine writes the whole script into a tag
/// of the clip, whatever <c>--disable-image-metadata</c> says.
/// </para>
/// </summary>
public static class SoundScript
{
    /// <summary>The names the script gives back its three files under.</summary>
    public const string ClipName = "clip", SoundName = "sound", DataName = "sounddata";

    /// <summary>The script's text for a request: its form (words, a first frame, going on from a clip; LoRAs) and its numbers.</summary>
    public static string Source(VideoModel model, VideoRequest request, long seed)
    {
        var loras = VideoLoras.Entries(request.Loras, request.Kind).ToList();
        var text = new StringBuilder();
        void Line(string line = "") => text.Append(line).Append('\n');
        void Lines(string block) => text.Append(block.ReplaceLineEndings("\n")).Append('\n');
        static string N(long value) => value.ToString(CultureInfo.InvariantCulture);

        Line("# version: 0.0.0");
        Line();
        Line("var {");
        Line($"    audio_vae_path = {Literal(model.SoundPath ?? throw new InvalidOperationException("The model has no sound file."))}");
        Line($"    fps = {N(request.Fps)}");
        Line($"    frames = {N(request.EngineFrames)}");
        Line($"    height = {N(request.Height)}");
        for (var i = 0; i < loras.Count; i++)
        {
            Line($"    lora_path_{N(i)} = {Literal(Path.Combine(model.LoraFolder ?? "", loras[i].Path.Replace('/', Path.DirectorySeparatorChar)))}");
            Line($"    lora_weight_{N(i)} = {Strength(loras[i].Multiplier)}");
        }
        Line($"    model_path = {Literal(model.DiffusionPath)}");
        Line($"    quality = {N(request.Compression)}");
        Line($"    seed = {N(seed)}");
        Line($"    steps = {N(request.Steps)}");
        Line($"    text_path = {Literal(model.TextEncoderPath)}");
        Line($"    width = {N(request.Width)}");
        Line("}");
        Line();
        Lines(Functions);
        Line();

        var names = new List<string> { "prompt" };
        if (request.Lead is not null) names.AddRange(["lead_clip", "lead_sound"]);
        else if (request.StartFrame is not null) names.Add("first_frame_bytes");
        Line($"fn main({string.Join(", ", names)}) {{");
        Lines(Models);
        for (var i = 0; i < loras.Count; i++)
        {
            Line($"    lora_{N(i)} = load_lora(lora_path_{N(i)})");
            Line($"    model_{N(i)} = apply_lora({(i == 0 ? "base_model" : $"model_{N(i - 1)}")}, lora_{N(i)}, weight = lora_weight_{N(i)}, mode = \"forward\")");
        }
        Line($"    model = {(loras.Count == 0 ? "base_model" : $"model_{N(loras.Count - 1)}")}");
        Lines(Latents);
        if (request.Lead is not null) Lines(FromLead);
        else if (request.StartFrame is not null) Lines(FromFrame);
        else Lines(FromWords);
        Lines(Drawing);
        Line(request.Lead is null && request.StartFrame is null ? Sample + ")" : Sample + ", base = base, denoise_mask = packed_mask, mask_input = true)");
        Lines(Ending);
        return text.ToString();
    }

    /// <summary>What goes beside the text: the sentence as a string, pictures and sounds as bytes.</summary>
    public static JsonObject Inputs(VideoRequest request)
    {
        static JsonObject Bytes(byte[] value) => new() { ["type"] = "bytes", ["value"] = Convert.ToBase64String(value) };
        var inputs = new JsonObject { ["prompt"] = new JsonObject { ["type"] = "string", ["value"] = request.Prompt } };
        if (request.Lead is { } lead)
        {
            inputs["lead_clip"] = Bytes(lead.Webm);
            inputs["lead_sound"] = Bytes(SoundData.ToWav(lead.Sound));
        }
        else if (request.StartFrame is { } frame) inputs["first_frame_bytes"] = Bytes(frame);
        return inputs;
    }

    /// <summary>The whole request body for <c>POST dgl/jobs</c>.</summary>
    public static JsonObject Body(VideoModel model, VideoRequest request, long seed) => new()
    {
        ["source"] = Source(model, request, seed),
        ["inputs"] = Inputs(request),
    };

    /// <summary>A path as a string of the script (JSON's escapes). One that could end the string early, or the line, is refused.</summary>
    internal static string Literal(string path)
    {
        if (path.Any(char.IsControl) || path.Contains('"')) throw new VideoEngineException("The name of a model’s or a LoRA’s file holds a character DOG.ai can’t pass on to the video engine. Rename the file, then try again.");
        return "\"" + path.Replace("\\", "\\\\") + "\"";
    }

    /// <summary>A strength as the engine's own script writes it: the single-precision number, with a point.</summary>
    private static string Strength(double strength)
    {
        var said = ((double)(float)strength).ToString("R", CultureInfo.InvariantCulture);
        return said.Contains('.') || said.Contains('E') ? said : said + ".0";
    }

    private const string Functions = """
        fn fit_canvas(input, width, height, mode) {
            shape = tensor::shape(input)
            crop_width = math::min(shape[1], math::floor(shape[2] * width / height))
            crop_height = math::min(shape[2], math::floor(shape[1] * height / width))
            start = [math::floor((shape[1] - crop_width) / 2), math::floor((shape[2] - crop_height) / 2)]
            cropped = tensor::crop(input, axes = [1, 2], start = start, size = [crop_width, crop_height])
            return tensor::interpolate(cropped, size = [width, height], axes = [1, 2], mode = mode)
        }

        fn pack_av(video, audio) {
            shape = tensor::shape(video)
            count = tensor::numel(audio)
            tail_channels = math::ceil_div(count, shape[0] * shape[1] * shape[2])
            tail_shape = [shape[0], shape[1], shape[2], tail_channels, 1]
            padded = tensor::pad(tensor::reshape(audio, [count]), [0, math::product(tail_shape) - count])
            return tensor::concat([video, tensor::reshape(padded, tail_shape)], axis = 3)
        }

        fn unpack_audio(packed, channels, audio_shape) {
            tail = packed[:, :, :, channels:]
            flat = tensor::reshape(tail, [tensor::numel(tail)])
            return tensor::reshape(flat[:math::product(audio_shape)], audio_shape)
        }
        """;

    private const string Models = """
            base_model = load_dit(model_path, family = "ltxav")
            text = load_text_encoder(text_path, family = "ltxav", projection_path = model_path)
            vae = load_vae(model_path, family = "ltxav")
            audio_vae = load_audio_vae(audio_vae_path, family = "ltxav")
        """;

    private const string Latents = """
            rng = make_rng("cuda", seed = seed)
            video_base = tensor::zeros(latent_shape(vae, width = width, height = height, frames = frames))
            video_shape = tensor::shape(video_base)
            audio_shape = audio_latent_shape(audio_vae, frames = frames, fps = fps)
        """;

    private const string FromWords = """
            base = pack_av(video_base, tensor::zeros(audio_shape))
        """;

    private const string FromFrame = """
            first_frame = image::to_f32(fit_canvas(image::decode(first_frame_bytes), width, height, mode = "nearest"), channels = 3)
            first_latent = vae_to_dit_latents(vae, vae_encode(vae, tensor::unsqueeze(first_frame, axis = 2), rng = rng))
            video_given = tensor::replace_slice(video_base, first_latent, axis = 2, start = 0)
            video_mask = tensor::index_fill(tensor::full([video_shape[0], video_shape[1], video_shape[2], 1, 1], 1), axis = 2, indices = [0], value = 0.25)
            base = pack_av(video_given, tensor::zeros(audio_shape))
            packed_shape = tensor::shape(base)
            full_video_mask = tensor::broadcast_to(video_mask, video_shape)
            packed_mask = tensor::concat([full_video_mask, tensor::full([packed_shape[0], packed_shape[1], packed_shape[2], packed_shape[3] - video_shape[3], 1], 1)], axis = 3)
        """;

    private const string FromLead = """
            lead = video::decode(lead_clip, audio = false)
            lead_latent = vae_to_dit_latents(vae, vae_encode(vae, image::to_f32(lead.video.frames, channels = 3), rng = rng))
            video_given = tensor::replace_slice(video_base, lead_latent, axis = 2, start = 0)
            video_mask = tensor::index_fill(tensor::full([video_shape[0], video_shape[1], video_shape[2], 1, 1], 1), axis = 2, indices = [0, 1, 2, 3], value = 0)
            given = audio::decode(lead_sound)
            sound_given = tensor::reshape(given.samples, [audio_shape[0], 25, audio_shape[2], 1])
            audio_base = tensor::replace_slice(tensor::zeros(audio_shape), sound_given, axis = 1, start = 0)
            audio_mask = tensor::index_fill(tensor::full(audio_shape, 1), axis = 1, indices = [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23, 24], value = 0)
            base = pack_av(video_given, audio_base)
            packed_shape = tensor::shape(base)
            full_video_mask = tensor::broadcast_to(video_mask, video_shape)
            tail_shape = [packed_shape[0], packed_shape[1], packed_shape[2], packed_shape[3] - video_shape[3], 1]
            mask_flat = tensor::reshape(audio_mask, [tensor::numel(audio_mask)])
            mask_tail = tensor::reshape(tensor::pad(mask_flat, [0, math::product(tail_shape) - tensor::numel(audio_mask)], value = 1), tail_shape)
            packed_mask = tensor::concat([full_video_mask, mask_tail], axis = 3)
        """;

    private const string Drawing = """
            condition = encode_prompt(text, prompt, width = width, height = height, clip_skip = 0)
            predict = predictor(model, condition, circular_x = false, circular_y = false, guidance = 3.5, prediction = "auto", audio_length = audio_shape[1], fps = fps)
            guided = cfg(predict, predict, scale = 1.0)
            sigmas = make_sigmas(guided, latent = base, steps = steps, scheduler = "ltx2")
            start = add_noise(guided, base, tensor::randn_like(base, rng = rng), sigma = sigmas[0])
        """;

    private const string Sample = "    latent = sample(start, sigmas, predict = guided, method = \"euler\", rng = rng, eta = 0.0";

    private const string Ending = """
            output_frames = vae_decode(vae, dit_to_vae_latents(vae, latent[:, :, :video_shape[2], :video_shape[3]]))
            sound_latent = unpack_audio(latent, channels = video_shape[3], audio_shape = audio_shape)
            audio = audio_vae_decode(audio_vae, sound_latent)
            clip = video::encode({frames = output_frames, fps_num = fps, fps_den = 1}, format = "webm", quality = quality, metadata = "")
            sound = audio::encode(audio, format = "wav", pcm = "pcm16")
            sounddata = audio::encode({samples = tensor::reshape(sound_latent, [audio_shape[0], audio_shape[1] * audio_shape[2]]), sample_rate = 48000}, format = "wav", pcm = "f32")
            return {clip = clip, sound = sound, sounddata = sounddata}
        }
        """;
}
