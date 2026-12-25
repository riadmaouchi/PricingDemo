import { type Container, dag, type Secret } from "@dagger.io/dagger";
import { registryOfReference } from "../ciImages.js";

export async function previouslyBuiltImage(reference: string | undefined, username: string, token: Secret | undefined): Promise<Container | null> {
  if (reference === undefined || token === undefined) {
    return null;
  }
  try {
    return await dag.container().withRegistryAuth(registryOfReference(reference), username, token).from(reference).sync();
  } catch {
    return null;
  }
}
