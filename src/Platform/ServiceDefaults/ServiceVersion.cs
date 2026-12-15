using System.Reflection;

namespace ServiceDefaults;

public static class ServiceVersion
{
    public static string Current { get; } = Of(Assembly.GetEntryAssembly() ?? typeof(ServiceVersion).Assembly);

    public static string Of(Assembly assembly) =>
        assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
        ?? assembly.GetName().Version?.ToString()
        ?? "unknown";
}
