# 0044 — The platform check reuses images by their content

**Context.** The `platform` group is the longest check of a pull request (14 minutes median) and the last one to answer. About 6.5 of those minutes rebuilt, on a runner whose Dagger cache is always empty, the seven .NET images, the desk, Keycloak and the profiler, although most pull requests change one of them at most. The workstation already names its images by their content (`eng/imageFingerprints.ts`). The maintainer agreed to reuse images across runs (20 December 2026).

**Decision.**
- The plan job names every platform image by the content of what builds it (`ci/plan/ciImagesCommand.ts`, `contentTagOf`): a .NET image by the files of its project and every project it references, the shared build files and the recipe; the desk, Keycloak and the profiler by their directory and the recipe. The recipe is `deploy/base-images` and the files `ci/src/checks/imageRecipes.ts` reads, so a change of how images are built or of the base images names every image anew. Until 25 December 2026 it was the whole of `ci/src`: 51 of the 359 commits of a week named every image anew, most of them without touching how an image is built.
- Every night (and on a manual run of everything on `main`), the `ci-images` job publishes each image of `main` to `ghcr.io/<owner>/pricing-ci/<image>:<content tag>`, skipping those already there (`publishCiImages`, `packages: write` on that job only).
- The `platform` group of a pull request pulls an image published under its tag instead of building it, and builds it when there is none; its summary says which images were reused and which were built. Pull requests from forks build everything.

**Consequences.**
- A pull request that changes only the desk builds only the desk image; a change of one service builds that service and the services that reference what it changed.
- Images in `pricing-ci` are test images, never deployed: releases still build, sign and publish their own images from the tag.
- Only the nightly job can write there, so the code of a pull request never publishes an image another run will reuse.
