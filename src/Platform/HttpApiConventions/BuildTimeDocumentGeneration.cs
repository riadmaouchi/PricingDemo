using System.Reflection;

namespace HttpApiConventions;

public static class BuildTimeDocumentGeneration
{
    public static bool IsRunning { get; } = Assembly.GetEntryAssembly()?.GetName().Name == "GetDocument.Insider";
}
