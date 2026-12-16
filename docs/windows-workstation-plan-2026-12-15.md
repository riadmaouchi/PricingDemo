# Workstation on Windows — plan of 15 December 2026

Status: steps 1 to 5 delivered on 16 December 2026 (#127, #128, #130, #131, #134), step 6 delivered for what runs without Windows (#137) and waiting for the live run on a Windows machine, step 7 with decision 0026.

Today, the workstation runs only on a Mac. Two things are concerned:
- the daily development loop (`mise run dev`, Aspire);
- the Kubernetes platform (`platform:create`, `platform:update`, `platform:start`): Cluster API on kind, Argo CD fed by an OCI artifact, and a local registry.

The goal is for a Windows developer to run both with the same commands and the same guarantees: replayable bootstrap, no manual step, pinned tools, platform delivered by Argo CD.

## 1. What ties the workstation to macOS today

| Area | macOS assumption | Where |
|---|---|---|
| Bootstrap | `workstation-tooling.sh` knows `Darwin` and `Linux`; Podman comes from Homebrew | `eng/workstation-tooling.sh` |
| Container engine | One Podman machine named `pricing` (libkrun/krunkit). Every command reaches it through `podman machine ssh`/`inspect`, and the socket is `unix://…` | `eng/workstationClock.ts`, `cleanWorkstationCommand.ts`, `resizeWorkstationMachineCommand.ts`, `startWorkstationPlatformCommand.ts`, `stopWorkstationPlatformCommand.ts`, `workstationNodes.ts`, `mise.toml` (`ci:integration`, `ci:group`) |
| API server address | `process.platform === "darwin"` reads the port of `pricing-lb`, because the kind nodes are not routable from the host | `createWorkstationPlatformCommand.ts` |
| Keeping the machine awake | `caffeinate -i` in the CI tasks | `mise.toml` |
| Disk reclaimed | `fstrim` in the machine gives space back to the sparse disk of the Mac | `cleanWorkstationCommand.ts` |
| Clock after sleep | chronyd restarted in the machine | `workstationClock.ts` |
| Shell in tasks | `$(…)`, `if [ … ]`, `KUBECONFIG=… cmd` | `mise.toml` (`ci:*`, `platform:cluster-api`) |
| Archives | `tar` with AppleDouble exclusions | `createWorkstationPlatformCommand.ts` |
| Line endings | no `.gitattributes`: a checkout with `core.autocrlf=true` writes CRLF into shell scripts, YAML and Dockerfiles | repository root |
| Socket of the management cluster | `/run/podman/podman.sock` mounted into kind (rootful Podman on Linux) | `deploy/cluster-api/management-cluster.yaml` |

The rest is already portable:
- the .NET services, the desk and the Helm charts;
- the TypeScript commands of `eng/`, which run on Node through `installedTool`;
- Dagger, kind, clusterctl and helmfile, which mise pins and ships for Linux.

## 2. Target: Windows runs the Linux workstation inside WSL 2 (recommended)

The developer works in a WSL 2 distribution (Ubuntu 24.04 LTS). The repository is cloned in the Linux file system, and every command runs there. The browser stays on Windows.

Why this target and not native Windows:

- **One code path.** On a Mac, the machine is a Podman VM. On Windows, WSL 2 is the machine. Inside it everything is Linux, which is what CI runs; the kind nodes and CAPD are reachable directly, so the `pricing-lb` workaround disappears.
- **No PowerShell port of `eng/`.** The TypeScript commands already run on Linux. The rule "no new shell script" would also forbid PowerShell scripts.
- **Performance.** Vite watching, .NET builds and image builds are several times slower on `/mnt/c` (9P) than on the ext4 disk of WSL. Native Docker or Podman on Windows also goes through a VM.
- **Memory.** The 16 GB budget is set once in `.wslconfig` (`memory=12GB`), as `PRICING_MACHINE_MEMORY_MB` does on a Mac.

The workstation therefore gains two kinds of host:

| Host | Container engine | Reached through |
|---|---|---|
| `podman-machine` (macOS, unchanged) | Podman machine `pricing` | `podman machine ssh`, forwarded socket |
| `linux` (WSL 2, and any Linux workstation) | rootful Podman of the distribution | the local system, `unix:///run/podman/podman.sock` |

Native Windows without WSL is not a target for the Kubernetes platform. Section 5 describes an optional native `mise run dev`.

## 3. What changes, by area

### 3.1 Windows prerequisites, declarative

- A WinGet configuration `deploy/workstation/windows.winget.yaml` (DSC, declarative, run by `winget configure`):
  - enables WSL 2 and the Virtual Machine Platform;
  - installs the pinned Ubuntu 24.04 distribution;
  - writes `%UserProfile%\.wslconfig` with `memory=12GB`, `processors`, `networkingMode=mirrored`, `sparseVhd=true` and `autoMemoryReclaim=gradual`.
- `/etc/wsl.conf` enables systemd, which Podman's socket, chrony and kubelet expectations need. `workstation-tooling.sh install` writes it on first run.
- `deploy/workstation/README` gives the one command run on Windows (`winget configure …`). Everything after that runs inside WSL through `eng/workstation-tooling.sh install`, as on a Mac.

### 3.2 Bootstrap inside WSL (`workstation-tooling.sh`, the one script that stays shell)

- Detects WSL (`/proc/sys/fs/binfmt_misc/WSLInterop` or `WSL_DISTRO_NAME`).
- Refuses a checkout under `/mnt/<drive>`, and says why.
- Checks that systemd is on.
- Installs Podman from the distribution's archive, pinned by version with apt, instead of Homebrew. It enables `podman.socket` (rootful) and installs `fuse-overlayfs` and `uidmap`.
- Everything else comes from `mise.lock`, as today: kind, clusterctl, kubectl, helm, helmfile, dagger and node already ship linux-x64 and linux-arm64 builds.
- `status` reports the WSL memory limit and the free space of the virtual disk.

### 3.3 One host abstraction for `eng/` (TypeScript, tested)

- `eng/workstationHost.ts` holds pure logic, tested in `eng/test`. It chooses the host from the platform and the presence of the `pricing` machine, and returns, per host:
  - how to run a command in the machine: `podman machine ssh pricing …`, or the command itself (with `sudo` when needed);
  - the container socket (`DOCKER_HOST`);
  - the memory and disk the machine can still give;
  - how to keep the computer awake: `caffeinate` on a Mac, `systemd-inhibit` in WSL;
  - how to reclaim disk: `fstrim` in the machine, or `fstrim` in WSL followed by the sparse VHD;
  - how to resynchronise the clock (`chronyd`; `hwclock -s` as fallback in WSL);
  - the address of the workload API server: the `pricing-lb` port on a Mac, the load balancer container address on Linux.
- Every command listed in section 1 goes through it instead of calling `podman machine` directly.
- `platform:resize` reports the `.wslconfig` limit on WSL: it cannot resize the VM from inside.
- `ci:integration`, `ci:group` and `platform:cluster-api` become TypeScript commands (`ciGroupCommand.ts`, `clusterApiUpgradeCommand.ts`). Then `mise.toml` holds no shell construct any more, which also follows the "tooling is typed" rule.
- `tar` keeps its exclusions, which are harmless on Linux. `timeout` exists on both hosts.

### 3.4 Repository hygiene

- `.gitattributes`: `* text=auto eol=lf`, with binary images and the snapshot PNGs declared `binary`. Only one renormalisation commit is needed, since every file is LF today.
- The `lineEndings` Dagger check of the `static` group fails when any text file carries a carriage return.

### 3.5 Network and certificates for the Windows browser

- `networkingMode=mirrored` makes the WSL ports appear on Windows `localhost`. `pricing.localtest.me:8443` (Envoy Gateway) and the Aspire desk then open in Edge or Chrome on Windows unchanged. `localtest.me` already resolves to 127.0.0.1 publicly.
- The local certificate authority must be trusted in the Windows user store. That covers both the development certificate that Aspire and Vite use and the certificate authority of the cluster gateway (cert-manager).
  - `workstation-tooling.sh install` exports both from WSL and imports them with `certutil.exe -user -addstore Root`, called through WSL interop.
  - `status` checks the import.
  - Without it, the browser refuses the `__Host-` cookie flow, just as Safari did on HTTP.

### 3.6 Known WSL behaviours, handled like those of the Mac

- **Clock after sleep:** WSL falls behind like the Podman machine. `workstationClock.ts` uses the host abstraction, and `platform:start` and every delivery keep resynchronising.
- **Disk:**
  - `ext4.vhdx` grows and does not shrink without `sparseVhd`;
  - `workstation:clean` keeps the same Dagger cache cap and fstrim;
  - the free-space guard (`PRICING_MINIMUM_FREE_GIGABYTES`) reads the space of the Windows drive that holds the VHD, through `powershell.exe Get-PSDrive`.
- **Memory:** `autoMemoryReclaim=gradual` gives back page cache to Windows. Without it, WSL holds its whole limit after an image build.
- **Node addresses:** the kind node containers keep their recorded IPs (`.local/node-addresses`) across a WSL shutdown, as across a machine restart.

### 3.7 Dagger and CI

- Dagger runs inside WSL against rootful Podman, as it does in the Podman machine on a Mac. No change is needed in `ci/src`.
- `eng/test` (Node test runner) already runs in Linux CI. The host abstraction is tested for both hosts with recorded outputs.
- GitHub-hosted Windows runners cannot run WSL 2 (no nested virtualisation). The Windows path is therefore proven:
  - in CI, by the unit tests of the host abstraction, a `linux`-host bootstrap job on `ubuntu-latest` (`workstation-tooling.sh install` then `platform:verify`), and a lint of the WinGet configuration;
  - live, by one full `platform:create` on a real Windows machine (section 6, decision 2).

## 4. Work, in order

| # | Pull request | Proof |
|---|---|---|
| 1 | `.gitattributes` and the `lineEndings` Dagger check | Check fails on a CRLF script; renormalisation is a no-op |
| 2 | `eng/workstationHost.ts` and every command moved onto it (macOS behaviour unchanged) | Unit tests per host; a Mac `platform:update` delivery unchanged |
| 3 | `ci:*` and `platform:cluster-api` as TypeScript commands; `mise.toml` without shell constructs | `ci:group static` on the Mac |
| 4 | Linux host in `workstation-tooling.sh` (rootful Podman socket for the group `podman`, minimum Podman version, chrony, WSL detection, `/mnt` refusal, systemd check) and `CONTAINER_HOST` on the Linux host | ShellCheck in the `static` group (`workstationToolingScript`); the bootstrap itself needs systemd and sudo, which a Dagger container lacks, so it is proven by the live WSL run of step 6 |
| 5 | WinGet configuration, `.wslconfig` and `wsl.conf`, certificate import, Windows README | `winget configure --validate`; live run on Windows |
| 6 | Kubernetes platform on the Linux host: management cluster socket, API server address, cleaning, clock, free space | `platform:create` and `smoke-test-local` on WSL |
| 7 | Decision record 0026, `operations.md`, `CLAUDE.md` commands, pitfalls found during the live run | — |

Steps 1 to 3 benefit the Mac too and need no Windows machine. Step 4 makes any Linux workstation supported. Steps 5 and 6 need a Windows machine for the live proof.

## 5. Optional: native Windows for `mise run dev` only

- Aspire runs natively on Windows with Podman Desktop (WSL provider) or Docker Desktop, and `mise` ships for Windows.
- It would need:
  - `mise.toml` tasks used by `dev` to be shell-neutral (step 3 already gives that);
  - Windows binaries pinned in `mise.lock`;
  - the Windows development certificate (`dotnet dev-certs https --trust`, native).
- It brings the daily loop without WSL, but not the Kubernetes platform. Recommendation: not now, because WSL gives both with one path.

## 6. Decisions (15 December 2026)

1. Windows through WSL 2, Kubernetes platform included; no native Windows path for now (section 5 stays optional).
2. A Windows machine (16 GB or more, virtualisation enabled) is available: steps 5 and 6 are proven by a live `platform:create` on it.
3. Rootful Podman inside WSL, the same engine as the Mac.
