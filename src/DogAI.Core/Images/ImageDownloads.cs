namespace DogAI.Core.Images;

/// <summary>
/// A recommended image model on Hugging Face: one file from <paramref name="Repo"/>, saved as <paramref name="SaveAs"/> in
/// <paramref name="Folder"/> (a subfolder of the image models folder). The saved name says the family where the original
/// does not, so the file is recognised.
/// </summary>
/// <param name="Sha256">
/// A pin (M35 step 3): the file's SHA-256 as it was when DOG.ai was made. With one, the download is refused unless the
/// repository still lists that very file (size and checksum), and what arrives is checked against it. Null: the
/// checksum the repository publishes at the time is trusted, as before.
/// </param>
public sealed record ImageDownload(string Folder, string Repo, string File, string SaveAs, string Title, string Blurb, long Bytes, string Licence,
    bool Recommended = false, string? Sha256 = null);

/// <summary>
/// The image models DOG.ai recommends. Checked on Hugging Face on 2026-11-14 (file names, sizes, licences; none is gated).
/// Pony Diffusion V6 comes from its author's own repository. Civitai is not reachable from DOG.ai: files from there are
/// added by hand with Open folder.
/// </summary>
public static class ImageDownloads
{
    /// <summary>The use case image downloads carry, so they never become chat-model records.</summary>
    public const string UseCase = "image";

    public static IReadOnlyList<ImageDownload> All { get; } =
    [
        new(ImageFolders.Checkpoints, "OnomaAIResearch/Illustrious-XL-v2.0", "Illustrious-XL-v2.0.safetensors", "Illustrious-XL-v2.0.safetensors",
            "Illustrious XL 2.0", "The base of most anime-style checkpoints. Prompts in Danbooru tags.", 6_938_040_674, "CreativeML OpenRAIL-M", Recommended: true),
        new(ImageFolders.Checkpoints, "Laxhar/noobai-XL-1.1", "NoobAI-XL-v1.1.safetensors", "NoobAI-XL-v1.1.safetensors",
            "NoobAI XL 1.1", "Illustrious trained further on many more pictures. Prompts in Danbooru tags.", 7_105_349_958, "Fair AI Public License 1.0-SD"),
        new(ImageFolders.Checkpoints, "Laxhar/noobai-XL-Vpred-1.0", "NoobAI-XL-Vpred-v1.0.safetensors", "NoobAI-XL-Vpred-v1.0.safetensors",
            "NoobAI XL V-Pred 1.0", "A v-prediction NoobAI: richer colors and contrast. Not tried on this PC yet.", 7_105_350_110, "Fair AI Public License 1.0-SD"),
        new(ImageFolders.Checkpoints, "AstraliteHeart/pony-diffusion-v6", "v6.safetensors", "PonyDiffusion-V6-XL.safetensors",
            "Pony Diffusion V6 XL", "Cartoon, furry and anime styles. Prompts in tags after its score words.", 6_938_041_050, "Fair AI Public License 1.0-SD (modified)"),
        new(ImageFolders.Checkpoints, "stabilityai/stable-diffusion-xl-base-1.0", "sd_xl_base_1.0.safetensors", "sd_xl_base_1.0.safetensors",
            "Stable Diffusion XL 1.0", "The original SDXL: photos and general pictures. Prompts in sentences.", 6_938_078_334, "CreativeML Open RAIL++-M"),
        new(ImageFolders.Vae, "madebyollin/sdxl-vae-fp16-fix", "sdxl.vae.safetensors", "sdxl-vae-fp16-fix.safetensors",
            "SDXL VAE (fp16 fix)", "For checkpoints that give black or washed-out pictures. Most don’t need it.", 334_641_162, "MIT"),
        new(ImageFolders.Loras, "stabilityai/stable-diffusion-xl-base-1.0", "sd_xl_offset_example-lora_1.0.safetensors", "sd_xl_offset_example-lora_1.0.safetensors",
            "SDXL offset LoRA", "Stability AI's small example LoRA: deeper darks and brighter lights.", 49_553_604, "CreativeML Open RAIL++-M"),
        // Checked on Hugging Face on 2026-11-15 and tried on this PC (M16 step 5): the engine reads it as a .safetensors file.
        new(ImageFolders.Upscalers, "Comfy-Org/Real-ESRGAN_repackaged", "RealESRGAN_x4plus.safetensors", "RealESRGAN_x4plus.safetensors",
            "Real-ESRGAN x4plus", "An upscaler: **Images › Upscale** makes a picture four times larger with it.", 66_857_836, "BSD 3-Clause"),
    ];

    /// <summary>
    /// The Anima checkpoints DOG.ai recommends (M35 step 3), pinned: each is the very file M35 step 1 drew and counted
    /// with (size and SHA-256 checked against the Hugging Face listing on 2026-12-06; the repository is not gated).
    /// Turbo first: its makers suggest starting with it. Each draws with Anima's two shared files (<see cref="AnimaFiles"/>).
    /// </summary>
    public static IReadOnlyList<ImageDownload> Anima { get; } =
    [
        new(ImageFolders.Checkpoints, AnimaFiles.TextEncoder.Repo, "split_files/diffusion_models/anima-turbo-v1.2.safetensors", "anima-turbo-v1.2.safetensors",
            "Anima Turbo 1.2", "Draws in 10 steps, so a picture takes a few seconds. Its makers suggest starting with it.", 4_182_230_656,
            AnimaWords.LicenceName, Recommended: true, Sha256: "61399914175858db09b03f329a93193277a8e682077695b5ee006c12fb22be21"),
        new(ImageFolders.Checkpoints, AnimaFiles.TextEncoder.Repo, "split_files/diffusion_models/anima-aesthetic-v1.1.safetensors", "anima-aesthetic-v1.1.safetensors",
            "Anima Aesthetic 1.1", "Draws in 30 steps. It had the best counts of the official checkpoints in DOG.ai’s trial.", 4_182_230_656,
            AnimaWords.LicenceName, Sha256: "3c1868387a3a1ff504bbb87c33678321965ead381fcf87afbd0264daa600c082"),
    ];

    /// <summary>Every download offered, SDXL's and Anima's.</summary>
    public static IEnumerable<ImageDownload> Everything => All.Concat(Anima);
}
