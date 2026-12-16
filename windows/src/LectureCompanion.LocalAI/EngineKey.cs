using LectureCompanion.Core.Infrastructure;

namespace LectureCompanion.LocalAI;

public static class EngineKey
{
    public static string GetOrCreate(AiPaths paths) => LocalAiKeys.ForCurrentPlatform().GetForEngine(paths.Root);
}
