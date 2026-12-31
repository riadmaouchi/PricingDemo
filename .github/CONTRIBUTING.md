# Contributing to MINT

Questions, bugs and ideas are welcome in the [issues](https://github.com/riadmaouchi/PricingDemo/issues), in English or in French. A vulnerability is reported privately, as [SECURITY.md](SECURITY.md) explains, never in an issue.

## Reporting a bug

Say what you did, what you expected and what happened, with the version or the commit, how the platform was started (`mise run dev`, Kubernetes) and the logs of the service concerned, without any secret.

## Proposing a change

1. For anything larger than a correction, open an issue first: a structuring choice is recorded in [docs/decisions](../docs/decisions/README.md).
2. Install the tools and start the platform as [Running the platform](../docs/running.md) describes.
3. Work on a branch of your fork, one subject per pull request.
4. Open a pull request on `main`. Its title follows Conventional Commits, `type(scope): description`, and becomes the commit once merged.
5. Every planned check must be green. A comment on the pull request names the group that failed and shows the end of its error.

## What a change must hold

- **Tests come with the code.** New behaviour is covered by automated tests in the same pull request, and a defect is fixed together with the test that would have caught it. The tests are themselves tested by mutation, whose score must not fall under the floor of the project.
- **The coding rules** are in [CLAUDE.md](../CLAUDE.md): names of the business instead of comments, dependencies pointing inwards, time read from a provider, a benchmark behind every claim of performance.
- **No warning.** The compiler, the analyzers, Biome and the inspections fail on the first one.
- **No secret**, and no exception added to a scanner: the cause is fixed.
- **Documents stay true.** A change that makes a page of `docs` wrong corrects it.

The checks and the way to run them are described in [Quality and CI](../docs/quality.md) and the [command reference](../docs/commands.md).

## Licence

A contribution is published under the [MIT licence](../LICENSE) of the project.
