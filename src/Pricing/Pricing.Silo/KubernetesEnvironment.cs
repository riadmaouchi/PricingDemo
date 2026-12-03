namespace Pricing.Silo;

public static class KubernetesEnvironment
{
    public static bool IsRunningInCluster() => !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("KUBERNETES_SERVICE_HOST"));
}
