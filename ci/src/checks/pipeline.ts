import type { Directory } from "@dagger.io/dagger";

export interface Pipeline {
  source: Directory;
  auditsPackagesOnRestore: boolean;
  buildsARelease: boolean;
}
