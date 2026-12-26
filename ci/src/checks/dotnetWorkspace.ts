import { type Container, dag, type Platform } from "@dagger.io/dagger";
import { dotnetSdkImage } from "./imageVersions.js";
import type { Pipeline } from "./pipeline.js";

export function dotnetWorkspace(pipeline: Pipeline, sdkImage = dotnetSdkImage, platform?: Platform): Container {
  return dag
    .container(platform ? { platform } : {})
    .from(sdkImage)
    .withEnvVariable("DOTNET_CLI_TELEMETRY_OPTOUT", "1")
    .withEnvVariable("DOTNET_NOLOGO", "1")
    .withEnvVariable("DOTNET_ROLL_FORWARD", "Major")
    .withEnvVariable("OTEL_SDK_DISABLED", "true")
    .withEnvVariable("NuGetAudit", pipeline.auditsPackagesOnRestore ? "true" : "false")
    .withMountedCache("/root/.nuget/packages", dag.cacheVolume(sdkImage === dotnetSdkImage ? "nuget-packages" : "nuget-packages-native-aot"))
    .withDirectory("/workspace", pipeline.source)
    .withWorkdir("/workspace")
    .withExec(["dotnet", "tool", "restore"])
    .withEnvVariable("ContinuousIntegrationBuild", "true")
    .withExec(["dotnet", "restore", "PricingDemo.slnx", "--locked-mode"])
    .withEnvVariable("PlatformRelease", pipeline.buildsARelease ? "true" : "false");
}

export function compiledWorkspace(pipeline: Pipeline): Container {
  return dotnetWorkspace(pipeline).withExec(["dotnet", "build", "PricingDemo.slnx", "-c", "Release", "--no-restore"]);
}
