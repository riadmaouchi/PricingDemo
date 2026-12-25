import { dag, type Directory } from "@dagger.io/dagger";
import { trivyImage } from "./checkTools.js";
import { containerizedServices } from "./containerizedServices.js";
import { platformImages, serviceImages } from "./imageRecipes.js";
import { chiseledAspnetVersion } from "./imageVersions.js";
import type { Pipeline } from "./pipeline.js";
import { scannedWithFindings } from "./scanners.js";

export async function scanImages(pipeline: Pipeline): Promise<string> {
  const databases = vulnerabilityDatabases();
  const scan = ["trivy", "image", "--input", "/image.tar", "--cache-dir", "/trivy", "--skip-db-update", "--skip-java-db-update", "--severity", "HIGH,CRITICAL", "--ignore-unfixed"];
  const reports = await Promise.all(
    platformImages(pipeline).map(({ image, name }) => {
      const scanner = dag.container().from(trivyImage).withDirectory("/trivy", databases).withFile("/image.tar", image.asTarball());
      return scannedWithFindings(
        `trivy-${name}`,
        scanner.withExec([...scan, "--format", "sarif", "--output", "/image.sarif"]),
        [...scan, "--exit-code", "1"],
        "/image.sarif",
      );
    }),
  );
  return reports.join("\n");
}

export async function serviceImagesStart(pipeline: Pipeline): Promise<string> {
  const images = serviceImages(pipeline);
  const checks = await Promise.all(
    containerizedServices.map(async (service, index) => {
      const packages = await images[index].file("/var/lib/dpkg/status").contents();
      if (!/^Package: libc6$/m.test(packages)) {
        throw new Error(`${service.image} declares no libc6 in /var/lib/dpkg/status: an image scan would see no package and pass for nothing.`);
      }
      if (service.nativeAot) {
        await images[index].file(`/app/${service.project.split("/").pop()}`).size();
        return `${service.image}: native executable on runtime-deps`;
      }
      const runtimes = await images[index].withExec(["/usr/bin/dotnet", "--list-runtimes"]).stdout();
      if (!runtimes.includes(`Microsoft.AspNetCore.App ${chiseledAspnetVersion}`)) {
        throw new Error(`${service.image} does not run ASP.NET Core ${chiseledAspnetVersion} on the chiseled base:\n${runtimes}`);
      }
      return `${service.image}: ASP.NET Core ${chiseledAspnetVersion} starts on the chiseled base`;
    }),
  );
  return checks.join("\n");
}

export async function buildImages(pipeline: Pipeline): Promise<string> {
  const images = platformImages(pipeline);
  await Promise.all(images.map(({ image }) => image.sync()));
  return `${images.length} images built`;
}

export function vulnerabilityDatabases(): Directory {
  return dag
    .container()
    .from(trivyImage)
    .withExec(["trivy", "image", "--download-db-only", "--cache-dir", "/trivy"])
    .withExec(["trivy", "image", "--download-java-db-only", "--cache-dir", "/trivy"])
    .directory("/trivy");
}
