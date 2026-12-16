using LectureCompanion.Core.Domain;

namespace LectureCompanion.LocalAI.Models;

public sealed record CatalogModel(
    string Id,
    string Role,
    string DisplayName,
    string Description,
    string License,
    string LicenseUrl,
    string SourceUrl,
    string Repository,
    string Language,
    string Quantization,
    int MinRamMb,
    int MinVramMb,
    string Profile,
    IReadOnlyList<AiModelFile> Files)
{
    public long TotalSizeBytes => Files.Sum(f => f.SizeBytes);
    public string PrimaryFile => Files.Count == 1 ? Files[0].Name : Files[0].Name;
    public string PrimaryPath => Files[0].Name;
}

/// <summary>
/// Allowlisted catalogue. URLs are never accepted from the UI; installation is
/// possible only for the exact files, sizes and SHA-256 values below. Hashes
/// were read from the official Hugging Face LFS metadata on 24 Nov 2026.
/// </summary>
public static class ModelCatalog
{
    public const string WhisperLicenseUrl = "https://github.com/ggerganov/whisper.cpp/blob/master/LICENSE";
    public const string QwenLicenseUrl = "https://huggingface.co/Qwen/Qwen2.5-7B-Instruct-GGUF/blob/main/LICENSE";

    public static readonly IReadOnlyList<CatalogModel> All =
    [
        new(
            "whisper-small-q5_1",
            AiModelRoles.Asr,
            "Whisper small q5_1",
            "ASR rapid pentru profilul Eficient. Multilingv, inclusiv română; calitate moderată.",
            "MIT (cod whisper.cpp și greutăți Whisper)",
            WhisperLicenseUrl,
            "https://huggingface.co/ggerganov/whisper.cpp",
            "ggerganov/whisper.cpp",
            "multilingv (inclusiv română)",
            "q5_1",
            1400,
            900,
            "efficient",
            [new AiModelFile("ggml-small-q5_1.bin", 190085487, "ae85e4a935d7a567bd102fe55afc16bb595bdb618e11b2fc7591bc08120411bb")]),
        new(
            "whisper-large-v3-turbo-q5_0",
            AiModelRoles.Asr,
            "Whisper large-v3-turbo q5_0",
            "ASR principal pentru profilul Echilibrat. Cel mai bun raport calitate/resurse pentru română.",
            "MIT (cod whisper.cpp și greutăți Whisper)",
            WhisperLicenseUrl,
            "https://huggingface.co/ggerganov/whisper.cpp",
            "ggerganov/whisper.cpp",
            "multilingv (inclusiv română)",
            "q5_0",
            3000,
            2400,
            "balanced",
            [new AiModelFile("ggml-large-v3-turbo-q5_0.bin", 574041195, "394221709cd5ad1f40c46e6031ca61bce88931e6e088c188294c6d5a55ffa7e2")]),
        new(
            "whisper-large-v3-q5_0",
            AiModelRoles.Asr,
            "Whisper large-v3 q5_0",
            "ASR de calitate maximă. Mai lent; poate necesita CPU pe 6 GB VRAM.",
            "MIT (cod whisper.cpp și greutăți Whisper)",
            WhisperLicenseUrl,
            "https://huggingface.co/ggerganov/whisper.cpp",
            "ggerganov/whisper.cpp",
            "multilingv (inclusiv română)",
            "q5_0",
            4800,
            3200,
            "quality",
            [new AiModelFile("ggml-large-v3-q5_0.bin", 1081140203, "d75795ecff3f83b5faa89d1900604ad8c780abd5739fae406de19f23ecd98ad1")]),
        new(
            "qwen2.5-3b-instruct-q4_k_m",
            AiModelRoles.Llm,
            "Qwen2.5 3B Instruct Q4_K_M",
            "LLM local rapid pentru rezumate și structurarea lecțiilor pe profilul Eficient.",
            "Qwen Research License",
            "https://huggingface.co/Qwen/Qwen2.5-3B-Instruct-GGUF/blob/main/LICENSE",
            "https://huggingface.co/Qwen/Qwen2.5-3B-Instruct-GGUF",
            "Qwen/Qwen2.5-3B-Instruct-GGUF",
            "multilingv (română rezonabilă)",
            "Q4_K_M",
            4500,
            2600,
            "efficient",
            [new AiModelFile("qwen2.5-3b-instruct-q4_k_m.gguf", 2104932768, "626b4a6678b86442240e33df819e00132d3ba7dddfe1cdc4fbb18e0a9615c62d")]),
        new(
            "qwen2.5-7b-instruct-q4_k_m",
            AiModelRoles.Llm,
            "Qwen2.5 7B Instruct Q4_K_M",
            "LLM principal pentru profilul Echilibrat. Descărcare în două fișiere GGUF.",
            "Apache-2.0",
            QwenLicenseUrl,
            "https://huggingface.co/Qwen/Qwen2.5-7B-Instruct-GGUF",
            "Qwen/Qwen2.5-7B-Instruct-GGUF",
            "multilingv (română rezonabilă)",
            "Q4_K_M",
            11000,
            5000,
            "balanced",
            [
                new AiModelFile("qwen2.5-7b-instruct-q4_k_m-00001-of-00002.gguf", 3993201344, "dfce12e3862a5283ccfb88221b48480e58745165de856439950d0f22590580db"),
                new AiModelFile("qwen2.5-7b-instruct-q4_k_m-00002-of-00002.gguf", 689872288, "539cf93f78e887edea1c04e2d7d8cdaca9d01dae9c9025bcb8accbe29df3d72a"),
            ]),
        new(
            "qwen2.5-14b-instruct-q4_k_m",
            AiModelRoles.Llm,
            "Qwen2.5 14B Instruct Q4_K_M",
            "LLM pentru profilul Calitate. Nu încape în 6 GB VRAM; rulează CPU/hibrid și este lent. Descărcare în trei fișiere GGUF.",
            "Apache-2.0",
            QwenLicenseUrl,
            "https://huggingface.co/Qwen/Qwen2.5-14B-Instruct-GGUF",
            "Qwen/Qwen2.5-14B-Instruct-GGUF",
            "multilingv (română bună)",
            "Q4_K_M",
            16000,
            9000,
            "quality",
            [
                new AiModelFile("qwen2.5-14b-instruct-q4_k_m-00001-of-00003.gguf", 3991999872, "a09ea5e7b1eafb1b30b241726c3cc3c905c96f14ad41e246ffa5f44e53904f68"),
                new AiModelFile("qwen2.5-14b-instruct-q4_k_m-00002-of-00003.gguf", 3989373504, "21b9457d079680d284e90ef69607c4b2d8ef64a09d4729cb7b5e1357bdba41ae"),
                new AiModelFile("qwen2.5-14b-instruct-q4_k_m-00003-of-00003.gguf", 1006737120, "c8d37006760a387a35216e070e6664d7da927f10be8eb870fef2e3d4833d9976"),
            ]),
        new(
            "minilm-multilingual-l12-embedding-q8",
            AiModelRoles.Embedding,
            "MiniLM multilingv L12 Q8",
            "Model pentru căutare semantică în materiale, inclusiv în română.",
            "Apache-2.0",
            "https://huggingface.co/sentence-transformers/paraphrase-multilingual-MiniLM-L12-v2",
            "https://huggingface.co/RecMind/paraphrase-multilingual-MiniLM-L12-v2-GGUF",
            "RecMind/paraphrase-multilingual-MiniLM-L12-v2-GGUF",
            "multilingv",
            "q8_0",
            512,
            512,
            "search",
            [new AiModelFile("paraphrase-multilingual-MiniLM-L12-v2-q8_0.gguf", 132440544,
                "cabbea5495487e0aa6ff2efcb17cc8b9c507b9b907e020b934a056282bafa956")]),
    ];

    public static CatalogModel? Find(string id) =>
        All.FirstOrDefault(m => string.Equals(m.Id, id, StringComparison.OrdinalIgnoreCase));

    public static IReadOnlyList<AiProfileInfo> Profiles { get; } =
    [
        new(
            "efficient",
            "Eficient",
            "whisper-small-q5_1",
            "qwen2.5-3b-instruct-q4_k_m",
            3_600_000_000,
            6_500_000_000,
            "Rapid, consum redus, calitate moderată. Potrivit pentru laptop pe baterie.",
            false),
        new(
            "balanced",
            "Echilibrat",
            "whisper-large-v3-turbo-q5_0",
            "qwen2.5-7b-instruct-q4_k_m",
            6_000_000_000,
            12_000_000_000,
            "Recomandat pe RTX 2060 6 GB: ASR turbo și LLM 7B cu offload parțial pe CPU.",
            true),
        new(
            "quality",
            "Calitate",
            "whisper-large-v3-q5_0",
            "qwen2.5-14b-instruct-q4_k_m",
            10_000_000_000,
            16_000_000_000,
            "Calitate maximă, dar 14B nu încape în 6 GB VRAM; rulează hibrid/CPU, semnificativ mai lent.",
            false),
    ];
}
