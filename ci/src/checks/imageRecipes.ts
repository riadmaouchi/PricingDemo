import { type Container, dag, type Platform } from "@dagger.io/dagger";
import { containerizedServices } from "./containerizedServices.js";
import { deskBuild } from "./deskWorkspace.js";
import { dotnetWorkspace } from "./dotnetWorkspace.js";
import { chiseledAspnetVersion, nativeAotSdkImage, nginxImage } from "./imageVersions.js";
import type { Pipeline } from "./pipeline.js";

export function chiseledBaseImage(pipeline: Pipeline, target: string, platform?: Platform, archiveDay = new Date().toISOString().slice(0, 10)): Container {
  return pipeline.source.directory("deploy/base-images").dockerBuild({
    target,
    ...(platform ? { platform } : {}),
    buildArgs: [
      { name: "UBUNTU_ARCHIVE_STATE", value: archiveDay },
      { name: "ASPNET_VERSION", value: chiseledAspnetVersion },
    ],
  });
}

const compiledOnce = containerizedServices.filter((service) => !service.nativeAot);

function servicesCompiledOnce(pipeline: Pipeline): Container {
  return dotnetWorkspace(pipeline)
    .withEnvVariable("SERVICE_PROJECTS", compiledOnce.map(({ project }) => `../../${project}/${project.split("/").at(-1)}.csproj`).join(";"))
    .withExec(["dotnet", "build", "deploy/base-images/services.proj", "--no-restore"]);
}

export function serviceImages(pipeline: Pipeline): Container[] {
  const compiled = servicesCompiledOnce(pipeline);
  return containerizedServices.map((service) => {
    const platform = service.nativeAot ? undefined : ("linux/amd64" as Platform);
    const published = dag
      .container(platform ? { platform } : {})
      .import_(
        (service.nativeAot ? dotnetWorkspace(pipeline, nativeAotSdkImage) : compiled)
          .withExec([
            "dotnet", "publish", service.project, "-c", "Release", ...(service.nativeAot ? [] : ["-r", "linux-x64", "--self-contained", "false", "--no-build", "-t:InitializeSourceControlInformation"]), "-t:PublishContainer",
            `-p:ContainerArchiveOutputPath=/images/${service.image}.tar`, `-p:ContainerRepository=${service.image}`, "-p:OpenApiGenerateDocuments=false",
          ])
          .file(`/images/${service.image}.tar`),
      );
    const base = service.nativeAot ? "runtime-deps" : "aspnet-composite";
    const rebased = published
      .withRootfs(chiseledBaseImage(pipeline, base, platform).rootfs().withDirectory("/app", published.directory("/app")))
      .withLabel("org.opencontainers.image.base.name", `pricing/chiseled-${base}:${chiseledAspnetVersion}`)
      .withoutLabel("org.opencontainers.image.base.digest");
    return service.nativeAot
      ? rebased
      : rebased.withEnvVariable("DOTNET_VERSION", chiseledAspnetVersion).withEnvVariable("ASPNET_VERSION", chiseledAspnetVersion);
  });
}

export function webImage(pipeline: Pipeline): Container {
  const site = deskBuild(pipeline).directory("/web/dist");
  return dag
    .container()
    .from(nginxImage)
    .withUser("root")
    .withExec(["apk", "upgrade", "--no-cache"])
    .withUser("101")
    .withDirectory("/usr/share/nginx/html", site)
    .withFile("/etc/nginx/conf.d/default.conf", pipeline.source.file("web/nginx.conf"))
    .withExposedPort(8080);
}

export function keycloakImage(pipeline: Pipeline): Container {
  return pipeline.source.directory("deploy/keycloak").dockerBuild();
}

export function marketHistoryDatabaseImage(pipeline: Pipeline): Container {
  return pipeline.source.directory("deploy/postgres-market-history").dockerBuild();
}

export function dotnetProfilerImage(pipeline: Pipeline): Container {
  return pipeline.source.directory("deploy/profiling").dockerBuild();
}

export function platformImages(pipeline: Pipeline): { image: Container; name: string }[] {
  return [
    ...serviceImages(pipeline).map((image, index) => ({ image, name: containerizedServices[index]?.image ?? "unknown" })),
    { image: webImage(pipeline), name: "web" },
    { image: keycloakImage(pipeline), name: "keycloak" },
    { image: marketHistoryDatabaseImage(pipeline), name: "postgres-market-history" },
    { image: dotnetProfilerImage(pipeline), name: "dotnet-profiler" },
  ];
}
